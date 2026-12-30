# -*- coding: utf-8 -*-
"""Day 9.6 E2E 集成测试 (ADR #71 更新)
覆盖:
  1) CI E2E_REQUIRED 逻辑 (验证 workflow 文件存在 + 关键串)
  2) Cursor HMAC baseline (admin 产品搜索 cursor 翻页)
  3) 新重建状态端点 + legacy ETL 下线 (404)
  4) etl_progress_log.reason_code 列保留 (历史审计数据兼容)

依赖: 后端跑在 http://localhost:5148, X-Admin-Token 匹配
"""
import json
import os
import urllib.request
import urllib.error
import sys

BASE = "http://localhost:5148"
TOKEN = os.environ.get("ADMIN_TOKEN", "dev-admin-token-rotate-in-prod-MZK4R9P3X6V2N7Q1L5F0B8H3C")
H_ADMIN = {"X-Admin-Token": TOKEN, "Content-Type": "application/json"}

PASS = 0
FAIL = 0
RESULTS = []


def http(method, path, body=None, headers=None, timeout=5):
    url = BASE + path
    h = {"Content-Type": "application/json"}
    if headers:
        h.update(headers)
    data = json.dumps(body).encode("utf-8") if body is not None else None
    req = urllib.request.Request(url, data=data, headers=h, method=method)
    try:
        r = urllib.request.urlopen(req, timeout=timeout)
        return r.status, r.read().decode("utf-8")
    except urllib.error.HTTPError as e:
        return e.code, e.read().decode("utf-8")


def case(name, fn):
    global PASS, FAIL
    print(f"\n--- {name} ---")
    try:
        fn()
        PASS += 1
        RESULTS.append((name, "PASS", None))
        print(f"[PASS] {name}")
    except AssertionError as e:
        FAIL += 1
        RESULTS.append((name, "FAIL", str(e)))
        print(f"[FAIL] {name}: {e}")
        print(f"::error::Day 9.6 FAIL [{name}]: {e}")
    except Exception as e:
        FAIL += 1
        RESULTS.append((name, "ERROR", str(e)))
        print(f"[ERROR] {name}: {e}")


# ========== Case 1: etl_progress_log.reason_code 列保留 ==========
def test_etl_alert_reason_code_in_db():
    """历史审计表 etl_progress_log 保留, reason_code 列仍存在 (migration 017 已应用)"""
    import psycopg2
    conn = psycopg2.connect(host="localhost", port=5432, dbname="spike_test_v3", user="postgres", password="784533")
    cur = conn.cursor()
    cur.execute("""
        SELECT column_name FROM information_schema.columns
        WHERE table_name='etl_progress_log' AND column_name='reason_code'
    """)
    cols = [r[0] for r in cur.fetchall()]
    conn.close()
    assert "reason_code" in cols, f"reason_code 列不存在, 当前列: {cols}"
    print("  ✓ etl_progress_log.reason_code 列存在")


# ========== Case 2: legacy ETL 下线 + 新重建状态端点 ==========
def test_legacy_etl_retired_and_reindex_status():
    for method, path, body in [
        ("DELETE", "/api/admin/etl/task", {"reason": "day96", "reasonCode": "USER_REQUEST"}),
        ("POST", "/api/admin/etl/pause", None),
        ("POST", "/api/admin/etl/resume", None),
        ("GET", "/api/admin/etl/progress/stream", None),
        ("GET", "/api/etl/status", None),
    ]:
        code, resp = http(method, path, body=body, headers=H_ADMIN, timeout=3)
        assert code == 404, f"{method} {path} 期望 404 (已下线), 实际 {code}, body={resp[:200]}"
    code, body = http("GET", "/api/admin/etl/reindex/status", headers=H_ADMIN)
    assert code == 200, f"reindex/status 期望 200, 实际 {code}, body={body[:200]}"
    obj = json.loads(body)
    assert isinstance(obj.get("inProgress"), bool), f"缺 inProgress: {obj}"
    assert isinstance(obj.get("status"), str), f"缺 status: {obj}"
    code, _ = http("GET", "/api/admin/etl/reindex/status")
    assert code == 401, f"无 token 期望 401, 实际 {code}"
    print("  ✓ legacy ETL 端点 404, /reindex/status 鉴权与快照正常")


# ========== Case 3: CI 配置文件存在 + 关键串 ==========
def test_ci_config_exists():
    candidates = [
        os.path.join(os.path.dirname(__file__), "..", ".github", "workflows", "e2e.yml"),
        os.path.join(os.path.dirname(__file__), "..", ".github", "workflows", "ci.yml"),
    ]
    found = False
    for path in candidates:
        path = os.path.abspath(path)
        if not os.path.exists(path):
            continue
        with open(path, "r", encoding="utf-8") as f:
            wf = f.read()
        if "E2E gate" in wf or "E2E_REQUIRED" in wf:
            print(f"  ✓ {os.path.basename(path)} 含 E2E gate 设计")
            assert "workflow_dispatch" in wf, f"{path} 缺 workflow_dispatch 触发"
            assert "refs/heads/master" in wf, f"{path} 缺 master 分支 gate"
            found = True
            break
    assert found, "E2E gate 设计在 e2e.yml/ci.yml 都缺失"


# ========== Case 4: Cursor HMAC baseline ==========
def test_cursor_hmac_dual_key():
    code, body = http("GET", "/api/admin/products/search?limit=5", headers=H_ADMIN)
    if code != 200:
        print(f"  [DEBUG] /api/admin/products/search 返回 {code}")
        print(f"  [DEBUG] body (前 500 字符): {body[:500]}")
    assert code == 200, f"期望 200, 实际 {code}, body={body[:300]}"
    obj = json.loads(body)
    cursor = obj.get("cursor") or obj.get("nextCursor")
    if not cursor:
        print("  (数据集太短无 cursor, 跳过正向验签; 双 key 轮转需重启服务, 离线场景不测)")
        return
    import urllib.parse
    code2, body2 = http("GET", f"/api/admin/products/search?limit=5&cursor={urllib.parse.quote(cursor)}",
                        headers=H_ADMIN)
    if code2 != 200:
        print(f"  [DEBUG] cursor 翻页返回 {code2}")
        print(f"  [DEBUG] body2 (前 500 字符): {body2[:500]}")
    assert code2 == 200, f"cursor 翻页失败: code={code2} body={body2[:300]}"
    print("  ✓ cursor 编码/验签 baseline 正常 (双 key 轮转需重启, 离线跳过)")


# ========== 主流程 ==========
if __name__ == "__main__":
    print("=== Day 9.6 集成测试 (ADR #71) ===")
    print(f"BASE={BASE} TOKEN={TOKEN[:20]}...")
    case("1. etl_progress_log.reason_code 列保留", test_etl_alert_reason_code_in_db)
    case("2. legacy ETL 下线 + 新重建状态端点", test_legacy_etl_retired_and_reindex_status)
    case("3. CI 配置 E2E_REQUIRED gate", test_ci_config_exists)
    case("4. Cursor HMAC baseline", test_cursor_hmac_dual_key)

    print(f"\n=== 总结: {PASS} PASS, {FAIL} FAIL ===")
    for n, s, e in RESULTS:
        marker = "✓" if s == "PASS" else "✗"
        print(f"  {marker} [{s}] {n}" + (f"  ({e})" if e else ""))
    sys.exit(0 if FAIL == 0 else 1)
