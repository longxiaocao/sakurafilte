# -*- coding: utf-8 -*-
"""修复: 追加键前一行 '      }' 缺逗号导致的语法错误"""
import io
import re

KEY_LINE = re.compile(r"^      \w+: ")

for path in [
    r"F:\sakurafilter-real\frontend\src\i18n\locales\zh-CN.ts",
    r"F:\sakurafilter-real\frontend\src\i18n\locales\en-US.ts",
]:
    lines = io.open(path, encoding="utf-8").read().split("\n")
    fixed = 0
    for i in range(1, len(lines)):
        if KEY_LINE.match(lines[i]) and lines[i - 1] == "      }":
            lines[i - 1] = "      },"
            fixed += 1
    io.open(path, "w", encoding="utf-8", newline="").write("\n".join(lines))
    print(path.split("\\")[-1], "fixed", fixed)
