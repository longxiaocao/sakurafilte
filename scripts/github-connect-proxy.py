import socket, ssl, threading, sys, random, time

LISTEN = "127.0.0.1"
PORT = 18924
# 实测返回 200 的 GitHub 官方 IP
IP_POOL = [
    "20.205.243.166",
    "140.82.112.3", "140.82.112.4",
    "140.82.113.3", "140.82.113.4",
    "140.82.114.3", "140.82.114.4",
    "140.82.116.3",
]
CONNECT_TIMEOUT = 5
TLS_TIMEOUT = 6
MAX_ROUNDS = 3
HEALTHY_TTL = 120
CTX = ssl.create_default_context()
_healthy = {"ip": None, "ts": 0.0}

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

def upstream_connect(host, port):
    global _healthy
    if host == "github.com" or host.endswith(".github.com"):
        # Cache the last TLS-verified IP so repeated git calls skip probe latency.
        now = time.time()
        if _healthy["ip"] and now - _healthy["ts"] < HEALTHY_TTL:
            try:
                return tunnel_for(_healthy["ip"], host, port), _healthy["ip"]
            except Exception:
                _healthy["ip"] = None
        pool = IP_POOL[:]
        random.shuffle(pool)
        for rnd in range(MAX_ROUNDS):
            for ip in pool:
                if probe_tls(ip, host, port):
                    try:
                        tunnel = tunnel_for(ip, host, port)
                        _healthy["ip"], _healthy["ts"] = ip, time.time()
                        return tunnel, ip
                    except Exception:
                        continue
        # Fallback: direct tunnel, git performs its own TLS verification.
        for ip in pool:
            try:
                return tunnel_for(ip, host, port), ip
            except Exception:
                continue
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
print(f"smart proxy v3 (TLS-probed) ready on {LISTEN}:{PORT} (pool={len(IP_POOL)})", flush=True)
while True:
    c, _ = srv.accept()
    threading.Thread(target=handle, args=(c,), daemon=True).start()
