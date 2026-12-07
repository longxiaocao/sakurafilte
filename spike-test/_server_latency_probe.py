"""从后端 prometheus-net 直方图取「服务端自身」的延迟分布 (best-effort 诊断)。

WHY 需要它 (2026-12-08):
  客户端观测的延迟里混着「压测机 → Docker 网关 → Kestrel」这一段链路开销
  (实测 c100 下客户端 P95 94ms, 而服务端直方图 P95 只有 7ms)。
  门禁要看的是服务端自己的延迟, 所以把服务端直方图一并取出来打印:
    - 客户端 P95 仍是判定依据 (端到端, 贴近用户感受);
    - 服务端 P95 作为诊断输出, 用于判断「变慢的是应用还是链路」。

  取不到 /metrics 时静默降级 (只少打印一行, 不影响门禁判定)。
"""
import json
import re
import urllib.request


def _scrape(base: str):
    raw = urllib.request.urlopen(base.rstrip("/") + "/metrics", timeout=20).read().decode("utf-8", "replace")
    buckets, sums, counts = {}, {}, {}
    for line in raw.splitlines():
        if line.startswith("#"):
            continue
        if line.startswith("http_request_duration_seconds_bucket"):
            m = re.search(r'endpoint="([^"]*)"', line)
            le = re.search(r'le="([^"]*)"', line)
            val = float(line.rsplit(" ", 1)[1])
            buckets.setdefault(m.group(1) if m else "?", {})[le.group(1)] = val
        elif line.startswith("http_request_duration_seconds_sum"):
            m = re.search(r'endpoint="([^"]*)"', line)
            sums[m.group(1) if m else "?"] = float(line.rsplit(" ", 1)[1])
        elif line.startswith("http_request_duration_seconds_count"):
            m = re.search(r'endpoint="([^"]*)"', line)
            counts[m.group(1) if m else "?"] = float(line.rsplit(" ", 1)[1])
    return {"buckets": buckets, "sums": sums, "counts": counts}


def _percentile(buckets, p):
    keys = sorted(buckets.keys(), key=lambda k: float("inf") if k == "+Inf" else float(k))
    total = buckets.get("+Inf", 0)
    if total <= 0:
        return None
    target = total * p
    prev_le, prev_cum = 0.0, 0.0
    for k in keys:
        cum = buckets[k]
        if cum >= target:
            if k == "+Inf":
                return prev_le
            le = float(k)
            if cum == prev_cum:
                return le
            return prev_le + (le - prev_le) * (target - prev_cum) / (cum - prev_cum)
        prev_le = float(k) if k != "+Inf" else prev_le
        prev_cum = cum
    return None


class ServerLatencyProbe:
    """包住一次压测, 输出服务端侧的 P50/P95/P99 (毫秒)。"""

    ENDPOINT_HINT = "aggregate"

    def __init__(self, base: str):
        self.base = base
        self.before = None
        self.available = True

    def start(self):
        try:
            self.before = _scrape(self.base)
        except Exception:
            self.available = False

    def report(self) -> str:
        if not self.available or not self.before:
            return "(服务端直方图不可用, 已跳过)"
        try:
            after = _scrape(self.base)
        except Exception:
            return "(服务端直方图读取失败, 已跳过)"
        out = []
        for ep in after["buckets"]:
            if self.ENDPOINT_HINT not in ep:
                continue
            b = self.before["buckets"].get(ep, {})
            a = after["buckets"].get(ep, {})
            db = {k: a.get(k, 0) - b.get(k, 0) for k in set(a) | set(b)}
            n = after["counts"].get(ep, 0) - self.before["counts"].get(ep, 0)
            s = after["sums"].get(ep, 0) - self.before["sums"].get(ep, 0)
            if n <= 0:
                continue
            p50 = _percentile(db, 0.50) or 0
            p95 = _percentile(db, 0.95) or 0
            p99 = _percentile(db, 0.99) or 0
            out.append(f"服务端 {ep}: n={int(n)} mean={s / n * 1000:.1f}ms "
                       f"P50={p50 * 1000:.1f}ms P95={p95 * 1000:.1f}ms P99={p99 * 1000:.1f}ms")
        return "\n".join(out) if out else "(服务端直方图无新增样本)"
