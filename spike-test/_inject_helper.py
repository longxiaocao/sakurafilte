# -*- coding: utf-8 -*-
"""批3 字典键注入 (中英同步): perfview / alertsview / etlview 扩展 +
   新建 oemcatalogcompareview / oemqualityview / oemcatalogview /
   sitecontentview / storageview / compareview 扩展 + error.clipboardReport
"""
import io

ZH = r"F:\sakurafilter-real\frontend\src\i18n\locales\zh-CN.ts"
EN = r"F:\sakurafilter-real\frontend\src\i18n\locales\en-US.ts"

# (中文锚点, 中文追加, 英文锚点, 英文追加)
SPEC = [
    # ---------- admin.perfview.string ----------
    (
        "      string: {\n",
        """        subtitle: 'P5.5 后端性能埋点 — P50/P95/P99 + 错误率 + 健康探针 + Token 轮转状态',
        response_time: '响应时间 (最近 {count} 条样本)',
        p50_median: 'P50 (中位数)',
        error_requests: '错误请求',
        token_rotation: 'X-Admin-Token 轮转状态',
        token_preview: '{prefix}…({len} 字)',
        previous_token_len: '{len} 字 (过渡期)',
        no_previous_token: '无 (稳定期)',
        last_rotated: '上次轮转时间',
""",
        None, None,
    ),
]


def _find_block_start(s, ns):
    """定位 '    <ns>: {' 的字符下标"""
    return s.index("    %s: {\n" % ns)


def _find_block_end(s, start):
    """从 start 起找同级的 '\n    },' 结束位置"""
    i = s.index("\n    },", start)
    return i


def inject_into_ns(path, ns, add_lines, after_key):
    """在 ns 块内 after_key 那一行之后插入 add_lines"""
    s = io.open(path, encoding="utf-8").read()
    st = _find_block_start(s, ns)
    en = _find_block_end(s, st)
    block = s[st:en]
    anchor = None
    for line in block.split("\n"):
        if after_key in line:
            anchor = line + "\n"
            break
    if anchor is None:
        raise SystemExit("key %r not found in %s/%s" % (after_key, path, ns))
    if block.count(anchor) != 1:
        raise SystemExit("anchor not unique in %s/%s: %d" % (path, ns, block.count(anchor)))
    newblock = block.replace(anchor, anchor + add_lines, 1)
    s = s[:st] + newblock + s[en:]
    io.open(path, "w", encoding="utf-8", newline="").write(s)
