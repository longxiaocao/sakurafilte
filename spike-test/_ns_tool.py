# -*- coding: utf-8 -*-
"""按缩进定位命名空间块并追加键 (中英同步) 的通用工具"""
import io

ZH = r"F:\sakurafilter-real\frontend\src\i18n\locales\zh-CN.ts"
EN = r"F:\sakurafilter-real\frontend\src\i18n\locales\en-US.ts"


def find_block(lines, ns):
    """返回 (start_idx, end_idx) —— ns 块的 '{' 行下标 与 闭合 '},' 行下标"""
    head = "    %s: {" % ns
    for i, line in enumerate(lines):
        if line == head:
            # 该块缩进 4 -> 闭合行是 '    },'
            for j in range(i + 1, len(lines)):
                if lines[j] == "    },":
                    return i, j
            raise SystemExit("no close for %s" % ns)
    raise SystemExit("ns not found: %s" % ns)


def append_keys(path, ns, add_text):
    lines = io.open(path, encoding="utf-8").read().split("\n")
    s, e = find_block(lines, ns)
    payload = add_text.rstrip("\n").split("\n")
    lines[e:e] = payload
    io.open(path, "w", encoding="utf-8", newline="").write("\n".join(lines))
    print("  + %s (%d keys)" % (ns, len(payload)))


def add_namespace(path, ns, body_text):
    """在 admin: 块末尾前插入新命名空间 (admin 是 2 空格缩进的顶层块)"""
    lines = io.open(path, encoding="utf-8").read().split("\n")
    for i, line in enumerate(lines):
        if line == "  admin: {":
            for j in range(i + 1, len(lines)):
                if lines[j] == "  },":
                    payload = ["    %s: {" % ns] + body_text.rstrip("\n").split("\n") + ["    },"]
                    lines[j:j] = payload
                    io.open(path, "w", encoding="utf-8", newline="").write("\n".join(lines))
                    print("  * admin.%s (new)" % ns)
                    return
            raise SystemExit("no close for admin")
    raise SystemExit("admin block not found")


def append_top(path, ns, add_text):
    """在顶层命名空间 (2 空格缩进) 末尾追加键"""
    lines = io.open(path, encoding="utf-8").read().split("\n")
    head = "  %s: {" % ns
    for i, line in enumerate(lines):
        if line == head:
            for j in range(i + 1, len(lines)):
                if lines[j] == "  },":
                    payload = add_text.rstrip("\n").split("\n")
                    lines[j:j] = payload
                    io.open(path, "w", encoding="utf-8", newline="").write("\n".join(lines))
                    print("  + %s (%d keys)" % (ns, len(payload)))
                    return
    raise SystemExit("top ns not found: %s" % ns)
