import socket, ssl, threading, sys, random, time, os, tempfile
from concurrent.futures import ThreadPoolExecutor, as_completed

# WHY 要文件日志: 代理由计划任务常驻, stdout 落在不可见的位置, 崩溃后无从查证。
#   2026-12-30 实测代理被重启过一次却不知原因 —— 有了日志才能定位到 accept 异常等。
LOG_PATH = os.path.join(tempfile.gettempdir(), "github-connect-proxy.log")


def log_line(msg):
    """追加一行带时间戳的日志 (失败不影响主流程)。"""
    try:
        with open(LOG_PATH, "a", encoding="utf-8") as f:
            f.write(f"{time.strftime('%Y-%m-%d %H:%M:%S')} {msg}\n")
    except Exception:
        pass

LISTEN = "127.0.0.1"
PORT = 18924
# DNS 污染时的兜底 GitHub 官方 IP；运行时始终优先合并系统 DNS 解析结果，
# 使切换网络后无需重启即可自动发现新出口 IP。
#
# WHY 同时收录 web 与 api 两组: GitHub 边缘 IP 在每个 /24 内成对分布 ——
#   .3/.4 服务 github.com (web), .5/.6 服务 api.github.com (API)。
#   实测 2026-12-30: 用 .3/.4 探测 api.github.com 一律返回
#   "301 -> https://github.com/" (只服务 web, 跨主机重定向),
#   导致 API 请求被隧道到错误服务 -> 客户端跟随 301 -> 最终 404。
#   故 API 段必须单独收录 .5/.6。
IP_POOL = [
    # --- github.com (web) ---
    "20.205.243.166", "20.247.166.64",
    "140.82.112.3", "140.82.112.4",
    "140.82.113.3", "140.82.113.4",
    "140.82.114.3", "140.82.114.4",
    "140.82.116.3", "140.82.116.4",
    # --- api.github.com (API) ---
    "20.205.243.168",
    "140.82.112.5", "140.82.112.6",
    "140.82.113.5", "140.82.113.6",
    "140.82.114.5", "140.82.114.6",
    "140.82.116.5", "140.82.116.6",
]
# 慢链路曾需 ~8s 才返回 200；并发探测下 6s/8s 兼顾慢链路与快速失败切换。
CONNECT_TIMEOUT = 6
TLS_TIMEOUT = 8
# WHY TTL 从 60s 降到 20s: 实测本机到 GitHub 的链路是秒级闪烁的 ——
#   同一个 IP 在探测时健康、20s 后可能已不可达。缓存越久越容易把请求隧道到
#   一个已失效的 IP（表现为连接被接受却立刻断开 / git 收到 502）。
HEALTHY_TTL = 20
CTX = ssl.create_default_context()
_healthy = {"ip": None, "ts": 0.0, "host": None}
_lock = threading.Lock()
_probe_lock = threading.Lock()

def resolve_ips(host):
    """动态解析 host 的 A 记录并合并静态池（DNS 结果优先，去重）"""
    ips = []
    try:
        for info in socket.getaddrinfo(host, 443, socket.AF_INET):
            ip = info[4][0]
            if ip not in ips:
                ips.append(ip)
    except Exception:
        pass
    for ip in IP_POOL:
        if ip not in ips:
            ips.append(ip)
    return ips

def probe_tls(ip, host, port):
    """完整 TLS 握手 + 读一行 HTTP 状态, 确认该 IP 对该 host 健康 (200/同主机 3xx)

    WHY 必须拒绝「跨主机重定向」: 池中大量 IP 只服务 github.com, 对 api.github.com
      会回 301 -> https://github.com/。旧实现把 301/302 也当健康, 于是把 api.github.com
      的请求隧道到不服务 API 的 IP —— 客户端跟随 301 落到 github.com 首页, 最终拿到
      404 (实测 2026-12-30: 推送持续 HTTP 404, 而 curl 打 /zen 却返回 200)。
      判定规则: 200 一律健康; 3xx 仅当 Location 仍指向同一 host 时才算健康。
    """
    try:
        s = socket.create_connection((ip, port), timeout=CONNECT_TIMEOUT)
        ss = CTX.wrap_socket(s, server_hostname=host)
        ss.settimeout(TLS_TIMEOUT)
        ss.sendall(f"GET / HTTP/1.1\r\nHost: {host}\r\nUser-Agent: git/2.40\r\nConnection: close\r\n\r\n".encode())
        raw = b""
        while b"\r\n\r\n" not in raw and len(raw) < 4096:
            chunk = ss.recv(1024)
            if not chunk:
                break
            raw += chunk
        head = raw.split(b"\r\n\r\n", 1)[0].decode("utf-8", "ignore")
        lines = head.splitlines()
        if not lines:
            return False
        status = lines[0]
        # 200: 正常服务
        if " 200" in status:
            return True
        # 403: 未鉴权探测被 GitHub 限流 (返回 "Hello future GitHubber!" 特征页) ——
        #   只有真正服务该 host 的边缘节点才会这样回, 故视为健康。
        if " 403" in status:
            return True
        # 3xx: 仅当 Location 仍指向同一 host 才接受
        loc = next((l.split(":", 1)[1].strip() for l in lines
                    if l.lower().startswith("location:")), "")
        if any(code in status for code in ("301", "302", "307", "308")) and loc:
            target = loc.split("//", 1)[-1].split("/", 1)[0].split(":", 1)[0].lower()
            return target == host.lower()
        return False
    except Exception:
        return False

def tunnel_for(ip, host, port):
    """向已验证健康的 IP 建裸 TCP 隧道连接 (git 与其端到端 TLS)"""
    s = socket.create_connection((ip, port), timeout=CONNECT_TIMEOUT)
    return s

def probe_pool_parallel(host, port, predicate):
    """并发探测动态 IP 池, 返回首个通过 predicate 的 IP"""
    pool = resolve_ips(host)
    random.shuffle(pool)
    with ThreadPoolExecutor(max_workers=len(pool)) as ex:
        futs = {ex.submit(predicate, ip, host, port): ip for ip in pool}
        for f in as_completed(futs):
            try:
                if f.result():
                    return futs[f]
            except Exception:
                continue
    return None

def warmup():
    """WHY: 进程刚启动时缓存为空, 后台预热避免 checkout 首个请求撞上冷探测超时"""
    while True:
        ip = probe_pool_parallel("github.com", 443, probe_tls)
        if ip:
            with _lock:
                _healthy["ip"], _healthy["ts"], _healthy["host"] = ip, time.time(), "github.com"
            print(f"warmup: healthy github.com ip = {ip}", flush=True)
            return
        time.sleep(3)

def upstream_connect(host, port):
    global _healthy
    if host == "github.com" or host.endswith(".github.com"):
        now = time.time()
        with _lock:
            cached, ts, cached_host = _healthy["ip"], _healthy["ts"], _healthy["host"]
        # 缓存 IP 仅在同一 host 下免复核；跨 host 时先做一次 TLS 校验，
        # 避免把只服务 api.github.com 的 IP 误用于 github.com。
        if cached and now - ts < HEALTHY_TTL and (cached_host == host or probe_tls(cached, host, port)):
            try:
                return tunnel_for(cached, host, port), cached
            except Exception:
                with _lock:
                    if _healthy["ip"] == cached:
                        _healthy["ip"] = None
        # 并发去重探测, 避免多个 git 请求同时触发整池握手
        with _probe_lock:
            ip = probe_pool_parallel(host, port, probe_tls)
            if ip:
                with _lock:
                    _healthy["ip"], _healthy["ts"], _healthy["host"] = ip, time.time(), host
                try:
                    return tunnel_for(ip, host, port), ip
                except Exception:
                    pass
            # 探测窗口内暂时全超时时, 优先回退到上次健康的缓存 IP
            if cached:
                try:
                    return tunnel_for(cached, host, port), cached
                except Exception:
                    pass
            # 按域名直连兜底（网络恢复且系统 DNS 正常时可直接打通）
            try:
                return socket.create_connection((host, port), timeout=CONNECT_TIMEOUT), host
            except Exception:
                pass
        return None, None
    try:
        return socket.create_connection((host, port), timeout=10), host
    except Exception:
        return None, None

def pipe(a, b):
    try:
        while True:
            d = a.recv(65536)
            if not d:
                break
            b.sendall(d)
    except Exception:
        pass
    finally:
        try:
            b.shutdown(socket.SHUT_WR)
        except Exception:
            pass

def handle(client):
    try:
        data = b""
        while b"\r\n\r\n" not in data:
            c = client.recv(4096)
            if not c:
                return
            data += c
        first = data.split(b"\r\n", 1)[0].decode("utf-8", "ignore")
        parts = first.split()
        if len(parts) < 3 or parts[0] != "CONNECT":
            client.sendall(b"HTTP/1.1 405 Method Not Allowed\r\n\r\n")
            return
        host, port = parts[1].rsplit(":", 1)
        port = int(port)
        up, chosen = upstream_connect(host, port)
        if up is None:
            client.sendall(b"HTTP/1.1 502 Bad Gateway\r\n\r\n")
            return
        client.sendall(b"HTTP/1.1 200 Connection Established\r\n\r\n")
        t = threading.Thread(target=pipe, args=(up, client), daemon=True)
        t.start()
        pipe(client, up)
        t.join(timeout=10)
    except Exception:
        pass
    finally:
        try:
            client.close()
        except Exception:
            pass

srv = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
# WHY 不用 SO_REUSEADDR: 在 Windows 上该选项允许**两个**进程绑定同一端口，
#   内核把后续连接交给后绑定者。若后绑定者是陈旧实例，连接会被接受却无人处理，
#   表现为端口 LISTENING 但 curl 返回 000 / git 收到 CONNECT tunnel failed 502。
#   实测 2026-12-30: 18924 上同时存在两个 python 实例即触发此现象。
#   端口由计划任务独占，不需要 TIME_WAIT 复用；改为端口独占 + 绑定失败即退出，
#   由 ensure-github-connectivity.ps1 负责清理残留实例后再拉起。
try:
    srv.bind((LISTEN, PORT))
except OSError as e:
    print(f"[FATAL] bind {LISTEN}:{PORT} failed: {e} — another instance still holds the port", flush=True)
    raise SystemExit(2)
srv.listen(128)
threading.Thread(target=warmup, daemon=True).start()
print(f"smart proxy v6 (dynamic DNS + parallel probe + host-aware probe + warmup) ready on {LISTEN}:{PORT} (base_pool={len(IP_POOL)})", flush=True)
log_line(f"proxy started on {LISTEN}:{PORT}, pool={len(IP_POOL)} IPs")
# WHY accept 必须包在 try 里: 单次 accept 抛异常 (如连接被重置导致的对端半开连接)
#   会直接终止整个脚本 —— 代理一死, 所有 checkout 立刻失去唯一出口。
#   实测 2026-12-30: 代理被计划任务重启过一次 (PID 7008 -> 17892), 期间
#   127.0.0.1:18924 连接被拒绝, 正在跑的 API 请求全部失败。
while True:
    try:
        c, _ = srv.accept()
    except OSError as e:
        log_line(f"accept error (ignored, keep serving): {e}")
        time.sleep(0.5)
        continue
    threading.Thread(target=handle, args=(c,), daemon=True).start()
