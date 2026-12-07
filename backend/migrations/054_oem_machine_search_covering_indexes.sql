-- 054 机型检索覆盖索引 + 字典 trigram 索引 — idempotent 可重跑: 幂等迁移，重复执行安全。
--
-- 背景 (2026-12-07 用户走查「product 界面点击显示比较慢」收尾轮):
--   机型过滤/联想已改成「字典反向驱动」(字典 104,331 行按 (brand, model) 反查 apps)。
--   残留两个瓶颈，都在「取列」这一步：
--     1) apps 的 (machine_brand, machine_model) 索引不带 oem_product_id，
--        反查产品 id 必须回表 → 每个命中行一次堆访问 (实测 23,765 次)。
--     2) 字典侧的 LIKE 只能全表扫描 (104,331 行 × regexp_replace)。
--
-- 实测 (生产库, 同一 SQL, EXPLAIN ANALYZE):
--   machineModel=320D 过滤        218ms → 86ms   (反向驱动 66ms → 2.7ms)
--   machineBrand=CAT 过滤         136ms (字典 trigram 让窄品牌更快)
--   category+brand+model 组合     628ms → 313ms  (点目录里机型的真实路径)
--   q=oil 关键字搜索              366ms → 80ms   (q 的 apps 分支同样回表)
--   8 字段联想 (machine-brand/model)  85ms → 18ms
--
-- 说明: 覆盖索引与原 idx_catalog_oem_apps_machine 同前缀，保留原索引不动 (避免影响既有计划)。
CREATE INDEX IF NOT EXISTS idx_oem_catalog_apps_machine_covering
    ON catalog.oem_machine_applications (machine_brand, machine_model)
    INCLUDE (oem_product_id);

-- 字典品牌/型号前缀模糊匹配 (联想 + 过滤共用)
CREATE INDEX IF NOT EXISTS idx_oem_dictionary_brand_norm_trgm
    ON catalog.oem_machine_dictionary
    USING gin (regexp_replace(lower(machine_brand), '[^[:alnum:]]', '', 'g') gin_trgm_ops);

CREATE INDEX IF NOT EXISTS idx_oem_dictionary_model_norm_trgm
    ON catalog.oem_machine_dictionary
    USING gin (regexp_replace(lower(machine_model), '[^[:alnum:]]', '', 'g') gin_trgm_ops);
