-- OEM 正式机型字典 — idempotent 可重跑: CREATE TABLE IF NOT EXISTS / ADD COLUMN IF NOT EXISTS，重复执行安全。
-- 来源：catalog.oem_machine_applications（三个 OEM Excel 合并去重后的正式目录）
-- 不读取、不覆盖 public.dict_machine 测试字典。

BEGIN;

CREATE TABLE IF NOT EXISTS catalog.oem_machine_dictionary (
    id                  BIGSERIAL PRIMARY KEY,
    source_batch_id     BIGINT NOT NULL REFERENCES staging.import_batches(id),
    machine_brand       TEXT NOT NULL,
    machine_model       TEXT NOT NULL,
    machine_name        TEXT,
    machine_category    TEXT NOT NULL DEFAULT 'others',
    oem_product_count   BIGINT NOT NULL DEFAULT 0,
    application_row_count BIGINT NOT NULL DEFAULT 0,
    first_seen_at       TIMESTAMPTZ NOT NULL DEFAULT now(),
    last_seen_at        TIMESTAMPTZ NOT NULL DEFAULT now(),
    CONSTRAINT uq_oem_machine_dictionary_source_key
        UNIQUE (source_batch_id, machine_brand, machine_model)
);

CREATE INDEX IF NOT EXISTS idx_oem_machine_dictionary_tree
    ON catalog.oem_machine_dictionary (machine_category, machine_brand, machine_model);

CREATE OR REPLACE FUNCTION catalog.refresh_oem_machine_dictionary(p_batch_id BIGINT)
RETURNS BIGINT
LANGUAGE plpgsql
AS $$
DECLARE
    v_count BIGINT;
BEGIN
    DELETE FROM catalog.oem_machine_dictionary WHERE source_batch_id = p_batch_id;

    INSERT INTO catalog.oem_machine_dictionary (
        source_batch_id, machine_brand, machine_model, machine_name,
        machine_category, oem_product_count, application_row_count,
        first_seen_at, last_seen_at)
    SELECT
        p_batch_id,
        btrim(a.machine_brand),
        btrim(a.machine_model),
        NULLIF(btrim(max(a.model_name)), ''),
        'others',
        count(DISTINCT a.oem_product_id),
        count(*),
        min(a.created_at),
        max(a.created_at)
    FROM catalog.oem_machine_applications a
    WHERE a.source_batch_id = p_batch_id
      AND NULLIF(btrim(a.machine_brand), '') IS NOT NULL
      AND NULLIF(btrim(a.machine_model), '') IS NOT NULL
    GROUP BY btrim(a.machine_brand), btrim(a.machine_model);

    GET DIAGNOSTICS v_count = ROW_COUNT;
    RETURN v_count;
END;
$$;

SELECT catalog.refresh_oem_machine_dictionary(1);

COMMIT;
