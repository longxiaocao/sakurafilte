# -*- coding: utf-8 -*-
"""把误插到 admin.perfview 顶层的 9 个键移入 string 子块"""
import io

KEYS = [
    "subtitle", "response_time", "p50_median", "error_requests",
    "token_rotation", "token_preview", "previous_token_len",
    "no_previous_token", "last_rotated",
]

for path in [
    r"F:\sakurafilter-real\frontend\src\i18n\locales\zh-CN.ts",
    r"F:\sakurafilter-real\frontend\src\i18n\locales\en-US.ts",
]:
    lines = io.open(path, encoding="utf-8").read().split("\n")
    # 1) 找 perfview 块
    start = next(i for i, l in enumerate(lines) if l == "    perfview: {")
    end = next(j for j in range(start + 1, len(lines)) if lines[j] == "    },")
    # 2) 抽出待移动行
    moved, keep = [], []
    for l in lines[start:end]:
        if any(l.startswith("      %s: " % k) for k in KEYS):
            moved.append("  " + l)   # 6 空格 -> 8 空格 (进 string 子块)
        else:
            keep.append(l)
    if not moved:
        print("skip", path.split("\\")[-1]); continue
    # 3) 找 string 子块闭合行 (8 空格 '      },')
    body = keep
    si = next(i for i, l in enumerate(body) if l == "      string: {")
    sj = next(j for j in range(si + 1, len(body)) if body[j] == "      },")
    body[sj:sj] = moved
    lines[start:end] = body
    io.open(path, "w", encoding="utf-8", newline="").write("\n".join(lines))
    print("moved %d keys in %s" % (len(moved), path.split("\\")[-1]))
