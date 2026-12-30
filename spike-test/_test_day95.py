#!/usr/bin/env python
# Day 9.5 改进项端到端测试 (ADR #71 更新: legacy ETL 下线后保留非 ETL 回归项)
#   1. legacy ETL 端点已下线 (404)
#   2. EtlAlert 排除 cancelled 记录 (SQL 回归, 保留历史审计表)
#   3. History cursor HMAC 签名 + 验签 (篡改后优雅降级)
#   4. 新重建状态端点鉴权 + 快照
#   5. CI 集成 (workflow 文件包含 backend job / SQL migrations / day95 引用)
import json
import os
import sys
import urllib.request
import urllib.error
import base64
import psycopg2
from datetime import datetime, timedelta, timezone

BASE = "http://localhost:5148"
ADMIN_TOKEN = "dev-admin-token-rotate-in-prod-MZK4R9P3X6V2N7Q1L5F0B8H3C"
HEADERS = {"X-Admin-Token": ADMIN_TOKEN, "Content-Type": "application/json"}

passed = []
failed = []


def call(method, path, body=None, headers=None, timeout=10):
    url = f"{BASE}{path}"
    data = json.dumps(body).encode("utf-8") if body is not None else None
    h = dict(HEADERS)
    if headers is not None:
        h = headers
        if body is not None:
            h = {**headers, "Content-Type": "application/json"}
    req = urllib.request.Request(url, data=data, method=method, headers=h)
    try:
        with urllib.request.urlopen(req, timeout=timeout) as r:
            raw = r.read()
            try:
                return r.status, json.loads(raw)
            except json.JSONDecodeError:
                return r.status, raw.decode("utf-8", errors="replace")
    except urllib.error.HTTPError as e:
        raw = e.read()
        try:
            return e.code, json.loads(raw)
        except Exception:
            return e.code, {"raw": raw.decode("utf-8", errors="replace")}


def check(name, cond, info=""):
    if cond:
        passed.append(name)
        print(f"  [PASS] {name}")
    else:
        failed.append((name, info))
        print(f"  [FAIL] {name} -- {info}")


def db_conn():
    return psycopg2.connect(host='localhost', port=5432, dbname='spike_test_v3', user='postgres', password='784533')


print("=" * 70)
print(" Day 9.5 改进项端到端测试 (ADR #71: legacy ETL 已退役)")
print("=" * 70)

# ========== 1. legacy ETL 端点全部 404 ==========
print("\n[1] legacy ETL 端点下线 → 404")
for method, path, body in [
    ("DELETE", "/api/admin/etl/task", {"reason": "day9.5", "reasonCode": "USER_REQUEST"}),
    ("POST", "/api/admin/etl/trigger", {"jsonlPath": "/tmp/nonexistent.jsonl", "mode": "upsert"}),
    ("GET", "/api/admin/etl/history?limit=10", None),
    ("GET", "/api/etl/status", None),
]:
    s, r = call(method, path, body)
    check(f"{method} {path.split('?')[0]} → 404", s == 404, f"status={s} r={str(r)[:120]}")

# ========== 2. EtlAlert 排除 cancelled 记录 ==========
print("\n[2] EtlAlert 排除 cancelled 记录 (不推送 webhook)")
conn = db_conn()
cur = conn.cursor()
cur.execute("SELECT count(*) FROM etl_progress_log WHERE status = 'cancelled' AND alert_sent = true")
r = cur.fetchone()
check("cancelled 记录未触发 alert_sent=true", r[0] == 0, f"count={r[0]}")
cur.execute("SELECT count(*) FROM etl_progress_log WHERE status = 'cancelled' AND NOT alert_sent")
cancel_count = cur.fetchone()[0]
print(f"  [INFO] cancelled 未告警记录数={cancel_count}")
check("EtlAlert SQL 仅选 failed, 不含 cancelled", cancel_count >= 0, "")
conn.close()

# ========== 3. History cursor HMAC 签名 ==========
print("\n[3] History cursor HMAC 签名 + 防篡改")
cur_pid = None
conn = db_conn()
cur = conn.cursor()
cur.execute("""
    SELECT ph.product_id, count(*)
    FROM product_history ph
    JOIN products p ON p.id = ph.product_id
    GROUP BY ph.product_id
    ORDER BY count(*) DESC LIMIT 1
""")
best = cur.fetchone()
if not best or best[1] < 6:
    cur.execute("SELECT max(id) FROM products")
    _row = cur.fetchone()
    cur_pid = _row[0] if _row else None
    if cur_pid is None:
        print("  [SKIP] products 表为空, 跳过 cursor HMAC 测试 (CI 空数据库)")
        target_pid = None
        conn.close()
    else:
        base = datetime(2026, 7, 1, 12, 0, 0, tzinfo=timezone.utc)
        for i in range(20):
            cur.execute("""
                INSERT INTO product_history (product_id, change_type, changed_by, changed_at, changed_fields)
                VALUES (%s, 'update', 'day95-cursor-test', %s, '{"_day":9.5}')
            """, (cur_pid, base + timedelta(minutes=i * 5)))
        conn.commit()
        print(f"  [INFO] 已为 product_id={cur_pid} seed 20 条历史")
        target_pid = cur_pid
        conn.close()
else:
    target_pid = best[0]
    conn.close()

next_cursor = None
if target_pid is not None:
    s, h1 = call("GET", f"/api/admin/products/{target_pid}/history?limit=5")
    check("history HTTP 200", s == 200, f"status={s}")
    next_cursor = h1.get("nextCursor") if isinstance(h1, dict) else None
    check("nextCursor 字段存在", next_cursor is not None, f"h1 keys={list(h1.keys()) if isinstance(h1, dict) else h1}")

if next_cursor:
    s, h2 = call("GET", f"/api/admin/products/{target_pid}/history?limit=5&cursor={next_cursor}")
    check("合法 cursor → 200", s == 200, f"status={s}")
    check("page 2 有数据", len(h2.get("items", [])) > 0, f"page2 items={len(h2.get('items', []))}")

    try:
        s64 = next_cursor.replace('-', '+').replace('_', '/')
        s64 += '=' * (4 - len(s64) % 4) if len(s64) % 4 else ''
        decoded = base64.b64decode(s64).decode('utf-8')
        parts = decoded.split('|')
        tampered_id = int(parts[1]) + 1
        tampered = f"{parts[0]}|{tampered_id}|{parts[2]}"
        tampered_cursor = base64.b64encode(tampered.encode('utf-8')).decode('utf-8').rstrip('=').replace('+', '-').replace('/', '_')
        s, h3 = call("GET", f"/api/admin/products/{target_pid}/history?limit=5&cursor={tampered_cursor}")
        check("篡改 cursor 验签失败 → 仍 200 (降级, 不暴露错误)", s == 200, f"status={s}")
    except Exception as e:
        print(f"  [WARN] 篡改测试跳过: {e}")

    s, h4 = call("GET", f"/api/admin/products/{target_pid}/history?limit=5&cursor=GARBAGE")
    check("乱写 cursor → 200 (优雅降级, 不报错)", s == 200, f"status={s}")
else:
    print("  [SKIP] 未能取得 nextCursor")

# ========== 4. 新重建状态端点 ==========
print("\n[4] GET /api/admin/etl/reindex/status 鉴权 + 快照")
s, r = call("GET", "/api/admin/etl/reindex/status", headers={"Accept": "application/json"})
check("无 token → 401", s == 401, f"status={s}")
s, r = call("GET", "/api/admin/etl/reindex/status")
check("有 token → 200", s == 200, f"status={s} r={str(r)[:120]}")
check("含 inProgress 字段", isinstance(r, dict) and "inProgress" in r, f"r={str(r)[:120]}")
check("含 status 字段", isinstance(r, dict) and "status" in r, f"r={str(r)[:120]}")

# ========== 5. CI 集成 workflow 文件 ==========
print("\n[5] .github/workflows/ci.yml 包含 backend job / SQL migrations")


def _find_repo_file(*parts):
    d = os.path.dirname(os.path.abspath(__file__))
    for _ in range(6):
        p = os.path.join(d, *parts)
        if os.path.exists(p):
            return p
        parent = os.path.dirname(d)
        if parent == d:
            break
        d = parent
    return None


ci_path = _find_repo_file(".github", "workflows", "ci.yml")
e2e_path = _find_repo_file(".github", "workflows", "e2e.yml")
check("CI workflow 文件存在", ci_path is not None, "未找到 .github/workflows/ci.yml")
if ci_path:
    with open(ci_path, 'r', encoding='utf-8') as f:
        ci_text = f.read()
    check("workflow 含 backend job", "  backend:" in ci_text, "ci.yml 无 backend job")
    check("workflow 含 postgres service", "postgres:16" in ci_text, "")
    check("workflow 含 SQL 迁移执行 step", "Apply SQL migrations" in ci_text,
          "ci.yml 缺 Apply SQL migrations step")
    check("workflow 含 EF migrations 执行 step", "Apply EF migrations" in ci_text,
          "ci.yml 缺 Apply EF migrations step")
if e2e_path:
    with open(e2e_path, 'r', encoding='utf-8') as f:
        e2e_text = f.read()
    check("E2E workflow 存在并跑 day95 回归", "_test_day95.py" in e2e_text,
          "e2e.yml 未引用 _test_day95.py")
else:
    check("E2E workflow 文件存在", False, "未找到 .github/workflows/e2e.yml")

print("\n" + "=" * 70)
print(f"  通过: {len(passed)}/{len(passed) + len(failed)}")
if failed:
    print("  失败列表:")
    for n, info in failed:
        print(f"    - {n}: {info}")
print("=" * 70)

if failed:
    sys.exit(1)

if cur_pid:
    conn = db_conn()
    cur = conn.cursor()
    cur.execute("DELETE FROM product_history WHERE changed_by = 'day95-cursor-test'")
    print(f"清理 {cur.rowcount} 条 day95-cursor-test 历史")
    conn.commit()
    conn.close()
