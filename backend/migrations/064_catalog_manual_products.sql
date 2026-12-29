-- 064_catalog_manual_products.sql — 后台「快捷添加」写入正式目录 catalog 的手动来源批次与机型适配序列（idempotent 可重跑）。
-- WHY: catalog.oem_products / oem_cross_references / oem_machine_applications 的
--      source_batch_id 均为 NOT NULL 且外键指向 staging.import_batches；
--      管理员手工补录没有 Excel 导入批次，需要一条固定标识的手动批次行承载来源。
-- 幂等: 已存在手动批次/序列时直接跳过。

INSERT INTO staging.import_batches (status, specs_file_name, finished_at)
SELECT 'completed', '__manual_admin__', now()
WHERE NOT EXISTS (
    SELECT 1 FROM staging.import_batches WHERE specs_file_name = '__manual_admin__'
);

-- 手工机型适配使用独立高位序列，避免与导入来源的 source_application_id（实测 < 100 万）冲突。
CREATE SEQUENCE IF NOT EXISTS catalog.manual_machine_application_seq
    START WITH 900000000000;
