-- OEM 搜索忽略空格、连字符及其他非 ASCII 字母数字分隔符；原始字段值不变。idempotent 可重跑: CREATE INDEX CONCURRENTLY IF NOT EXISTS，逐条自动提交。
-- WHY 并发建索引：正式目录仍接受查询与写入，避免迁移期间锁住整张产品/交叉引用表。
-- 注意：CONCURRENTLY 不能放在事务块中；迁移执行器必须逐条以自动提交模式运行本文件。
-- WHY GIN 表达式索引：搜索条件对同一规范化表达式执行子串匹配，避免百万级目录退化为全表扫描。
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_products_oem_no_display_normalized_trgm
    ON products USING gin (upper(regexp_replace(oem_no_display, '[^A-Za-z0-9]', '', 'g')) gin_trgm_ops);
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_products_oem_no_display_normalized_exact
    ON products (upper(regexp_replace(oem_no_display, '[^A-Za-z0-9]', '', 'g')));
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_products_oem_2_normalized_trgm
    ON products USING gin (upper(regexp_replace(oem_2, '[^A-Za-z0-9]', '', 'g')) gin_trgm_ops);
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_products_oem_2_normalized_exact
    ON products (upper(regexp_replace(oem_2, '[^A-Za-z0-9]', '', 'g')));
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_products_mr_1_normalized_trgm
    ON products USING gin (upper(regexp_replace(mr_1, '[^A-Za-z0-9]', '', 'g')) gin_trgm_ops);
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_xrefs_oem_no_3_normalized_trgm
    ON cross_references USING gin (upper(regexp_replace(oem_no_3, '[^A-Za-z0-9]', '', 'g')) gin_trgm_ops);
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_xrefs_oem_no_3_normalized_exact
    ON cross_references (upper(regexp_replace(oem_no_3, '[^A-Za-z0-9]', '', 'g')));
CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_xrefs_oem_2_normalized_trgm
    ON cross_references USING gin (upper(regexp_replace(oem_2, '[^A-Za-z0-9]', '', 'g')) gin_trgm_ops);
