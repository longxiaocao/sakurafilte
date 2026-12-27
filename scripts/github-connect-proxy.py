import socket, ssl, threading, sys, random, time
from concurrent.futures import ThreadPoolExecutor, as_completed

LISTEN = "127.0.0.1"
PORT = 18924
# DNS 污染时的兜底 GitHub 官方 IP；运行时始终优先合并系统 DNS 解析结果，
# 使切换网络后无需重启即可自动发现新出口 IP。
IP_POOL = [
    "20.205.243.166", "20.247.166.64",
    "140.82.112.3", "140.82.112.4",
    "140.82.113.3", "140.82.113.4",
    "140.82.114.3", "140.82.114.4",
    "140.82.116.3",
]
# 慢链路曾需 ~8s 才返回 200；并发探测下 6s/8s 兼顾慢链路与快速失败切换。
CONNECT_TIMEOUT = 6
TLS_TIMEOUT = 8
HEALTHY_TTL = 60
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
    """完整 TLS 握手 + 读一行 HTTP 状态, 确认该 IP 对该 host 健康 (200/301/302)"""
    try:
        s = socket.create_connection((ip, port), timeout=CONNECT_TIMEOUT)
        ss = CTX.wrap_socket(s, server_hostname=host)
        ss.settimeout(TLS_TIMEOUT)
        ss.sendall(f"GET / HTTP/1.1\r\nHost: {host}\r\nUser-Agent: git/2.40\r\nConnection: close\r\n\r\n".encode())
        line = ss.recv(120).split(b"\r\n", 1)[0].decode("utf-8", "ignore")
        ss.close()
        return any(code in line for code in ("200", "301", "302"))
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
srv.setsockopt(socket.SOL_SOCKET, socket.SO_REUSEADDR, 1)
srv.bind((LISTEN, PORT))
srv.listen(128)
threading.Thread(target=warmup, daemon=True).start()
print(f"smart proxy v5 (dynamic DNS + parallel probe + warmup) ready on {LISTEN}:{PORT} (base_pool={len(IP_POOL)})", flush=True)
while True:
    c, _ = srv.accept()
    threading.Thread(target=handle, args=(c,), daemon=True).start()
