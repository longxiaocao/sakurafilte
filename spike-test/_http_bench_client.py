"""压测专用 HTTP 客户端: keep-alive + 请求头/体一次 write + 大缓冲读响应。

WHY 需要它 (2026-12-08, 诊断见 docs/perf-regression-gate.md §8):
  原压测用 urllib.request, 每个请求都有两笔与「服务端性能」无关的开销:

  1) 每次新建 TCP 连接 (Connection: close)。
     实测: 打 /health/live (18 字节响应) 在 c100 下, 客户端观测 P95 = 118.6ms,
     而同一时刻后端 prometheus-net 直方图的服务端 P95 只有 40ms。
     → 仪器测到的主要是连接建立/拆除, 不是搜索本身。

  2) urllib/http.client 把请求头和请求体分两次 write。
     第二次 write 会被 Nagle 挡住, 直到对端延迟 ACK (Windows 默认 40ms) 才发出去;
     请求体迟到 → 服务端读 body 时阻塞 → 每个请求平白多约 40ms。
     实测: 同一连接、同一请求、同一服务端:
       裸 socket 一次 write            → 3.9ms
       http.client 头/体两次 write      → 44ms

  本客户端三条都规避:
    - 每线程一条 keep-alive 连接 (真实浏览器/前端也是复用连接);
    - 请求头 + 请求体一次 sendall (避开 Nagle 与延迟 ACK 的交互);
    - 大缓冲 recv 一次性取回响应体 (减少小包读与窗口收缩)。
  得到的数字才反映服务端延迟。**红线阈值不变, 只换仪器。**

兼容性: 仅用标准库 (CI 用 setup-python 装的是裸 3.12, 没有 requests/urllib3)。
"""
import socket
import threading
import time

__all__ = ["KeepAliveHttpClient", "HttpResult"]


class HttpResult:
    """一次请求的结果: 耗时(ms) / 状态码 / 响应体。"""

    __slots__ = ("elapsed_ms", "status", "body")

    def __init__(self, elapsed_ms: float, status: int, body: bytes):
        self.elapsed_ms = elapsed_ms
        self.status = status
        self.body = body


class KeepAliveHttpClient:
    """线程安全的 keep-alive HTTP 客户端 (每线程一条连接)。

    用法:
        client = KeepAliveHttpClient("localhost", 25148, "/api/public/search/aggregate")
        r = client.post_json(b'{"page":1}')
        print(r.elapsed_ms, r.status)
    """

    _RECV_SIZE = 262144  # 256KB —— 90KB 级响应一次读完, 避免窗口收缩

    def __init__(self, host: str, port: int, path: str, timeout: float = 30.0,
                 keep_alive: bool = True):
        self.host = host
        self.port = port
        self.path = path
        self.timeout = timeout
        self.keep_alive = keep_alive
        self._local = threading.local()

    # ---------- 连接管理 ----------

    def _sock(self):
        s = getattr(self._local, "sock", None)
        if s is None:
            s = socket.create_connection((self.host, self.port), timeout=self.timeout)
            s.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
            s.settimeout(self.timeout)
            self._local.sock = s
        return s

    def _drop(self):
        s = getattr(self._local, "sock", None)
        if s is not None:
            try:
                s.close()
            except OSError:
                pass
            self._local.sock = None

    def close(self):
        self._drop()

    # ---------- 请求 ----------

    def _build(self, method: bytes, path: str, body: bytes, extra_headers: bytes) -> bytes:
        conn_hdr = b"Connection: keep-alive\r\n" if self.keep_alive else b"Connection: close\r\n"
        head = (method + b" " + path.encode("ascii") + b" HTTP/1.1\r\n"
                + b"Host: " + self.host.encode("ascii") + b":" + str(self.port).encode() + b"\r\n"
                + conn_hdr
                + extra_headers)
        if method == b"POST":
            head += (b"Content-Type: application/json\r\n"
                     + b"Content-Length: " + str(len(body)).encode() + b"\r\n")
        return head + b"\r\n" + body

    def post_json(self, body: bytes, extra_headers: bytes = b"") -> HttpResult:
        """POST 一个 JSON 请求。返回耗时/状态码/响应体。

        连接被对端关闭时会自动重连重试一次 (keep-alive 的正常现象)。
        """
        return self._request(b"POST", self.path, body, extra_headers)

    def get(self, path: str, extra_headers: bytes = b"") -> HttpResult:
        """GET 请求 (path 含 query string)。"""
        return self._request(b"GET", path, b"", extra_headers)

    def _request(self, method: bytes, path: str, body: bytes, extra_headers: bytes) -> HttpResult:
        last_err = None
        for attempt in range(2):
            try:
                s = self._sock()
                t0 = time.perf_counter()
                s.sendall(self._build(method, path, body, extra_headers))
                status, resp = self._read_response(s)
                elapsed = (time.perf_counter() - t0) * 1000
                if not self.keep_alive:
                    self._drop()
                return HttpResult(elapsed, status, resp)
            except Exception as e:  # 连接被关/超时 → 重连重试
                last_err = e
                self._drop()
                if attempt == 1:
                    break
        raise last_err

    # ---------- 响应解析 ----------

    def _read_response(self, s: socket.socket):
        buf = b""
        while b"\r\n\r\n" not in buf:
            d = s.recv(self._RECV_SIZE)
            if not d:
                raise ConnectionError("连接在响应头到达前被关闭")
            buf += d

        head, _, rest = buf.partition(b"\r\n\r\n")
        lines = head.split(b"\r\n")
        try:
            status = int(lines[0].split(b" ")[1])
        except Exception:
            raise ConnectionError(f"无法解析状态行: {lines[0][:80]!r}")

        headers = {}
        for line in lines[1:]:
            if b":" in line:
                k, _, v = line.partition(b":")
                headers[k.strip().lower()] = v.strip()

        if b"chunked" in headers.get(b"transfer-encoding", b"").lower():
            rest = self._read_chunked(s, rest)
        else:
            n = int(headers.get(b"content-length", b"0"))
            while len(rest) < n:
                d = s.recv(self._RECV_SIZE)
                if not d:
                    raise ConnectionError("响应体未收全即断开")
                rest += d
            rest = rest[:n]

        # keep-alive 时若服务端声明 close, 主动丢弃连接
        if headers.get(b"connection", b"").lower() == b"close":
            self._drop()
        return status, rest

    @staticmethod
    def _read_chunked(s: socket.socket, buf: bytes) -> bytes:
        out = bytearray()
        while True:
            # 取 chunk size 行
            while b"\r\n" not in buf:
                d = s.recv(KeepAliveHttpClient._RECV_SIZE)
                if not d:
                    raise ConnectionError("chunked 响应未收全即断开")
                buf += d
            line, _, buf = buf.partition(b"\r\n")
            size = int(line.split(b";")[0], 16)
            if size == 0:
                # 结束块后可能还有 trailer, 直接丢弃剩余
                break
            while len(buf) < size + 2:
                d = s.recv(KeepAliveHttpClient._RECV_SIZE)
                if not d:
                    raise ConnectionError("chunked 响应未收全即断开")
                buf += d
            out += buf[:size]
            buf = buf[size + 2:]
        return bytes(out)
