# -*- coding: utf-8 -*-
"""扫描 .vue 中真正会被渲染的中文（需 i18n 化的硬编码）

口径（严格, 排除噪音）:
  1. 只看 <template> ... </template> 段（script/style 里的中文是注释或 console 日志, 不影响 UI）
  2. 排除 HTML 注释 <!-- ... -->（含多行）
  3. 只取两类会被渲染的中文:
     a) 文本节点: >中文< 之间
     b) 属性值: label / placeholder / title / content / header / description /
                confirm-button-text / cancel-button-text / empty-text / tip
  4. 排除纯符号/数字组合

用法:
  python _scan_i18n_zh.py            # 全量汇总
  python _scan_i18n_zh.py --detail views/admin/AdminUsersView.vue
"""
import io
import os
import re
import sys
import glob

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.dirname(SCRIPT_DIR)
SRC = os.path.join(PROJECT_ROOT, "frontend", "src")

ZH = re.compile(r"[\u4e00-\u9fa5]")
# 注意: 不能用 <template>(.*?)</template> —— 组件内的 <template #default> 插槽
# 会让非贪婪匹配提前截断, 漏掉后面大段模板。改为剔除 script/style 后整体扫描。
SCRIPT_STYLE_RE = re.compile(r"<(script|style)[^>]*>.*?</\1>", re.S)
COMMENT_RE = re.compile(r"<!--.*?-->", re.S)

# 文本节点: >xxx<  (允许含 {{ }} 插值, 后续单独剔除)
TEXT_NODE_RE = re.compile(r">([^<>]*[\u4e00-\u9fa5][^<>]*)<")
MUSTACHE_STRIP_RE = re.compile(r"\{\{.*?\}\}", re.S)
# 属性值: label="xxx" / :label="'xxx'"
ATTR_RE = re.compile(
    r'(?::)?\b(label|placeholder|title|content|header|description|'
    r'confirm-button-text|cancel-button-text|empty-text|tip|'
    r'active-text|inactive-text|alt|summary|sub-title)\s*=\s*'
    r'"([^"]*)"',
)
# {{ }} 插值里的中文（通常是 JS 三元里的兜底文案）
MUSTACHE_RE = re.compile(r"\{\{([^}]*[\u4e00-\u9fa5][^}]*)\}\}")


def scan_file(path):
    """返回 [(lineno, kind, snippet)]"""
    raw = io.open(path, encoding="utf-8", errors="ignore").read()
    # 剔除 <script>/<style> 段 (用等长空白替换, 保持行号不变)
    body = SCRIPT_STYLE_RE.sub(lambda mm: re.sub(r"[^\n]", " ", mm.group(0)), raw)
    if "<template" not in body:
        return []
    # 剔除 HTML 注释
    body = COMMENT_RE.sub(lambda mm: re.sub(r"[^\n]", " ", mm.group(0)), body)
    offset = 0

    out = []
    for mm in TEXT_NODE_RE.finditer(body):
        s = mm.group(1).strip()
        if not ZH.search(s):
            continue
        # 剔除 {{ ... }} 插值后再判断: 只剩插值的不算硬编码
        rest = MUSTACHE_STRIP_RE.sub("", s).strip()
        if not ZH.search(rest):
            continue
        if rest.startswith("{{"):
            continue
        ln = offset + body[: mm.start()].count("\n") + 1
        out.append((ln, "text", s))
    for mm in ATTR_RE.finditer(body):
        attr, val = mm.group(1), mm.group(2)
        # 已 i18n 化: label="t('key', '中文兜底')" 的兜底文案不算硬编码
        if "t(" in val:
            continue
        if ZH.search(val):
            ln = offset + body[: mm.start()].count("\n") + 1
            out.append((ln, f"attr:{attr}", val.strip()))
    for mm in MUSTACHE_RE.finditer(body):
        s = mm.group(1).strip()
        # 跳过已 i18n 化 / 纯变量
        if ZH.search(s) and "t(" not in s:
            ln = offset + body[: mm.start()].count("\n") + 1
            out.append((ln, "mustache", s))
    return out


SCRIPT_TAG_RE = re.compile(r"<script[^>]*>(.*?)</script>", re.S)
# 中文字符串字面量 (单/双/反引号)
STR_LIT_RE = re.compile(r"(['\"`])((?:[^'\"`\\\n]|\\.)*?[\u4e00-\u9fa5](?:[^'\"`\\\n]|\\.)*?)\1")
# 注释行
COMMENT_LINE_RE = re.compile(r"^\s*(//|/\*|\*)")


def scan_script(path):
    """扫 <script> 里会被弹给用户看的中文 (ElMessage / ElMessageBox / 文案常量)

    只取字符串字面量, 且排除注释行 —— 注释里的中文不需要 i18n。
    """
    raw = io.open(path, encoding="utf-8", errors="ignore").read()
    out = []
    for m in SCRIPT_TAG_RE.finditer(raw):
        offset = raw[: m.start()].count("\n")
        body = m.group(1)
        for ln_i, line in enumerate(body.split("\n")):
            if COMMENT_LINE_RE.match(line):
                continue
            # console.* 是开发日志, 不面向用户, 不计入
            if "console." in line:
                continue
            for mm in STR_LIT_RE.finditer(line):
                out.append((offset + ln_i + 1, "script", mm.group(2).strip()))
    return out


def main():
    detail = None
    if "--detail" in sys.argv:
        detail = sys.argv[sys.argv.index("--detail") + 1]

    files = glob.glob(os.path.join(SRC, "**", "*.vue"), recursive=True)
    rows = []
    for p in files:
        rel = os.path.relpath(p, SRC).replace("\\", "/")
        hits = scan_file(p) + scan_script(p)
        if hits:
            rows.append((len(hits), rel, hits))
    rows.sort(reverse=True)

    if detail:
        target = detail.replace("\\", "/").lstrip("./")
        for n, rel, hits in rows:
            if rel == target:
                print(f"{rel}: {n} 处待 i18n")
                for ln, kind, s in sorted(hits):
                    print(f"  {ln:5d}  [{kind}]  {s[:90]}")
                return
        print(f"未命中或已干净: {detail}")
        return

    total = sum(r[0] for r in rows)
    print(f"待 i18n 硬编码中文总计: {total} 处, {len(rows)} 个文件")
    print("-" * 74)
    for n, rel, _ in rows:
        print(f"{n:5d}  {rel}")


if __name__ == "__main__":
    main()
