#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""数据质量哨兵: 检测 products.oem_no_display 重复 (非破坏性, 只告警)。

WHY(2026-12-09):
  ProductEndpoints.cs 的 /api/products/{oem} 用 OemNoDisplay 做 OR 匹配。
  该列只有普通 btree (非唯一), 当前零重复, 但已用 OrderBy(Id) 消除查询不确定性。
  为什么不直接加唯一约束:
    - ETL 冲突键是 oem_no_normalized (DISTINCT ON + ON CONFLICT), 与 display 不同口径;
    - stage 表仅 ETL 运行时存在, 无法离线验证 display 是否天然唯一;
    - 硬约束可能让未来 full-load 直接失败 (历史 uq_xrefs_brand_oem3 教训)。
  替代: 每日哨兵检测, 发现重复即告警, 零中断风险。

用法:
  python spike-test/check_data_quality.py
  python spike-test/check_data_quality.py --container sakura-postgres --db sakurafilter

退出码: 0 = 无重复; 2 = 发现重复 (便于调度系统告警); 1 = 查询失败。
"""
from __future__ import annotations

import argparse
import subprocess
import sys

SQL = """
SELECT
    (SELECT count(*) FROM products WHERE oem_no_display IS NOT NULL) AS total,
    (SELECT count(*) FROM (
        SELECT oem_no_display FROM products
        WHERE oem_no_display IS NOT NULL
        GROUP BY oem_no_display HAVING count(*) > 1
    ) d) AS dup_groups,
    (SELECT coalesce(sum(c - 1), 0) FROM (
        SELECT count(*) c FROM products
        WHERE oem_no_display IS NOT NULL
        GROUP BY oem_no_display HAVING count(*) > 1
    ) d) AS extra_rows;
"""


def main() -> int:
    ap = argparse.ArgumentParser(description="products.oem_no_display 重复哨兵")
    ap.add_argument("--container", default="sakura-postgres")
    ap.add_argument("--db", default="sakurafilter")
    ap.add_argument("--user", default="postgres")
    args = ap.parse_args()

    res = subprocess.run(
        ["docker", "exec", args.container, "psql", "-U", args.user, "-d", args.db,
         "-Atc", SQL],
        capture_output=True,
        text=True,
    )
    if res.returncode != 0:
        print(f"[ERROR] psql 查询失败: {res.stderr.strip()[:300]}", file=sys.stderr)
        return 1

    parts = res.stdout.strip().split("|")
    if len(parts) != 3:
        print(f"[ERROR] 无法解析 psql 输出: {res.stdout!r}", file=sys.stderr)
        return 1

    total, dup_groups, extra_rows = (int(x) for x in parts)
    if dup_groups == 0:
        print(f"[OK] oem_no_display 零重复 (检查 {total} 行)")
        return 0

    print(
        f"[WARN] oem_no_display 发现 {dup_groups} 组重复, 多余 {extra_rows} 行 "
        f"(总 {total} 行)。/api/products/{{oem}} 已用 OrderBy(Id) 保证确定性, "
        f"但建议人工核对源数据。",
        file=sys.stderr,
    )
    # 列出前 10 组供诊断
    detail = subprocess.run(
        ["docker", "exec", args.container, "psql", "-U", args.user, "-d", args.db,
         "-Atc",
         "SELECT oem_no_display, count(*) FROM products WHERE oem_no_display IS NOT NULL "
         "GROUP BY oem_no_display HAVING count(*) > 1 ORDER BY count(*) DESC LIMIT 10;"],
        capture_output=True, text=True,
    )
    if detail.returncode == 0:
        for line in detail.stdout.strip().splitlines():
            print(f"       {line}", file=sys.stderr)
    return 2


if __name__ == "__main__":
    sys.exit(main())
