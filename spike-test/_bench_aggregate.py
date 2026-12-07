"""聚合搜索压测 (生产前台主路径 POST /api/public/search/aggregate)

2026-08-16: 前端用户主路径是 /search/aggregate, 旧 /api/search 仅为降级/遗留路径,
  故压测应打 aggregate 端点才反映生产真实性能 (含 EnrichFromPgAsync 富化缓存)。
2026-12-07: perf 栈与本机 E2E 栈端口隔离后, perf backend 为 25148 (可用 BASE_URL 覆盖)。
2026-12-08: 换用 keep-alive 压测客户端 (spike-test/_http_bench_client.py)。
  WHY: 原 urllib 版本每次新建 TCP 连接 + 请求头/体分两次 write, 在本机 Docker/WSL2
  网关上会引入 ~119ms(c100 连接开销) 与 ~40ms(Nagle×延迟ACK) 的纯仪器开销 ——
  实测同一服务端: 裸 socket 单次 write 3.9ms vs urllib 44ms vs http.client 44ms。
  改用新客户端后, 测出来的延迟才反映服务端本身。**红线阈值未变。**

用法: BASE_URL=http://localhost:25148 python spike-test/_bench_aggregate.py [--rounds 10]
"""
import argparse, json, os, time
from concurrent.futures import ThreadPoolExecutor
from urllib.parse import urlparse

from _http_bench_client import KeepAliveHttpClient

BASE = None
CLIENT = None


def build_body(item):
    q_type, q_text, type_val, m_brand, m_model, h1, tol = item
    body = {"page": 1, "pageSize": 20}
    if q_text is not None: body["q"] = q_text
    if type_val is not None: body["type"] = type_val
    if h1 is not None: body["h1"] = h1
    body["tolerance"] = tol or 5
    return json.dumps(body).encode()


def agg_req(item):
    body = build_body(item)
    try:
        r = CLIENT.post_json(body)
        return (r.elapsed_ms, r.status)
    except Exception:
        return (0.0, 0)


def bench(cc, rounds):
    qs = json.load(open('spike-test/bench_queries_public.json', encoding='utf-8'))['queries']
    tasks = qs * rounds
    t0 = time.perf_counter()
    with ThreadPoolExecutor(max_workers=cc) as ex:
        res = list(ex.map(agg_req, tasks))
    wall = time.perf_counter() - t0
    lats = sorted(r[0] for r in res); n = len(lats)
    errs = [(r[1], i) for i, r in enumerate(res) if r[1] != 200]
    p50, p95, p99 = lats[int(n*0.5)], lats[min(n-1, int(n*0.95))], lats[min(n-1, int(n*0.99))]
    thr = int(n / wall) if wall > 0 else 0
    print(f"concurrency_{cc} | P50={p50:7.1f} | P95={p95:7.1f} | P99={p99:7.1f} | n={n} | "
          f"errors={len(errs)} | 吞吐={thr} req/s")
    return {"p50_ms": round(p50,1), "p95_ms": round(p95,1), "p99_ms": round(p99,1),
            "count": n, "errors": len(errs), "throughput_rps": thr}

if __name__ == '__main__':
    ap = argparse.ArgumentParser()
    ap.add_argument('--rounds', type=int, default=10)
    ap.add_argument('--concurrency', type=int, default=None)
    args = ap.parse_args()
    BASE = os.environ.get('BASE_URL', 'http://localhost:55148')
    u = urlparse(BASE)
    CLIENT = KeepAliveHttpClient(u.hostname or "localhost", u.port or 80,
                                 "/api/public/search/aggregate")
    cc_list = [args.concurrency] if args.concurrency else [1, 10, 50, 100]
    print(f"aggregate 压测 BASE={BASE} queries=37 x {args.rounds} 轮/档 (keep-alive 客户端)")
    out = {"concurrency": {}}
    for cc in cc_list:
        out["concurrency"][f"concurrency_{cc}"] = bench(cc, args.rounds)
    json.dump(out, open('spike-test/_bench_aggregate_results.json', 'w'), indent=1)
    print("结果已写入 spike-test/_bench_aggregate_results.json")
