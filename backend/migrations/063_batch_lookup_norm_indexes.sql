-- 批量 OEM 逐行明细查询的精确归一化等值索引。idempotent 可重跑。
-- WHY: /api/admin/oem-catalog/batch-lookup 对 xref.oem_no_3 与 products.oem_no_1_normalized
--   做 regexp_replace(lower(...), '[^[:alnum:]]', '', 'g') = @norm 精确匹配；
--   050 迁移仅建了 GIN trigram 索引，400 个 OEM 的等值比对仍需大量 trigram 过滤与堆回表。
--   与查询表达式完全一致的 btree 表达式索引让每批 80 个 OEM 走 Index Scan。
-- 注意：CONCURRENTLY 不能放在事务块中；迁移执行器必须逐条以自动提交模式运行本文件（与 048 一致）。
CREATE INDEX CONCURRENTLY IF NOT EXISTS idx_oem_catalog_xrefs_no3_norm_btree
    ON catalog.oem_cross_references (regexp_replace(lower(oem_no_3), '[^[:alnum:]]', '', 'g'));

CREATE INDEX CONCURRENTLY IF NOT EXISTS idx_oem_catalog_products_no1_norm_btree
    ON catalog.oem_products (regexp_replace(lower(oem_no_1_normalized), '[^[:alnum:]]', '', 'g'));

CREATE INDEX CONCURRENTLY IF NOT EXISTS idx_oem_catalog_products_display_norm_btree
    ON catalog.oem_products (regexp_replace(lower(oem_no_1_display), '[^[:alnum:]]', '', 'g'));
