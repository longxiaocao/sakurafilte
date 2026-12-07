-- 公开 OEM NO.1 目录的全局关键词采用 regexp_replace(... ) LIKE '%...%'。idempotent 可重跑: CREATE EXTENSION/INDEX IF NOT EXISTS。
-- WHY: 与查询完全一致的表达式 GIN trigram 索引可避免对 50 万级交叉引用和机型应用全表扫描。
--      索引按各源表分别匹配，再由 API 合并产品 ID；不修改业务数据。
-- 可重跑；pg_trgm 在旧产品搜索迁移中已使用，这里仍显式兜底。

CREATE EXTENSION IF NOT EXISTS pg_trgm;

CREATE INDEX IF NOT EXISTS idx_oem_catalog_products_display_norm_trgm
    ON catalog.oem_products USING gin
    (regexp_replace(lower(oem_no_1_display), '[^[:alnum:]]', '', 'g') gin_trgm_ops);

CREATE INDEX IF NOT EXISTS idx_oem_catalog_products_normalized_norm_trgm
    ON catalog.oem_products USING gin
    (regexp_replace(lower(oem_no_1_normalized), '[^[:alnum:]]', '', 'g') gin_trgm_ops);

CREATE INDEX IF NOT EXISTS idx_oem_catalog_products_names_norm_trgm
    ON catalog.oem_products USING gin
    (regexp_replace(lower(product_name_candidates::text), '[^[:alnum:]]', '', 'g') gin_trgm_ops);

CREATE INDEX IF NOT EXISTS idx_oem_catalog_xrefs_brand_norm_trgm
    ON catalog.oem_cross_references USING gin
    (regexp_replace(lower(oem_brand), '[^[:alnum:]]', '', 'g') gin_trgm_ops);

CREATE INDEX IF NOT EXISTS idx_oem_catalog_xrefs_no3_norm_trgm
    ON catalog.oem_cross_references USING gin
    (regexp_replace(lower(oem_no_3), '[^[:alnum:]]', '', 'g') gin_trgm_ops);

CREATE INDEX IF NOT EXISTS idx_oem_catalog_apps_brand_norm_trgm
    ON catalog.oem_machine_applications USING gin
    (regexp_replace(lower(machine_brand), '[^[:alnum:]]', '', 'g') gin_trgm_ops);

CREATE INDEX IF NOT EXISTS idx_oem_catalog_apps_model_norm_trgm
    ON catalog.oem_machine_applications USING gin
    (regexp_replace(lower(machine_model), '[^[:alnum:]]', '', 'g') gin_trgm_ops);

CREATE INDEX IF NOT EXISTS idx_oem_catalog_apps_name_norm_trgm
    ON catalog.oem_machine_applications USING gin
    (regexp_replace(lower(model_name), '[^[:alnum:]]', '', 'g') gin_trgm_ops);

CREATE INDEX IF NOT EXISTS idx_oem_catalog_apps_engine_brand_norm_trgm
    ON catalog.oem_machine_applications USING gin
    (regexp_replace(lower(engine_brand), '[^[:alnum:]]', '', 'g') gin_trgm_ops);

CREATE INDEX IF NOT EXISTS idx_oem_catalog_apps_engine_type_norm_trgm
    ON catalog.oem_machine_applications USING gin
    (regexp_replace(lower(engine_type), '[^[:alnum:]]', '', 'g') gin_trgm_ops);
