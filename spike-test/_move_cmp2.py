# -*- coding: utf-8 -*-
"""compareview: 把 8 空格缩进的 3 个键移入 string 子块"""
import io
import re

KEYS = ["max_hint", "empty", "empty_hint"]
PAT = re.compile(r"^\s+(%s): " % "|".join(KEYS))

for path in [
    r"F:\sakurafilter-real\frontend\src\i18n\locales\zh-CN.ts",
    r"F:\sakurafilter-real\frontend\src\i18n\locales\en-US.ts",
]:
    lines = io.open(path, encoding="utf-8").read().split("\n")
    start = next(i for i, l in enumerate(lines) if l == "    compareview: {")
    end = next(j for j in range(start + 1, len(lines)) if lines[j] == "    },")
    moved, keep = [], []
    for l in lines[start:end]:
        if PAT.match(l) and l.strip().split(":")[0] in KEYS:
            moved.append("        " + l.strip())
        else:
            keep.append(l)
    if not moved:
        print("skip", path.split("\\")[-1])
        continue
    si = next(i for i, l in enumerate(keep) if l == "      string: {")
    sj = next(j for j in range(si + 1, len(keep)) if keep[j] == "      },")
    keep[sj:sj] = moved
    lines[start:end] = keep
    io.open(path, "w", encoding="utf-8", newline="").write("\n".join(lines))
    print("moved", len(moved), path.split("\\")[-1])
