#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""从 unclassified-products CSV 生成带品类建议的审核清单 (不写生产 DB)。

WHY: 38 条未分类产品的品类口径未明确, 直接改生产 DB 风险过高。
本脚本用可验证信号生成建议 + 置信度 + 依据, 供人工审核后决策。

信号: 同品牌在 cross_references 中已知产品的品类分布众数。
置信度规则:
  HIGH   - 单一品牌, 且众数占比 >= 60%
  MEDIUM - 单一品牌众数占比 30-60%, 或多品牌但 Top1 品类一致
  LOW    - 多品牌 Top1 不一致 / 无品牌分布数据 / 三源皆无产品名

输出: 新 CSV (=原文件 + 4 列建议), 原文件不动。
"""
from __future__ import annotations

import csv
import io
import os
import subprocess
import sys
from collections import Counter, defaultdict

SRC = sys.argv[1] if len(sys.argv) > 1 else "F:/sakura-analysis-20261207/unclassified-products-2026-12-08.csv"
DST = sys.argv[2] if len(sys.argv) > 2 else "F:/sakura-analysis-20261207/unclassified-products-2026-12-08.review.csv"
DB_CONTAINER = os.environ.get("PG_CONTAINER", "sakura-postgres")
DB_NAME = os.environ.get("PG_DB_NAME", "sakurafilter")
GENERIC = {"", "complete filter", "filter", "main filter"}

with io.open(SRC, encoding="utf-8-sig", newline="") as f:
    reader = csv.DictReader(f)
    fields = [k for k in reader.fieldnames if k]  # 丢弃尾部 None 列
    rows = [{k: r.get(k, "") or "" for k in fields} for r in reader]

brands = sorted(
    {b.strip() for r in rows for b in (r.get("涉及品牌") or "").split(",") if b.strip()}
)
if not brands:
    print("没有品牌数据, 无法生成建议")
    sys.exit(1)

# 一次查询取全部品牌的品类分布
quoted = ",".join("'" + b.replace("'", "''") + "'" for b in brands)
sql = (
    "SELECT oem_brand, product_name_1, count(*) FROM cross_references "
    "WHERE product_name_1 IS NOT NULL AND oem_brand IN (" + quoted + ") "
    "GROUP BY 1,2 ORDER BY 1,3 DESC;"
)
res = subprocess.run(
    ["docker", "exec", DB_CONTAINER, "psql", "-U", "postgres", "-d", DB_NAME, "-Atc", sql],
    capture_output=True,
    text=True,
)
if res.returncode != 0:
    print("查询失败:", res.stderr.strip()[:500])
    sys.exit(1)

dist: dict[str, list[tuple[str, int]]] = defaultdict(list)
for line in res.stdout.strip().splitlines():
    parts = line.split("|")
    if len(parts) != 3:
        continue
    brand, name, cnt = parts
    if name.strip().lower() in GENERIC:
        continue
    dist[brand].append((name.strip(), int(cnt)))

# 对每个品牌, 汇总其 Top 品类 (按计数降序), 同时给出该品牌非泛化总数
brand_top: dict[str, tuple[str, float, int]] = {}
for brand in brands:
    items = dist.get(brand, [])
    total = sum(c for _, c in items)
    if not total:
        continue
    top_name, top_cnt = items[0]
    brand_top[brand] = (top_name, top_cnt / total, total)

EXTRA = ["建议品类", "置信度", "判断依据", "建议动作(人工确认后执行)"]
out_fields = fields + EXTRA
review_rows = []

for r in rows:
    row_brands = [b.strip() for b in (r.get("涉及品牌") or "").split(",") if b.strip()]
    tops = [(b, brand_top[b]) for b in row_brands if b in brand_top]
    no_name = "三源皆无产品名" in (r.get("缺失原因") or "")

    if not tops:
        suggestion, confidence, basis = "", "LOW", "无品牌品类分布数据"
    else:
        top_names = {v[0] for _, v in tops}
        single = len(tops) == 1
        best_brand, (best_name, best_ratio, best_total) = tops[0]
        summary = "; ".join(f"{b}:{v[0]}({v[1]:.0%},n={v[2]})" for b, v in tops[:3])
        if single and best_ratio >= 0.6:
            confidence = "HIGH"
        elif len(top_names) == 1:
            confidence = "MEDIUM"
        elif best_ratio >= 0.5:
            confidence = "MEDIUM"
        else:
            confidence = "LOW"
        suggestion, basis = best_name, summary

    if no_name:
        confidence = "LOW"  # 补产品名涉及业务判断, 一律低置信
        action = "人工确认该号是否保留; 若保留, 补含品类的产品名"
    elif confidence == "HIGH":
        action = f"审核后可将 products.product_name_1 改为 {suggestion}, type 同步调整"
    else:
        action = f"人工审核品牌分布后决定品类 (候选: {suggestion or '无'})"

    nr = dict(r)
    nr["建议品类"] = suggestion
    nr["置信度"] = confidence
    nr["判断依据"] = basis
    nr["建议动作(人工确认后执行)"] = action
    review_rows.append(nr)

with io.open(DST, "w", encoding="utf-8-sig", newline="") as f:
    writer = csv.DictWriter(f, fieldnames=out_fields, extrasaction="ignore")
    writer.writeheader()
    writer.writerows(review_rows)

conf = Counter(r["置信度"] for r in review_rows)
print(f"已生成审核清单: {DST}")
print(f"总行数: {len(review_rows)}, 置信度分布: {dict(conf)}")
print("注意: 本脚本不写生产 DB; 所有改动需人工审核后另行执行。")
