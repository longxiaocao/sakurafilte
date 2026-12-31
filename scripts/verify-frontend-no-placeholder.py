#!/usr/bin/env python3
"""Guard against dead placeholder buttons and stale "feature not yet open" copy.

WHY (ADR #86): ADR #69 retired the legacy product write endpoints, but
`AdminProductsView.vue::newProduct()` was left as a pure `ElMessage.info(...)`
toast saying "new-product flow opens once OEM NO 1 anchoring is integrated" —
even though that flow had long been live via the quick-add dialog. Unit guards
at the time checked endpoint retirement and route redirects, not whether a
button actually performs an action. This script closes that class of gap:

  1. Dead click handlers: `@click` handlers (inline or named functions) whose
     entire body is only `ElMessage.info/warning` (+ `return` / `console.*`).
  2. Stale placeholder wording in zh-CN / en-US locale string literals
     ("接入后开放", "待接入", "coming soon", "pending integration", ...).
  3. Self-test (`--self-test`, always run before scanning): proves the detector
     still catches both violation classes, so a broken regex cannot silently
     turn the gate into a no-op (lesson from ADR #84).

Read-only: prints findings and exits 1 on any violation.
"""

from __future__ import annotations

import glob
import os
import re
import sys
from typing import Iterable

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC_ROOT = os.path.join(REPO_ROOT, "frontend", "src")
LOCALES = [
    os.path.join(SRC_ROOT, "i18n", "locales", "zh-CN.ts"),
    os.path.join(SRC_ROOT, "i18n", "locales", "en-US.ts"),
]

# Placeholder phrases describing a *future* or *unimplemented* capability.
# Deliberately does NOT match legitimate current-state messages such as
# "暂不支持在此编辑" (legacy read-only row) or "OEM 目录暂不可用" (service degraded).
PLACEHOLDER_RE = re.compile(
    r"接入后开放|待接入|尚未开放|暂未开放|即将开放|敬请期待|后续开放|"
    r"开发中|未上线|功能未实现|"
    r"coming\s+soon|not\s+yet\s+(?:open|available|implemented)|"
    r"pending\s+integration|will\s+be\s+available|to\s+be\s+implemented|"
    r"once\s+.{0,60}\bintegrated\b",
    re.IGNORECASE,
)

CLICK_RE = re.compile(r"@click(?:\.[a-zA-Z0-9_-]+)*\s*=\s*\"([^\"]*)\"")
FUNC_NAME_RE = re.compile(r"^([A-Za-z_$][\w$]*)\s*(?:\([^)]*\))?\s*$")
FUNC_DECL_RE_CACHE: dict[str, re.Pattern[str]] = {}

PLACEHOLDER_MESSAGE_RE = re.compile(r"\bElMessage\.(?:info|warning)\s*\(")
NOISE_STMT_RE = re.compile(r"^(?:return\b|console\.[a-zA-Z]+\s*\(|//|/\*|\*|\}\s*;?\s*$)")
STRING_LITERAL_RE = re.compile(r"'(?:[^'\\]|\\.)*'|\"(?:[^\"\\]|\\.)*\"|`(?:[^`\\]|\\.)*`")


def strip_comments_and_strings(code: str) -> str:
    """Blank out comments and string literals while preserving line structure."""
    out = list(code)
    i, n = 0, len(code)
    while i < n:
        ch = code[i]
        if ch in ("'", '"', "`"):
            quote = ch
            j = i + 1
            while j < n:
                if code[j] == "\\":
                    j += 2
                    continue
                if code[j] == quote:
                    j += 1
                    break
                j += 1
            for k in range(i, min(j, n)):
                if out[k] != "\n":
                    out[k] = " "
            i = j
        elif ch == "/" and i + 1 < n and code[i + 1] == "/":
            j = code.find("\n", i)
            if j == -1:
                j = n
            for k in range(i, j):
                out[k] = " "
            i = j
        elif ch == "/" and i + 1 < n and code[i + 1] == "*":
            j = code.find("*/", i + 2)
            j = n if j == -1 else j + 2
            for k in range(i, min(j, n)):
                if out[k] != "\n":
                    out[k] = " "
            i = j
        else:
            i += 1
    return "".join(out)


def extract_function_body(script: str, fn: str) -> str | None:
    """Extract the body of a top-level `function fn` / `const fn = (...) =>`."""
    pattern = FUNC_DECL_RE_CACHE.get(fn)
    if pattern is None:
        pattern = re.compile(
            r"(?:async\s+)?function\s+"
            + re.escape(fn)
            + r"\s*\([^)]*\)\s*\{"
            + r"|(?:const|let|var)\s+"
            + re.escape(fn)
            + r"\s*=\s*(?:async\s*)?(?:\([^)]*\)|[A-Za-z_$][\w$]*)\s*=>\s*\{"
            + r"|(?:const|let|var)\s+"
            + re.escape(fn)
            + r"\s*=\s*(?:async\s*)?function\s*(?:[A-Za-z_$][\w$]*)?\s*\([^)]*\)\s*\{"
        )
        FUNC_DECL_RE_CACHE[fn] = pattern
    m = pattern.search(script)
    if not m:
        return None
    start = m.end()
    depth = 1
    i = start
    clean = strip_comments_and_strings(script)
    while i < len(clean) and depth > 0:
        if clean[i] == "{":
            depth += 1
        elif clean[i] == "}":
            depth -= 1
        i += 1
    return clean[start : i - 1] if depth == 0 else None


def is_dead_handler(body: str) -> bool:
    """True if a handler body contains nothing but placeholder toast / noise."""
    statements = [ln.strip() for ln in body.splitlines() if ln.strip()]
    if not statements:
        return False  # empty handler is a separate concern, not stale placeholder copy
    saw_message = False
    for stmt in statements:
        if PLACEHOLDER_MESSAGE_RE.search(stmt):
            saw_message = True
            continue
        if NOISE_STMT_RE.match(stmt):
            continue
        return False
    return saw_message


def scan_vue_file(path: str, rel_root: str = REPO_ROOT) -> list[str]:
    findings: list[str] = []
    text = open(path, encoding="utf-8").read()
    rel = os.path.relpath(path, rel_root).replace("\\", "/")
    script_match = re.search(r"<script[^>]*>([\s\S]*?)</script>", text)
    script = script_match.group(1) if script_match else ""
    # Only inspect template region for @click bindings (avoid comment Examples).
    tpl_match = re.search(r"<template[^>]*>([\s\S]*?)</template>", text)
    template = tpl_match.group(1) if tpl_match else text

    for m in CLICK_RE.finditer(template):
        expr = m.group(1).strip()
        line = text[: m.start()].count("\n") + 1
        fn_m = FUNC_NAME_RE.match(expr)
        if fn_m:
            fn = fn_m.group(1)
            body = extract_function_body(script, fn)
            if body is not None and is_dead_handler(body):
                findings.append(
                    f"{rel}:{line} dead @click handler `{fn}()` only shows "
                    "ElMessage.info/warning (no business action)"
                )
        else:
            # Inline expression: flag if it is purely a placeholder toast.
            clean_expr = strip_comments_and_strings(expr)
            if PLACEHOLDER_MESSAGE_RE.search(clean_expr) and not re.search(
                r"\b(?:await|router|api|fetch|emit|store|dialog|visible|open|"
                r"close|push|save|submit|load|delete|update|create)\w*\b",
                clean_expr,
                re.IGNORECASE,
            ):
                findings.append(
                    f"{rel}:{line} dead inline @click only shows "
                    "ElMessage.info/warning (no business action)"
                )
    return findings


def scan_locale_file(path: str, rel_root: str = REPO_ROOT) -> list[str]:
    findings: list[str] = []
    text = open(path, encoding="utf-8").read()
    rel = os.path.relpath(path, rel_root).replace("\\", "/")
    for m in STRING_LITERAL_RE.finditer(text):
        literal = m.group(0)[1:-1]
        hit = PLACEHOLDER_RE.search(literal)
        if hit:
            line = text[: m.start()].count("\n") + 1
            findings.append(
                f"{rel}:{line} stale placeholder wording '{hit.group(0)}' in: {literal[:100]}"
            )
    return findings


def run_scan(
    src_root: str = SRC_ROOT,
    locales: Iterable[str] | None = None,
    rel_root: str | None = None,
) -> list[str]:
    root = rel_root if rel_root is not None else REPO_ROOT
    vue_files = sorted(glob.glob(os.path.join(src_root, "**", "*.vue"), recursive=True))
    findings: list[str] = []
    for f in vue_files:
        findings.extend(scan_vue_file(f, root))
    for f in (locales if locales is not None else LOCALES):
        if os.path.exists(f):
            findings.extend(scan_locale_file(f, root))
    return findings


def self_test() -> None:
    """Prove the detector catches both violation classes before scanning."""
    dead_vue = (
        "<template><el-button @click=\"newProduct\">Add</el-button></template>\n"
        "<script setup>\n"
        "function newProduct() {\n"
        "  ElMessage.info(t('admin.productsview.string.oem_dir_notice'))\n"
        "}\n"
        "</script>\n"
    )
    ok_vue = (
        "<template><el-button @click=\"newProduct\">Add</el-button></template>\n"
        "<script setup>\n"
        "function newProduct() {\n"
        "  quickAddSourceOem.value = ''\n"
        "  quickAddVisible.value = true\n"
        "}\n"
        "</script>\n"
    )
    import tempfile

    with tempfile.TemporaryDirectory() as td:
        bad_dir = os.path.join(td, "bad")
        good_dir = os.path.join(td, "good")
        os.makedirs(bad_dir)
        os.makedirs(good_dir)
        open(os.path.join(bad_dir, "Bad.vue"), "w", encoding="utf-8").write(dead_vue)
        open(os.path.join(good_dir, "Good.vue"), "w", encoding="utf-8").write(ok_vue)
        bad_locale = os.path.join(td, "zh-CN.ts")
        good_locale = os.path.join(td, "en-US.ts")
        open(bad_locale, "w", encoding="utf-8").write("notice: '接入后开放',\n")
        open(good_locale, "w", encoding="utf-8").write("readonly: '暂不支持在此编辑',\n")
        bad_hits = run_scan(bad_dir, [bad_locale], rel_root=td) + run_scan(
            good_dir, [good_locale], rel_root=td
        )
        good_hits = run_scan(good_dir, [good_locale], rel_root=td)
        if not any("dead @click handler" in h for h in bad_hits):
            raise RuntimeError("self-test FAILED: dead handler detector did not fire")
        if not any("stale placeholder wording" in h for h in bad_hits):
            raise RuntimeError("self-test FAILED: placeholder wording detector did not fire")
        if good_hits:
            raise RuntimeError(f"self-test FAILED: false positives on valid code: {good_hits}")
    print("Self-test OK: dead handler & placeholder wording detectors both active")


def main() -> int:
    try:
        self_test()
    except Exception as exc:  # fail-closed: never let a broken guard pass silently
        print(f"GUARD SELF-TEST ERROR: {exc}", file=sys.stderr)
        return 2
    findings = run_scan()
    print(f"Frontend placeholder guard: {len(findings)} violation(s)")
    for f in findings:
        print(f"  ERROR: {f}")
    return 1 if findings else 0


if __name__ == "__main__":
    sys.exit(main())
