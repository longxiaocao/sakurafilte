#!/usr/bin/env python3
"""
sitemap 端到端可用性校验 (SEO 死链哨兵)。

WHY 需要这个脚本:
    SitemapEndpoints 生成的 URL 与详情页 GetBySlugSegmentsAsync 的校验规则是两处独立逻辑,
    历史上二者不一致导致 sitemap 全量 URL 404 (2026-12-09 实测发现, 自 Phase 4 首发即存在)。
    单测只校验 XML 结构和 slug 格式, 无法发现"生成的 URL 打不开"这类跨层缺陷。
    本脚本做真正的端到端: 抓 sitemap -> 逐个访问 -> 断言 200。

用法:
    python spike-test/_verify_sitemap_urls.py                      # 默认抽样 300 条
    python spike-test/_verify_sitemap_urls.py --all                # 全量 (1 万条约 2 分钟)
    python spike-test/_verify_sitemap_urls.py --base http://localhost:5148 --sample 500

退出码:
    0  全部可访问
    1  存在不可访问 URL (打印明细, 便于定位)
    2  sitemap 抓取失败
"""
from __future__ import annotations

import argparse
import random
import sys
import urllib.error
import urllib.request
from concurrent.futures import ThreadPoolExecutor
from typing import List, Tuple

TIMEOUT = 20
UA = {"User-Agent": "SakuraFilter-SitemapAudit/1.0"}


def fetch(url: str) -> Tuple[int, bytes]:
    req = urllib.request.Request(url, headers=UA)
    try:
        with urllib.request.urlopen(req, timeout=TIMEOUT) as resp:
            return resp.status, resp.read()
    except urllib.error.HTTPError as e:
        return e.code, b""
    except Exception as e:  # 网络层异常统一记为 0
        return 0, str(e).encode()[:200]


def collect_urls(base: str, max_shards: int = 200) -> List[str]:
    """展开 sitemap index -> 各分片 -> 全部 <loc>。"""
    status, body = fetch(f"{base}/sitemap.xml")
    if status != 200:
        print(f"[FATAL] /sitemap.xml 返回 {status}", file=sys.stderr)
        sys.exit(2)

    urlset = set()
    text = body.decode("utf-8", "ignore")
    if "<sitemapindex" in text:
        shards = _extract_locs(text)[:max_shards]
        print(f"  索引含 {len(shards)} 个分片")
        for shard in shards:
            st, sb = fetch(shard)
            if st != 200:
                print(f"  [WARN] 分片 {shard} 返回 {st}")
                continue
            urlset.update(_extract_locs(sb.decode("utf-8", "ignore")))
    else:
        urlset.update(_extract_locs(text))
    return sorted(urlset)


def _extract_locs(xml: str) -> List[str]:
    out = []
    idx = 0
    while True:
        s = xml.find("<loc>", idx)
        if s < 0:
            break
        e = xml.find("</loc>", s)
        if e < 0:
            break
        out.append(xml[s + 5:e].strip())
        idx = e + 6
    return out


def check(url: str) -> Tuple[str, int]:
    status, _ = fetch(url)
    return url, status


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", default="http://localhost:5148")
    ap.add_argument("--sample", type=int, default=300)
    ap.add_argument("--all", action="store_true")
    ap.add_argument("--seed", type=int, default=20261209)
    args = ap.parse_args()

    print(f"==> 抓取 sitemap: {args.base}")
    urls = collect_urls(args.base.rstrip("/"))
    if not urls:
        print("[FATAL] sitemap 中没有任何 URL", file=sys.stderr)
        return 2
    print(f"  sitemap 总 URL: {len(urls)}")

    targets = urls
    if not args.all and len(urls) > args.sample:
        random.seed(args.seed)
        targets = random.sample(urls, args.sample)
    print(f"==> 校验 {len(targets)} 条 (并发 8)")

    results: List[Tuple[str, int]] = []
    with ThreadPoolExecutor(max_workers=8) as pool:
        for i, r in enumerate(pool.map(check, targets), 1):
            results.append(r)
            if i % 50 == 0:
                print(f"    ...{i}/{len(targets)}")

    ok = [r for r in results if r[1] == 200]
    bad = [r for r in results if r[1] != 200]

    print(f"\n=== 结果 ===")
    print(f"  200: {len(ok)}   非200: {len(bad)}   可用率: {len(ok) / len(results) * 100:.1f}%")

    if bad:
        # 按状态码分组, 便于快速定位共性原因
        by_code = {}
        for url, code in bad:
            by_code.setdefault(code, []).append(url)
        for code, items in sorted(by_code.items()):
            print(f"\n  [{code}] {len(items)} 条:")
            for u in items[:10]:
                print(f"    {u}")
            if len(items) > 10:
                print(f"    ... 其余 {len(items) - 10} 条")
        return 1

    print("  全部可访问 ✅")
    return 0


if __name__ == "__main__":
    sys.exit(main())
