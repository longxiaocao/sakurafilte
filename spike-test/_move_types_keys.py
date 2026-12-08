# -*- coding: utf-8 -*-
"""把误插到 admin.typesview 顶层的键移入 string 子块"""
import io

KEYS = [
    "unclassified_reason_label", "basis_paragraph1", "basis_paragraph2a",
    "basis_paragraph2b", "basis_paragraph2c", "basis_paragraph3",
    "export_csv", "refresh_families", "refresh_families_hint",
    "col_oem", "col_product_name", "no_name", "col_reason", "col_source_row",
    "col_brands", "col_brand_count", "col_xref_rows", "col_app_rows",
    "col_spec", "spec_missing", "spec_present", "footer_hint",
]

for path in [
    r"F:\sakurafilter-real\frontend\src\i18n\locales\zh-CN.ts",
    r"F:\sakurafilter-real\frontend\src\i18n\locales\en-US.ts",
]:
    lines = io.open(path, encoding="utf-8").read().split("\n")
    start = next(i for i, l in enumerate(lines) if l == "    typesview: {")
    end = next(j for j in range(start + 1, len(lines)) if lines[j] == "    },")
    moved, keep = [], []
    for l in lines[start:end]:
        if any(l.startswith("      %s: " % k) for k in KEYS):
            moved.append("  " + l)
        else:
            keep.append(l)
    if not moved:
        print("skip", path.split("\\")[-1]); continue
    si = next(i for i, l in enumerate(keep) if l == "      string: {")
    sj = next(j for j in range(si + 1, len(keep)) if keep[j] == "      },")
    keep[sj:sj] = moved
    lines[start:end] = keep
    io.open(path, "w", encoding="utf-8", newline="").write("\n".join(lines))
    print("moved %d in %s" % (len(moved), path.split("\\")[-1]))
