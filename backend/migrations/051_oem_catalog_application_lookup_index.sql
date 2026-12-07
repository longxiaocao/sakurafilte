-- 公开目录详情按 OEM 产品选取第一条可见机型应用名称，并保持按应用 id 的稳定顺序。idempotent 可重跑: CREATE INDEX IF NOT EXISTS。
-- WHY: 仅有 applications.id 主键时，PG 会为每个首屏产品扫描整个 70 万行主键索引；
--      复合索引按产品定位并保持 id 顺序，覆盖名称与字典启停判定所需字段。
CREATE INDEX IF NOT EXISTS idx_oem_catalog_apps_product_id_id
    ON catalog.oem_machine_applications (oem_product_id, id)
    INCLUDE (product_name_2, machine_brand, machine_model);
