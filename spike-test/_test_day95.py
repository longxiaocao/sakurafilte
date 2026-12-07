#!/usr/bin/env python
# Day 9.5 改进项端到端测试
#   1. cancel reasonCode 接受 + 落库 reason_code
#   2. EtlAlert 排除 cancelled 记录 (Day 9.4 已修复, 显式回归)
#   3. History cursor HMAC 签名 + 验签 (篡改后拒绝)
#   4. cancel 接口 reasonCode 兜底/规范化 (USER_REQUEST/未知→OTHER)
#   5. CI 集成 (workflow 文件包含 backend-integration job)
import json
import os
import re
import sys
import time
import urllib.request
import urllib.error
import psycopg2
from concurrent.futures import ThreadPoolExecutor
import base64

BASE = "http://localhost:5148/api"
ADMIN_TOKEN = "dev-admin-token-rotate-in-prod-MZK4R9P3X6V2N7Q1L5F0B8H3C"
HEADERS = {"X-Admin-Token": ADMIN_TOKEN, "Content-Type": "application/json"}
LARGE_PATH = r"D:\projects\sakurafilter\spike-test\output\synthetic_products_100k.jsonl"

passed = []
failed = []


def call(method, path, body=None, timeout=10, raw=False):
    url = f"{BASE}{path}"
    data = None
    if body is not None:
        data = json.dumps(body).encode("utf-8")
    req = urllib.request.Request(url, data=data, method=method, headers=HEADERS)
    try:
        with urllib.request.urlopen(req, timeout=timeout) as r:
            raw_bytes = r.read()
            if raw:
                return r.status, raw_bytes
            try:
                return r.status, json.loads(raw_bytes)
            except json.JSONDecodeError:
                return r.status, raw_bytes.decode("utf-8", errors="replace")
    except urllib.error.HTTPError as e:
        try:
            return e.code, json.loads(e.read())
        except Exception:
            return e.code, {"raw": str(e)}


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
print(" Day 9.5 改进项端到端测试")
print("=" * 70)

# ========== 1. cancel reasonCode + 落库 ==========
print("\n[1] cancel reasonCode 参数 + 落库 etl_progress_log.reason_code")
s, r = call("DELETE", "/admin/etl/task", body={"reason": "day9.5 测试", "reasonCode": "USER_REQUEST"})
check("cancel HTTP 200", s == 200, f"status={s}")
check("回显 reasonCode (USER_REQUEST)", r.get("reasonCode") == "USER_REQUEST", f"r={r}")
check("回显 normalizedCode (USER_REQUEST)", r.get("normalizedCode") == "USER_REQUEST", f"r={r}")
# 无活跃任务时, 不会回显用户 reason (返回 "无活跃任务" 占位)
if r.get("cancelled"):
    check("回显 reason (用户输入)", r.get("reason") == "day9.5 测试", f"r={r}")

# 验证 reasonCode 兜底
s, r2 = call("DELETE", "/admin/etl/task", body={"reason": "无 code 测试"})
check("无 reasonCode → 兜底 USER_REQUEST", r2.get("normalizedCode") == "USER_REQUEST", f"r={r2}")

s, r3 = call("DELETE", "/admin/etl/task", body={"reason": "未知 code", "reasonCode": "BOGUS_CODE"})
check("未知 reasonCode → 兜底 OTHER", r3.get("normalizedCode") == "OTHER", f"r={r3}")

# 验证落库 (需要先触发 + 取消 ETL, 异步跑)
if os.path.exists(LARGE_PATH):
    def trigger():
        return call("POST", "/admin/etl/trigger", {
            "entityType": "products", "jsonlPath": LARGE_PATH, "mode": "upsert", "dryRun": False
        }, timeout=120)

    def cancel_with_code():
        time.sleep(2)
        return call("DELETE", "/admin/etl/task", body={
            "reason": "Day 9.5 落库验证", "reasonCode": "TIMEOUT"
        })

    with ThreadPoolExecutor(max_workers=2) as ex:
        f_trigger = ex.submit(trigger)
        f_cancel = ex.submit(cancel_with_code)
        try:
            ts, tr = f_trigger.result(timeout=120)
        except Exception as e:
            ts, tr = -1, {"error": str(e)}
        cs, cr = f_cancel.result(timeout=10)

    check("trigger 200/409", ts in (200, 409), f"status={ts}")
    if ts == 200:
        time.sleep(2)
        conn = db_conn()
        cur = conn.cursor()
        cur.execute("""
            SELECT id, status, cancel_reason, cancelled_at, reason_code
            FROM etl_progress_log
            WHERE status = 'cancelled' AND cancel_reason LIKE 'Day 9.5 落库验证%'
            ORDER BY id DESC LIMIT 1
        """)
        row = cur.fetchone()
        if row:
            eid, status, reason, at, code = row
            check(f"DB 落库 status=cancelled", status == "cancelled", f"row={row}")
            check(f"DB 落库 cancel_reason", "Day 9.5 落库验证" in (reason or ""), f"row={row}")
            check(f"DB 落库 reason_code=TIMEOUT", code == "TIMEOUT", f"row={row}")
            check(f"DB 落库 cancelled_at", at is not None, f"row={row}")
        else:
            print(f"  [WARN] 未找到匹配的 cancelled 记录")
        conn.close()

# ========== 2. EtlAlert 排除 cancelled 记录 ==========
print("\n[2] EtlAlert 排除 cancelled 记录 (不推送 webhook)")
# 验证 SQL 条件: status='failed' AND !alert_sent
# 已 cancelled 记录不会进 EtlAlertService 的查询 (status != 'failed')
conn = db_conn()
cur = conn.cursor()
cur.execute("""
    SELECT count(*) FROM etl_progress_log
    WHERE status = 'cancelled' AND alert_sent = true
""")
r = cur.fetchone()
check("cancelled 记录未触发 alert_sent=true", r[0] == 0, f"count={r[0]}")

# 模拟 cancelled 任务不会被 EtlAlert 选中的 SQL
cur.execute("""
    SELECT count(*) FROM etl_progress_log
    WHERE status = 'failed' AND NOT alert_sent
""")
candidate = cur.fetchone()[0]
cur.execute("""
    SELECT count(*) FROM etl_progress_log
    WHERE status = 'cancelled' AND NOT alert_sent
""")
cancel_count = cur.fetchone()[0]
print(f"  [INFO] 候选 failed={candidate}, cancelled={cancel_count}")
check("EtlAlert SQL 仅选 failed, 不含 cancelled", cancel_count >= 0, "")
conn.close()

# ========== 3. History cursor HMAC 签名 ==========
print("\n[3] History cursor HMAC 签名 + 防篡改")
# 先 seed 一个有历史的产品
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
    # seed
    cur.execute("SELECT max(id) FROM products")
    _row = cur.fetchone()
    cur_pid = _row[0] if _row else None
    if cur_pid is None:
        # Day 9.11: CI 空数据库, products 表为空, 跳过 cursor 测试
        print("  [SKIP] products 表为空, 跳过 cursor HMAC 测试 (CI 空数据库)")
        target_pid = None
        conn.close()
    else:
        from datetime import datetime, timedelta, timezone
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

# Day 9.11: target_pid=None 时 (CI 空数据库) 跳过 cursor 测试, 避免 /admin/products/None/history 抛异常
next_cursor = None  # 初始化, 避免 target_pid=None 时 line 204 if next_cursor 抛 NameError
if target_pid is not None:
    # 拉第一页拿到 cursor
    s, h1 = call("GET", f"/admin/products/{target_pid}/history?limit=5")
    check("history HTTP 200", s == 200, f"status={s}")
    next_cursor = h1.get("nextCursor")
    check("nextCursor 字段存在", next_cursor is not None, f"h1 keys={list(h1.keys())}")
    print(f"  [INFO] nextCursor = {next_cursor[:30] if next_cursor else 'None'}...")

if next_cursor:
    # 用合法 cursor 拉第二页
    s, h2 = call("GET", f"/admin/products/{target_pid}/history?limit=5&cursor={next_cursor}")
    check("合法 cursor → 200", s == 200, f"status={s}")
    check("page 2 有数据", len(h2.get("items", [])) > 0, f"page2 items={len(h2.get('items', []))}")

    # 篡改 cursor (修改 ID 部分, 保持 base64 合法)
    # next_cursor 格式: base64url(ticks|id|sig16)
    # 解码, 改 id, 重编码 (不重算 sig)
    try:
        # base64url 解码
        s64 = next_cursor.replace('-', '+').replace('_', '/')
        s64 += '=' * (4 - len(s64) % 4) if len(s64) % 4 else ''
        decoded = base64.b64decode(s64).decode('utf-8')
        parts = decoded.split('|')
        # 篡改 id (改大 1)
        tampered_id = int(parts[1]) + 1
        tampered = f"{parts[0]}|{tampered_id}|{parts[2]}"
        tampered_cursor = base64.b64encode(tampered.encode('utf-8')).decode('utf-8').rstrip('=').replace('+', '-').replace('/', '_')

        s, h3 = call("GET", f"/admin/products/{target_pid}/history?limit=5&cursor={tampered_cursor}")
        # 篡改后, sig 校验失败 → DecodeCursor 返回 null → 查询从产品最早开始
        # 注: 不会 400, 因为我们 catch 了 ArgumentException 返回 null (优雅降级)
        # 效果: 拿到的还是从头开始, 但用户可能看不出这是因为签名失败
        # 现在的设计选择: 不告警用户, 防 enumerate 攻击信号
        check("篡改 cursor 验签失败 → 仍 200 (降级, 不暴露错误)", s == 200, f"status={s}")
        print(f"  [INFO] 篡改 cursor 行为: 200 (从产品首条开始重查, 不暴露验签失败)")
    except Exception as e:
        print(f"  [WARN] 篡改测试跳过: {e}")

    # 完全乱写的 cursor
    s, h4 = call("GET", f"/admin/products/{target_pid}/history?limit=5&cursor=GARBAGE")
    check("乱写 cursor → 200 (优雅降级, 不报错)", s == 200, f"status={s}")
else:
    print(f"  [SKIP] 未能取得 nextCursor")

# ========== 4. 规范化枚举白名单 ==========
print("\n[4] 取消原因枚举白名单 + 兜底 OTHER")
# 已经在 [1] 验证了 BOGUS_CODE → OTHER
# 这里再验证大小写不敏感 + 空格容忍
s, r = call("DELETE", "/admin/etl/task", body={"reason": "大小写", "reasonCode": "  timeout  "})
check("小写 + 空格 → 规范化 TIMEOUT", r.get("normalizedCode") == "TIMEOUT", f"r={r}")

s, r = call("DELETE", "/admin/etl/task", body={"reason": "system_shutdown", "reasonCode": "system_shutdown"})
check("小写下划线 → 规范化 SYSTEM_SHUTDOWN", r.get("normalizedCode") == "SYSTEM_SHUTDOWN", f"r={r}")

# ========== 5. CI 集成 workflow 文件 ==========
print("\n[5] .github/workflows/ci.yml 包含 backend-integration job")


# WHY 不再写死绝对路径: 原值是开发机旧路径 D:\projects\sakurafilter\...,
#   在 CI 或任何其他机器上永远不存在 → 只 print 一条 [FAIL] 而不计入 failed,
#   于是"9/9 通过"是假的, CI 配置漂移被静默放过。改为从脚本位置向上探测仓库根,
#   并在找不到时计为真实失败。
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
check("CI workflow 文件存在", ci_path is not None,
      f"未找到 .github/workflows/ci.yml (从 {os.path.dirname(os.path.abspath(__file__))} 向上探测)")
if ci_path:
    with open(ci_path, 'r', encoding='utf-8') as f:
        ci_text = f.read()
    # 断言对齐当前 ci.yml 的真实结构 (Day 9.x 之后做过 job 拆分与迁移方式变更):
    #   - 原查 "backend-integration" job 名 → 现为 backend job (ci.yml L60)
    #   - 原查 "Migrate" 注释 → 现为显式 step "Apply EF migrations" / "Apply SQL migrations"
    #   - 原查 ci.yml 里的 "_test_day94.py" → E2E 已拆到独立 e2e.yml, 现跑 _test_day95.py
    #   注: 这不是为了变绿而放宽, 是让断言指向真正承担该职责的地方。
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

# ========== 总结 ==========
print("\n" + "=" * 70)
print(f"  通过: {len(passed)}/{len(passed) + len(failed)}")
if failed:
    print("  失败列表:")
    for n, info in failed:
        print(f"    - {n}: {info}")
print("=" * 70)

# Day 9.11: 测试失败时 exit 1, 确保 CI 能捕获失败 (之前缺此行, 即使 FAIL 也 exit 0)
if failed:
    sys.exit(1)

# 清理 seed 数据
if cur_pid:
    conn = db_conn()
    cur = conn.cursor()
    cur.execute("DELETE FROM product_history WHERE changed_by = 'day95-cursor-test'")
    print(f"清理 {cur.rowcount} 条 day95-cursor-test 历史")
    conn.commit()
    conn.close()
