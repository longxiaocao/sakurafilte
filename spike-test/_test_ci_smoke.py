"""CI smoke test — 跨平台 (无 Windows 路径/无 psycopg2/无数据文件依赖)

WHY: _test_improvements.py 含 d:\\ 硬编码路径 + 依赖 cleaned/*.jsonl (gitignored),
  在 Linux CI runner 上必失败. 本测试只验证 API 可达性 + auth + Swagger 完整性.

ADR #71: legacy JSONL ETL 已正式退役，本 smoke 同步改为:
  1. 旧 /api/etl/status 无路由 → 404 (AdminPaths 已移除 /api/etl)
  2. 新 GET /api/admin/etl/reindex/status 无 token → 401；有 token → 200 + 状态快照字段
  3. /swagger/v1/swagger.json → 200 + 含 components.schemas
  4. /api/public/search 无参 → 400
  5. /api/public/search 有参 (空 DB 也允许) → 200
  6. 旧 /api/etl/import-xrefs → 404 (已下线)
  7. 旧 /api/etl/import → 404 (已下线)
  8. 旧 /api/admin/etl/trigger (带 token) → 404 (已下线)
  9. Swagger 关键 DTO: 含 SearchRequest/ProductFormDto, 不含 EtlTriggerRequest/ImportRequest
"""
import json
import sys
import urllib.request
import urllib.error

BASE = "http://localhost:5148"
TOKEN = "dev-admin-token-rotate-in-prod-MZK4R9P3X6V2N7Q1L5F0B8H3C"


def req(path, headers=None, method="GET", data=None, timeout=15):
    h = {"Accept": "application/json"}
    if headers:
        h.update(headers)
    # WHY: POST/PUT body 必须显式 Content-Type, 否则 minimal API 端点报 415
    if data is not None:
        h["Content-Type"] = "application/json"
    body = json.dumps(data).encode() if data else None
    r = urllib.request.Request(f"{BASE}{path}", data=body, headers=h, method=method)
    try:
        with urllib.request.urlopen(r, timeout=timeout) as resp:
            return resp.status, json.loads(resp.read() or b"{}")
    except urllib.error.HTTPError as e:
        try:
            payload = json.loads(e.read() or b"{}")
        except Exception:
            payload = {}
        return e.code, payload


PASS = 0
FAIL = 0
ERRORS = []


def check(name, ok, detail=""):
    global PASS, FAIL
    if ok:
        PASS += 1
        print(f"  [PASS] {name}")
    else:
        FAIL += 1
        ERRORS.append(f"{name}: {detail}")
        print(f"  [FAIL] {name} — {detail}")


print("===== CI Smoke Test =====")

# 1. /api/etl/status 已下线 → 404 (既不是 401 也不是 200)
print("\n--- 1. 旧 /api/etl/status 已下线 404 ---")
code, body = req("/api/etl/status")
check("404 for retired /api/etl/status", code == 404, f"got {code}: {body}")

# 2. 新重建状态端点: 无 token 401 / 有 token 200
print("\n--- 2. GET /api/admin/etl/reindex/status 鉴权 + 状态快照 ---")
code, body = req("/api/admin/etl/reindex/status")
check("401 without token", code == 401, f"got {code}")
code, body = req("/api/admin/etl/reindex/status", {"X-Admin-Token": TOKEN})
check("200 with token", code == 200, f"got {code}: {body}")
check("has inProgress field", "inProgress" in body and isinstance(body.get("inProgress"), bool),
      f"body={body}")
check("has status field", "status" in body, f"body={body}")
check("status is idle", body.get("status") == "idle", f"got {body.get('status')}")

# 3. /swagger/v1/swagger.json
print("\n--- 3. /swagger/v1/swagger.json ---")
code, body = req("/swagger/v1/swagger.json")
check("200", code == 200, f"got {code}")
# 兼容两种结构: 顶层 components.schemas 或 OpenAPI v3 写法
schemas = body.get("components", {}).get("schemas", {}) or {}
check("has schemas", len(schemas) > 0, f"got {len(schemas)} schemas")

# 4. /api/public/search 无参 → 400
print("\n--- 4. /api/public/search 无参 ---")
code, body = req("/api/public/search")
check("400 without params", code == 400, f"got {code}")

# 5. /api/public/search 有参 (空 DB 也允许 200 + items=[])
print("\n--- 5. /api/public/search?oemNo3=test ---")
code, body = req("/api/public/search?oemNo3=test")
check("200 with params", code == 200, f"got {code}")
check("has items array", "items" in body and isinstance(body["items"], list),
      f"body keys={list(body.keys())}")

# 6. 旧端点 /api/etl/import-xrefs 已下线
print("\n--- 6. 旧 /api/etl/import-xrefs 已下线 404 ---")
code, body = req("/api/etl/import-xrefs", {"X-Admin-Token": TOKEN}, method="POST",
                 data={"jsonlPath": "/tmp/nonexistent.jsonl", "mode": "insert-only"})
check("404 (retired)", code == 404, f"got {code}: {body}")

# 7. 旧 /api/etl/import 已下线
print("\n--- 7. 旧 /api/etl/import 已下线 404 ---")
code, body = req("/api/etl/import", {"X-Admin-Token": TOKEN}, method="POST",
                 data={"jsonlPath": "/tmp/nonexistent.jsonl", "mode": "upsert", "entityType": "invalid"})
check("404 (retired)", code == 404, f"got {code}: {body}")

# 8. 旧 /api/admin/etl/trigger 已下线 (带 token 也是 404, 不是 401/200)
print("\n--- 8. 旧 /api/admin/etl/trigger 已下线 404 ---")
code, body = req("/api/admin/etl/trigger", {"X-Admin-Token": TOKEN}, method="POST",
                 data={"jsonlPath": "/tmp/nonexistent.jsonl", "mode": "upsert"})
check("404 with token (retired)", code == 404, f"got {code}: {body}")

# 9. Swagger 关键 DTO 校验
# WHY: legacy ETL DTO (EtlTriggerRequest/ImportRequest) 已随端点退役移除;
#   仅校验仍在用的命名 schema (SearchRequest/ProductFormDto + Meili 重建状态)
print("\n--- 9. Swagger 关键 DTO 校验 ---")
schemas = req("/swagger/v1/swagger.json")[1].get("components", {}).get("schemas", {})
check("has SearchRequest", "SearchRequest" in schemas, "missing")
check("has ProductFormDto", "ProductFormDto" in schemas, "missing")
check("no EtlTriggerRequest", "EtlTriggerRequest" not in schemas, "legacy DTO 仍存在")
check("no ImportRequest", "ImportRequest" not in schemas, "legacy DTO 仍存在")
check("has ReindexStatusSnapshot schema",
      "ReindexStatusSnapshot" in schemas,
      f"schemas sample: {sorted(k for k in schemas if 'Reindex' in k)}")

print(f"\n===== Result: {PASS} pass, {FAIL} fail =====")
if FAIL > 0:
    print("Failures:")
    for e in ERRORS:
        print(f"  - {e}")
    sys.exit(1)
sys.exit(0)
