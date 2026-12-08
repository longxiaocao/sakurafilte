# -*- coding: utf-8 -*-
"""把 compareview/usersview 误插到命名空间顶层的键移入 string 子块"""
import io

MOVES = {
    "compareview": ["max_hint", "empty", "empty_hint"],
    "usersview": ["confirm_reset"],
}

for path in [
    r"F:\sakurafilter-real\frontend\src\i18n\locales\zh-CN.ts",
    r"F:\sakurafilter-real\frontend\src\i18n\locales\en-US.ts",
]:
    for ns, keys in MOVES.items():
        lines = io.open(path, encoding="utf-8").read().split("\n")
        start = next(i for i, l in enumerate(lines) if l == "    %s: {" % ns)
        end = next(j for j in range(start + 1, len(lines)) if lines[j] == "    },")
        moved, keep = [], []
        for l in lines[start:end]:
            if any(l.startswith("      %s: " % k) for k in keys):
                moved.append("  " + l)
            else:
                keep.append(l)
        if not moved:
            print("skip", ns)
            continue
        si = next(i for i, l in enumerate(keep) if l == "      string: {")
        sj = next(j for j in range(si + 1, len(keep)) if keep[j] == "      },")
        keep[sj:sj] = moved
        lines[start:end] = keep
        io.open(path, "w", encoding="utf-8", newline="").write("\n".join(lines))
        print("moved", ns, len(moved))
