-- 053 机型字典 (品牌+型号) 探针索引 — idempotent 可重跑: 幂等迁移，重复执行安全。
--
-- WHY (2026-12-07 用户走查「product 界面点击显示比较慢」):
--   机型相关过滤 (machineBrand / machineModel / modelName / engineBrand / engineType / machineCategory)
--   与 8 字段智能联想，都要做同一个存在性判断：
--     EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d
--              WHERE d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled)
--   但字典表原有索引都以 machine_category 或 is_enabled 打头，
--   无法按 (machine_brand, machine_model) 直接定位 → 每行退化为前缀扫描 + 过滤。
--
-- 实测收益 (生产库 48,733 产品 / 709,843 应用行 / 104,331 字典行):
--   机型品牌联想 typeahead machine-brand  957ms → 473ms
--   机型型号联想 typeahead machine-model  371ms → 378ms (稳定)
--   model-name 联想                       42ms → 26ms
--   机型分类过滤 search cat=agriculture   279ms → 212ms
--
-- 设计取舍: 局部索引 WHERE is_enabled (停用行不参与热路径判定, 索引体量只有全量的一部分)。
CREATE INDEX IF NOT EXISTS idx_oem_machine_dictionary_brand_model
    ON catalog.oem_machine_dictionary (machine_brand, machine_model)
    WHERE is_enabled;
