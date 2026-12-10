-- 回滚 6 条 HIGH 未分类产品修复 (2026-12-10)
-- 只用审计表精确还原, 不碰其它产品。
\set ON_ERROR_STOP on

BEGIN;

DO $$
DECLARE n int;
BEGIN
    SELECT count(*) INTO n FROM audit_unclassified_fix_20261210;
    IF n <> 6 THEN RAISE EXCEPTION '中止: 审计表应有 6 条回滚点, 实际 %', n; END IF;
END $$;

-- 1) 还原 products
UPDATE products p
   SET product_name_1 = a.old_name,
       type = a.old_type
  FROM audit_unclassified_fix_20261210 a
 WHERE p.id = a.product_id;

-- 2) 还原 cross_references (按 产品ID + 现品类名 精确匹配)
UPDATE cross_references cr
   SET product_name_1 = a.old_name
  FROM audit_unclassified_fix_20261210 a
 WHERE cr.product_id = a.product_id
   AND cr.product_name_1 = a.new_name;

-- 3) 写回滚索引重建信号
INSERT INTO search_index_pending (operation, payload, retry_count, created_at, next_retry_at)
SELECT 'index',
       jsonb_build_object('product_id', p.id, 'mr1', p.mr_1, 'trigger', 'unclassified_high_rollback_20261210'),
       0, now(), now()
  FROM audit_unclassified_fix_20261210 a JOIN products p ON p.id = a.product_id;

DO $$
DECLARE n int;
BEGIN
    SELECT count(*) INTO n FROM products WHERE type='others';
    IF n <> 38 THEN RAISE EXCEPTION '中止: 回滚后 others 应为 38, 实际 %', n; END IF;
    RAISE NOTICE '回滚成功: others 32 -> %', n;
END $$;

COMMIT;
\echo '=== ROLLED BACK ==='
