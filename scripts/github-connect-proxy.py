import socket, ssl, threading, sys, random, time
from concurrent.futures import ThreadPoolExecutor, as_completed

LISTEN = "127.0.0.1"
PORT = 18924
# 实测返回 200 的 GitHub 官方 IP
IP_POOL = [
    "20.205.243.166", "20.247.166.64",
    "140.82.112.3", "140.82.112.4",
    "140.82.113.3", "140.82.113.4",
    "140.82.114.3", "140.82.114.4",
    "140.82.116.3",
]
# WHY: 出口链路偶发高延迟（实测个别官方 IP 需 ~8s 才返回 HTTP 200），
#   原先 3s/4s 会把慢但健康的 IP 误判为不可达并回 502；并发探测下放宽超时不增加总等待。
CONNECT_TIMEOUT = 9
TLS_TIMEOUT = 10
HEALTHY_TTL = 120
CTX = ssl.create_default_context()
_healthy = {"ip": None, "ts": 0.0}
_lock = threading.Lock()
_probe_lock = threading.Lock()

def probe_tls(ip, host, port):
    """完整 TLS 握手 + 读一行 HTTP 状态, 确认该 IP 健康 (返回 200/301/302)"""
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
    """并发探测 IP 池, 返回首个通过 predicate 的 IP; 串行 3 轮最坏 >100s, 并发 <10s"""
    pool = IP_POOL[:]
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
                _healthy["ip"], _healthy["ts"] = ip, time.time()
            print(f"warmup: healthy github.com ip = {ip}", flush=True)
            return
        time.sleep(3)

def upstream_connect(host, port):
    global _healthy
    if host == "github.com" or host.endswith(".github.com"):
        now = time.time()
        with _lock:
            cached, ts = _healthy["ip"], _healthy["ts"]
        if cached and now - ts < HEALTHY_TTL:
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
                    _healthy["ip"], _healthy["ts"] = ip, time.time()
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
            # 直连兜底: git 自行完成端到端 TLS 校验
            def _try_tunnel(ip, h, p):
                try:
                    tunnel_for(ip, h, p).close()
                    return True
                except Exception:
                    return False
            fallback = probe_pool_parallel(host, port, _try_tunnel)
            if fallback:
                return tunnel_for(fallback, host, port), fallback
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
print(f"smart proxy v4 (parallel probe + warmup) ready on {LISTEN}:{PORT} (pool={len(IP_POOL)})", flush=True)
while True:
    c, _ = srv.accept()
    threading.Thread(target=handle, args=(c,), daemon=True).start()
