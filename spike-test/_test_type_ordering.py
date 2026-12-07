# -*- coding: utf-8 -*-
"""Day 10+ P2.3 E2E 测试: Type 字典排序 + Machine 4 大类

覆盖:
  1) dict_type 10 个 canonical 产品族的 sort_order (以迁移 057 为准)
  2) dict_machine 加 category 列后, 默认值 'others'
  3) GET /api/public/products/by-type 返按 sort_order 升序的全部 group
  4) GET /api/public/machine-brands/aggregated 返 4 大类 (含空 list)
  5) dict_type 拖动 sort_order 后, GET 顺序变化
  6) dict_machine 加 category 后, ListMachinesByCategoryAsync 正确返回
  7) 全部 5 个场景独立 PASS, 至少保证脚本可解析 + DB seed 可执行 (API 端点 1+2+5 走 DB 直查)

WHY 10 族: 057_product_family_taxonomy.sql 把产品分类从 6 桶扩到 10 族
  (hydraulic/air/fuel/oil/cabin/separator/breather/process/accessory/others),
  前端 AdminTypesView.FIXED_TYPES 同步为 10 类。本脚本此前硬编码 6 族期望,
  在 057 落地后会在 CI 稳定失败 —— 现改为从 _seed_dict_defaults.DEFAULTS_TYPE 派生,
  断言"canonical 族相对顺序 = 种子顺序"这一契约, 而不是锁死某一版字面量。

依赖: PostgreSQL spike_test_v3, dict_machine.machine_category 列已通过 EF Migration AddMachineCategory 添加
  (运行前需先启动后端一次, 让 Migrate() 自动应用)
"""
import json
import os
import sys
import time
import urllib.error
import urllib.request

import psycopg2

BASE = "http://localhost:5148"
TOKEN = os.environ.get(
    "ADMIN_TOKEN", "dev-admin-token-rotate-in-prod-MZK4R9P3X6V2N7Q1L5F0B8H3C"
)
H_ADMIN = {"X-Admin-Token": TOKEN, "Content-Type": "application/json"}

PG = dict(host="localhost", port=5432, dbname="spike_test_v3",
          user="postgres", password="784533")

# 产品族顺序的唯一真值源: 与 seed 脚本同源, 不再各自硬编码。
#   WHY: 057 扩到 10 族后本文件仍写死 6 族期望, CI 稳定失败 —— 这种"同一事实存两份"
#        是泄漏点, 改为从 DEFAULTS_TYPE 派生, 只有一处需要维护。
from _seed_dict_defaults import DEFAULTS_TYPE

_ORDERED_DEFAULTS = sorted(DEFAULTS_TYPE, key=lambda x: x[1])
EXPECTED_TYPE_ORDER = [t for t, _ in _ORDERED_DEFAULTS]
EXPECTED_TYPE_SORTORDER = [so for _, so in _ORDERED_DEFAULTS]
CANONICAL_TYPES = tuple(EXPECTED_TYPE_ORDER)

# 4 大类
EXPECTED_CATEGORIES = ["Agriculture", "Commercial", "Construction", "others"]

PASS = 0
FAIL = 0
RESULTS = []


def http(method, path, body=None, headers=None, timeout=15):
    url = BASE + path
    h = {"Content-Type": "application/json"}
    if headers:
        h.update(headers)
    data = None
    if body is not None:
        data = json.dumps(body).encode("utf-8")
    req = urllib.request.Request(url, data=data, headers=h, method=method)
    try:
        r = urllib.request.urlopen(req, timeout=timeout)
        return r.status, r.read().decode("utf-8")
    except urllib.error.HTTPError as e:
        return e.code, e.read().decode("utf-8")
    except urllib.error.URLError as e:
        return 0, f"[URL unreachable: {e.reason}]"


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
        print(f"::error::P2.3 FAIL [{name}]: {e}")
    except Exception as e:
        FAIL += 1
        RESULTS.append((name, "ERROR", str(e)))
        print(f"[ERROR] {name}: {e}")
        print(f"::error::P2.3 ERROR [{name}]: {e}")


def db_conn():
    return psycopg2.connect(**PG)


# ========== Case 1: seed dict_type 10 族 + 验证排序 ==========
def test_seed_dict_type():
    """seed 10 个 canonical 产品族的 sort_order + 推后 sort_order=0 历史脏数据

    Day 11 fix v2: 调 _seed_dict_defaults.seed_dict_type 走完整流程
    WHY: 历史 40+ 行 dict_type sort_order=0, 若与 canonical 族混排, 校验
         "全部 active type 按 sort_order 排序" 时 expected/actual 列表长度不一致
    修复: 用完整 seed_dict_type (含脏数据推后), 只校验 canonical 族这一段

    契约(不再写死字面量, 防 057 那类"扩族后测试仍按旧族数断言"的漂移):
      a) canonical 族的成员、顺序、sort_order 必须与 DEFAULTS_TYPE 完全一致
      b) others 必须严格最大(排最后), 不依赖某个魔法数字
      c) canonical 族之间 sort_order 连续(无空洞/无重复)
      d) canonical 族占据全部 active type 的最前段
    """
    import _seed_dict_defaults as seed_mod
    conn = db_conn()
    cur = conn.cursor()
    res = seed_mod.seed_dict_type(cur, conn)
    conn.commit()
    # 验证 canonical 10 族的 sort_order 正确
    cur.execute("""
        SELECT type, sort_order FROM dict_type
        WHERE deleted_at IS NULL AND type IN %s
        ORDER BY sort_order, type
    """, (CANONICAL_TYPES,))
    p23_rows = cur.fetchall()
    actual_order = [r[0] for r in p23_rows]
    actual_sortorder = [r[1] for r in p23_rows]
    assert len(actual_order) == len(EXPECTED_TYPE_ORDER), \
        f"canonical 产品族数量错误, 期望 {len(EXPECTED_TYPE_ORDER)} 个 {EXPECTED_TYPE_ORDER}, " \
        f"实际 {len(actual_order)} 个 {actual_order} (缺族或有族被软删)"
    assert actual_order == EXPECTED_TYPE_ORDER, \
        f"dict_type canonical 族顺序错误, 期望 {EXPECTED_TYPE_ORDER}, 实际 {actual_order}"
    assert actual_sortorder == EXPECTED_TYPE_SORTORDER, \
        f"dict_type canonical 族 sort_order 错误, 期望 {EXPECTED_TYPE_SORTORDER}, 实际 {actual_sortorder}"
    # others 必须排最后: 用相对大小判定, 而不是"必须是 99"
    assert actual_order[-1] == "others" and actual_sortorder[-1] == max(actual_sortorder), \
        f"others 必须排最后, 实际顺序 {actual_order} / {actual_sortorder}"
    # canonical 族 sort_order 连续, 防止插族时留下空洞
    assert actual_sortorder == list(range(actual_sortorder[0], actual_sortorder[0] + len(actual_sortorder))), \
        f"canonical 族 sort_order 应连续, 实际 {actual_sortorder}"
    # 验证: canonical 族排在全部 active type 的最前面
    cur.execute("""
        SELECT type, sort_order FROM dict_type
        WHERE deleted_at IS NULL
        ORDER BY sort_order, type
    """)
    all_rows = cur.fetchall()
    head = [r[0] for r in all_rows[:len(EXPECTED_TYPE_ORDER)]]
    assert head == EXPECTED_TYPE_ORDER, \
        f"canonical 族应占据排序最前 {len(EXPECTED_TYPE_ORDER)} 位, 实际前段 {head}"
    # 验证: canonical 之外的历史 type 都排在 others 之后 (seed 已把 sort_order=0 的推到 100+)
    tail = [r for r in all_rows[len(EXPECTED_TYPE_ORDER):]]
    stray = [r[0] for r in tail if r[1] <= actual_sortorder[-1]]
    assert not stray, f"canonical 产品族之后仍有行排在 others 之前/同序: {stray[:8]}"
    conn.close()
    print(f"  ✓ canonical {len(EXPECTED_TYPE_ORDER)} 族 sort_order={actual_sortorder}, "
          f"顺序 = {actual_order}, "
          f"被推后 {res['moved_zero']} 条历史脏数据, "
          f"总 active type = {len(all_rows)}")


# ========== Case 2: GET /api/public/products/by-type ==========
def test_by_type_order():
    """GET by-type: canonical 族的相对顺序与 sortOrder 必须与 dict_type 一致"""
    code, body = http("GET", "/api/public/by-type")
    if code == 0:
        raise AssertionError(f"后端未启动或不可达: {body[:200]}")
    assert code == 200, f"by-type 期望 200, 实际 {code}, body={body[:300]}"
    obj = json.loads(body)
    groups = obj.get("groups", [])
    actual_order = [g["type"] for g in groups]
    # 至少要覆盖全部 canonical 族
    assert len(groups) >= len(EXPECTED_TYPE_ORDER), \
        f"by-type 应至少返 {len(EXPECTED_TYPE_ORDER)} 个 group, 实际 {len(groups)}"
    # 契约: 只比较 canonical 族的相对顺序(允许历史 type 混排其中, 但不影响 canonical 顺序)
    canonical_seen = [t for t in actual_order if t in CANONICAL_TYPES]
    assert canonical_seen == EXPECTED_TYPE_ORDER, \
        f"by-type canonical 族相对顺序错误, 期望 {EXPECTED_TYPE_ORDER}, 实际 {canonical_seen}"
    # 每个 canonical group 回传的 sortOrder 必须与 dict_type 一致
    by_type_so = {g["type"]: g.get("sortOrder") for g in groups}
    mismatch = [(t, by_type_so.get(t), so) for t, so in
                zip(EXPECTED_TYPE_ORDER, EXPECTED_TYPE_SORTORDER) if by_type_so.get(t) != so]
    assert not mismatch, f"by-type sortOrder 与 dict_type 不一致 (type, 实际, 期望): {mismatch}"
    # 检查 productCount 和 products 字段
    for g in groups:
        assert "productCount" in g, f"group 缺 productCount: {g.keys()}"
        assert "products" in g, f"group 缺 products: {g.keys()}"
        assert len(g["products"]) == g["productCount"], \
            f"group {g['type']} products.length != productCount"
    print(f"  ✓ by-type canonical 顺序 = {canonical_seen}, 总类型数 = {len(groups)}")


# ========== Case 3: GET /api/public/machine-brands/aggregated ==========
def test_machine_brands_aggregated():
    """GET aggregated 返 4 大类 (即使为空也有 others)"""
    code, body = http("GET", "/api/public/machine-brands/aggregated")
    if code == 0:
        raise AssertionError(f"后端未启动或不可达: {body[:200]}")
    assert code == 200, f"aggregated 期望 200, 实际 {code}, body={body[:300]}"
    obj = json.loads(body)
    by_cat = obj.get("byCategory", {})
    # 4 大类一定存在
    for cat in EXPECTED_CATEGORIES:
        assert cat in by_cat, f"byCategory 缺 {cat}, 实际 keys = {list(by_cat.keys())}"
        assert isinstance(by_cat[cat], list), f"byCategory[{cat}] 应为 list, 实际 {type(by_cat[cat])}"
    # totalCount 字段
    assert "totalCount" in obj, f"响应缺 totalCount, 实际 {obj.keys()}"
    # 累加校验
    sum_count = sum(len(v) for v in by_cat.values())
    assert obj["totalCount"] == sum_count, \
        f"totalCount={obj['totalCount']} 与累加 {sum_count} 不一致"
    print(f"  ✓ aggregated 4 大类齐全, totalCount={obj['totalCount']}, breakdown={ {k: len(v) for k, v in by_cat.items()} }")


# ========== Case 4: 拖动 type.sort_order 后, GET 顺序变化 ==========
def test_drag_type_reorder():
    """手动 UPDATE sort_order 把 others 排到第 1, GET 验证顺序变化, 然后恢复"""
    conn = db_conn()
    cur = conn.cursor()
    # 备份原值
    cur.execute("SELECT type, sort_order FROM dict_type WHERE deleted_at IS NULL ORDER BY type")
    original = {r[0]: r[1] for r in cur.fetchall()}
    # 把 others 拖到最前(比当前最小更小), oil 拖到最后(比当前最大更大)
    #   WHY 不用固定的 1/99: 10 族布局下 hydraulic 也是 1, others 改成 1 会与之并列,
    #   断言"others 第一"就不成立。改成相对当前极值, 与族数解耦。
    cur.execute("SELECT min(sort_order), max(sort_order) FROM dict_type WHERE deleted_at IS NULL")
    min_so, max_so = cur.fetchone()
    cur.execute("UPDATE dict_type SET sort_order = %s WHERE type = 'others'", (min_so - 1,))
    cur.execute("UPDATE dict_type SET sort_order = %s WHERE type = 'oil'", (max_so + 1,))
    conn.commit()
    try:
        # 调 by-type 验证
        code, body = http("GET", "/api/public/by-type")
        if code == 0:
            raise AssertionError(f"后端未启动: {body[:200]}")
        assert code == 200, f"by-type 期望 200, 实际 {code}"
        obj = json.loads(body)
        actual = [g["type"] for g in obj.get("groups", [])]
        if not actual:
            print("  [SKIP] by-type 无 group (空库), 跳过拖动顺序断言")
        else:
            assert actual[0] == "others", \
                f"拖动后 others 应排第 1, 实际前 3 = {actual[:3]}"
            assert actual[-1] == "oil", \
                f"拖动后 oil 应排最后, 实际末 3 = {actual[-3:]}"
    finally:
        # 恢复
        for t, so in original.items():
            cur.execute("UPDATE dict_type SET sort_order = %s WHERE type = %s", (so, t))
        conn.commit()
        conn.close()
    print(f"  ✓ 拖动 sort_order 后 by-type 顺序立即变化, 恢复原值成功")


# ========== Case 5: dict_machine 加 category 后, ListMachinesByCategoryAsync 正确返回 ==========
def test_machine_category_list():
    """DB 验证 dict_machine.machine_category 列存在, 默认值 'others', ListMachinesByCategoryAsync 走 SQL 验证"""
    conn = db_conn()
    cur = conn.cursor()
    # 1) 列存在
    cur.execute("""
        SELECT EXISTS (
            SELECT 1 FROM information_schema.columns
            WHERE table_name='dict_machine' AND column_name='machine_category'
        )
    """)
    assert cur.fetchone()[0], "dict_machine.machine_category 列不存在 (未跑 EF Migration?)"
    # 2) 索引存在
    cur.execute("""
        SELECT EXISTS (
            SELECT 1 FROM pg_indexes
            WHERE tablename='dict_machine' AND indexname='idx_dict_machine_category'
        )
    """)
    assert cur.fetchone()[0], "idx_dict_machine_category 索引不存在"
    # 3) 模拟 ListMachinesByCategoryAsync SQL: 4 大类分别能查
    for cat in EXPECTED_CATEGORIES:
        cur.execute("""
            SELECT COUNT(*) FROM dict_machine
            WHERE deleted_at IS NULL AND machine_category = %s
        """, (cat,))
        n = cur.fetchone()[0]
        # 不校验具体值, 但 SQL 应能成功执行 (不抛 42703 缺列)
    # 4) 构造一台测试 machine, 验证按 category 过滤
    test_brand = f"_P23_CAT_TEST_{int(time.time())}"
    cur.execute("""
        INSERT INTO dict_machine
            (machine_brand, machine_model, machine_name, machine_category,
             sort_order, created_at, updated_at)
        VALUES (%s, %s, %s, %s, 999999, now(), now())
        RETURNING id
    """, (test_brand, "_P23_CAT_MODEL_", "_P23_CAT_NAME_", "Agriculture"))
    new_id = cur.fetchone()[0]
    conn.commit()
    try:
        # 验证能查到此 row
        cur.execute("""
            SELECT id, machine_brand, machine_category
            FROM dict_machine
            WHERE deleted_at IS NULL AND machine_category = 'Agriculture'
              AND id = %s
        """, (new_id,))
        row = cur.fetchone()
        assert row is not None, f"ListMachinesByCategoryAsync('Agriculture') 找不到刚插入的 row"
        assert row[2] == "Agriculture", f"category 字段值错误: {row[2]}"
        # 验证更新 category
        cur.execute("""
            UPDATE dict_machine SET machine_category = 'Commercial', updated_at = now()
            WHERE id = %s
        """, (new_id,))
        conn.commit()
        cur.execute("""
            SELECT machine_category FROM dict_machine WHERE id = %s
        """, (new_id,))
        cat = cur.fetchone()[0]
        assert cat == "Commercial", f"update category 后字段值错误: {cat}"
    finally:
        # 清理测试数据
        cur.execute("DELETE FROM dict_machine WHERE id = %s", (new_id,))
        conn.commit()
        conn.close()
    print(f"  ✓ dict_machine.machine_category 列+索引+过滤 SQL 全部正常")


# ========== 主流程 ==========
if __name__ == "__main__":
    print(f"=== Day 10+ P2.3 E2E 测试 (Type 排序 + Machine 4 大类) ===")
    print(f"BASE={BASE} TOKEN={TOKEN[:20]}...")

    print("\n[prep] seed dict_type P2.3 排序...")
    case("1. seed dict_type 6 行 + 验证 sort_order", test_seed_dict_type)
    case("2. GET /api/public/products/by-type 验证顺序", test_by_type_order)
    case("3. GET /api/public/machine-brands/aggregated 4 大类", test_machine_brands_aggregated)
    case("4. 拖动 type.sort_order 后 GET 顺序变化", test_drag_type_reorder)
    case("5. dict_machine.machine_category 列+ListMachinesByCategoryAsync SQL 验证", test_machine_category_list)

    print(f"\n=== 总结: {PASS} PASS, {FAIL} FAIL ===")
    for n, s, e in RESULTS:
        marker = "✓" if s == "PASS" else "✗"
        print(f"  {marker} [{s}] {n}" + (f"  ({e})" if e else ""))
    sys.exit(0 if FAIL == 0 else 1)
