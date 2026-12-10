-- ============================================================================
-- 正式执行版: 修复 6 条 HIGH 未分类产品 (2026-12-10)
-- 前置条件: 先跑 fix-unclassified-high-confidence.sql (dry-run) 确认 6 行命中
-- 决策依据/字段语义/42946 说明: 见 dry-run 版文件头
--
-- 回滚: 用本目录 fix-unclassified-high-confidence.rollback.sql
--   (它依据 audit_unclassified_fix_20261210 审计表精确还原 products + cross_references,
--    并写回滚索引重建信号; 不要手写 UPDATE 全表。)
-- ============================================================================

\set ON_ERROR_STOP on

BEGIN;

CREATE TEMP TABLE _fix_targets (
    oem_no_normalized  text PRIMARY KEY,
    expect_old_name    text NOT NULL,
    new_name           text NOT NULL,
    new_type           text NOT NULL,
    evidence           text NOT NULL
) ON COMMIT DROP;

INSERT INTO _fix_targets VALUES
  ('4004953',      'Complete Filter', 'Fuel Filter',      'fuel',      'FAUDI fuel 48/51=94% (CSV 98%,n=87)'),
  ('FW6.100-0.33', 'Complete Filter', 'Fuel Filter',      'fuel',      'FAUDI fuel 48/51=94% (CSV 98%,n=87)'),
  ('AVF022V002PVJ','Filter',          'Hydraulic Filter', 'hydraulic', 'PALL hydraulic 1077/1951=55% (CSV 74%,n=4992)'),
  ('9611-00-4H',   'Filter',          'Liquid Filter',    'process',   'PENTAIR process 259/305=85% (CSV Liquid 68%,n=534)'),
  ('42946',        'Complete Filter', 'Fuel Filter',      'fuel',      'STANADYNE fuel 93/129=72% (CSV 66%,n=225); WIX 记录是另一产品不动'),
  ('FM425TB200',   'Complete Filter', 'Fuel Filter',      'fuel',      'RELLUMIX fuel 51/70=73% (CSV 69%,n=120)');

-- 闸门 1: 原值精确匹配 (OEM + 旧产品名 + type=others)
DO $$
DECLARE bad int;
BEGIN
    SELECT count(*) INTO bad
    FROM _fix_targets t LEFT JOIN products p ON p.oem_no_normalized = t.oem_no_normalized
    WHERE p.id IS NULL OR p.product_name_1 IS DISTINCT FROM t.expect_old_name OR p.type <> 'others';
    IF bad > 0 THEN RAISE EXCEPTION '中止: % 条目标原值不符', bad; END IF;

    SELECT count(*) INTO bad FROM _fix_targets t
    WHERE NOT EXISTS (SELECT 1 FROM dict_type d WHERE d.type=t.new_type AND d.deleted_at IS NULL);
    IF bad > 0 THEN RAISE EXCEPTION '中止: % 条 type 短 key 非法', bad; END IF;

    SELECT count(*) INTO bad FROM _fix_targets t
    WHERE NOT EXISTS (SELECT 1 FROM products p2 WHERE p2.product_name_1 = t.new_name);
    IF bad > 0 THEN RAISE EXCEPTION '中止: % 条 product_name_1 非法', bad; END IF;

    RAISE NOTICE '三道闸门全部通过';
END $$;

-- 审计表: 记录回滚点 (只插一次)
CREATE TABLE IF NOT EXISTS audit_unclassified_fix_20261210 (
    product_id bigint PRIMARY KEY,
    oem_no_normalized text NOT NULL,
    old_name text NOT NULL,
    old_type text NOT NULL,
    new_name text NOT NULL,
    new_type text NOT NULL,
    changed_at timestamptz NOT NULL DEFAULT now()
);
INSERT INTO audit_unclassified_fix_20261210 (product_id, oem_no_normalized, old_name, old_type, new_name, new_type)
SELECT p.id, t.oem_no_normalized, p.product_name_1, p.type, t.new_name, t.new_type
FROM _fix_targets t JOIN products p ON p.oem_no_normalized = t.oem_no_normalized
ON CONFLICT (product_id) DO NOTHING;

-- 1) 更新 products
UPDATE products p
   SET product_name_1 = t.new_name,
       type = t.new_type
  FROM _fix_targets t
 WHERE p.oem_no_normalized = t.oem_no_normalized
   AND p.product_name_1 = t.expect_old_name
   AND p.type = 'others';

-- 闸门 2: others 必须恰好从 38 降到 32
DO $$
DECLARE n int;
BEGIN
    SELECT count(*) INTO n FROM products WHERE type='others';
    IF n <> 32 THEN RAISE EXCEPTION '中止: others 应为 32, 实际 %', n; END IF;
    RAISE NOTICE 'products 更新校验通过: others 38 -> %', n;
END $$;

-- 2) 同步 cross_references.product_name_1 (不动 WIX 那条)
UPDATE cross_references cr
   SET product_name_1 = t.new_name
  FROM _fix_targets t
 WHERE cr.oem_no_3 = t.oem_no_normalized
   AND cr.product_name_1 = t.expect_old_name;

-- 3) 写 Meili 索引重建信号 (worker 用 product_id + mr1 重建文档)
INSERT INTO search_index_pending (operation, payload, retry_count, created_at, next_retry_at)
SELECT 'index',
       jsonb_build_object('product_id', p.id, 'mr1', p.mr_1, 'trigger', 'unclassified_high_fix_20261210'),
       0, now(), now()
  FROM _fix_targets t JOIN products p ON p.oem_no_normalized = t.oem_no_normalized
 WHERE p.product_name_1 = t.new_name AND p.type = t.new_type;

\echo '=== APPLIED: 6 条 HIGH 已更新, 6 条索引重建信号已入队 ==='
COMMIT;
