-- 047 OEM 正式机型字典启停 (阶段 4) — idempotent 可重跑: 全部 DDL 使用 IF NOT EXISTS / CREATE OR REPLACE。
-- 目标: 管理员可停用/恢复 catalog.oem_machine_dictionary 中的机型, 停用记录保留不删除。
-- 兼容: 新增列均有默认值 (is_enabled=true), 存量数据与现有接口行为不变。
-- 可逆: 见文件末尾回滚说明 (先恢复 042 的 refresh 函数定义, 再删除列/索引)。
-- 幂等: 所有 DDL 使用 IF NOT EXISTS / CREATE OR REPLACE, 重复执行安全。

BEGIN;

ALTER TABLE catalog.oem_machine_dictionary
    ADD COLUMN IF NOT EXISTS is_enabled  BOOLEAN NOT NULL DEFAULT TRUE,
    ADD COLUMN IF NOT EXISTS disabled_at TIMESTAMPTZ,
    ADD COLUMN IF NOT EXISTS disabled_by TEXT;

CREATE INDEX IF NOT EXISTS idx_oem_machine_dictionary_enabled
    ON catalog.oem_machine_dictionary (is_enabled, machine_category, machine_brand, machine_model);

-- ETL 批次刷新会 DELETE 本批次旧行再重新聚合; 若不做状态继承, 重新导入后停用状态会丢失。
-- WHY 按 (machine_brand, machine_model) 继承而非按批次: 同一机型可能出现在不同批次,
--   管理员停用的是"这个机型", 不是"这个批次里的这条记录"。
CREATE OR REPLACE FUNCTION catalog.refresh_oem_machine_dictionary(p_batch_id BIGINT)
RETURNS BIGINT
LANGUAGE plpgsql
AS $$
DECLARE
    v_count BIGINT;
BEGIN
    CREATE TEMP TABLE IF NOT EXISTS tmp_oem_machine_disabled (
        machine_brand TEXT NOT NULL,
        machine_model TEXT NOT NULL,
        disabled_at   TIMESTAMPTZ,
        disabled_by   TEXT,
        PRIMARY KEY (machine_brand, machine_model)
    ) ON COMMIT DROP;
    TRUNCATE tmp_oem_machine_disabled;

    INSERT INTO tmp_oem_machine_disabled (machine_brand, machine_model, disabled_at, disabled_by)
    SELECT DISTINCT ON (machine_brand, machine_model)
           machine_brand, machine_model, disabled_at, disabled_by
    FROM catalog.oem_machine_dictionary
    WHERE is_enabled = FALSE
    ORDER BY machine_brand, machine_model, disabled_at DESC NULLS LAST;

    DELETE FROM catalog.oem_machine_dictionary WHERE source_batch_id = p_batch_id;

    INSERT INTO catalog.oem_machine_dictionary (
        source_batch_id, machine_brand, machine_model, machine_name,
        machine_category, oem_product_count, application_row_count,
        first_seen_at, last_seen_at, is_enabled, disabled_at, disabled_by)
    SELECT
        p_batch_id,
        btrim(a.machine_brand),
        btrim(a.machine_model),
        NULLIF(btrim(max(a.model_name)), ''),
        'others',
        count(DISTINCT a.oem_product_id),
        count(*),
        min(a.created_at),
        max(a.created_at),
        (t.machine_brand IS NULL),
        t.disabled_at,
        t.disabled_by
    FROM catalog.oem_machine_applications a
    LEFT JOIN tmp_oem_machine_disabled t
           ON t.machine_brand = btrim(a.machine_brand)
          AND t.machine_model = btrim(a.machine_model)
    WHERE a.source_batch_id = p_batch_id
      AND NULLIF(btrim(a.machine_brand), '') IS NOT NULL
      AND NULLIF(btrim(a.machine_model), '') IS NOT NULL
    GROUP BY btrim(a.machine_brand), btrim(a.machine_model), t.machine_brand, t.disabled_at, t.disabled_by;

    GET DIAGNOSTICS v_count = ROW_COUNT;
    RETURN v_count;
END;
$$;

COMMIT;

-- 回滚 (手工执行, 需在维护窗口):
-- DROP INDEX IF EXISTS catalog.idx_oem_machine_dictionary_enabled;
-- ALTER TABLE catalog.oem_machine_dictionary
--     DROP COLUMN IF EXISTS disabled_by,
--     DROP COLUMN IF EXISTS disabled_at,
--     DROP COLUMN IF EXISTS is_enabled;
-- 然后从 042_oem_machine_dictionary.sql 复制并执行 refresh_oem_machine_dictionary 原定义。
