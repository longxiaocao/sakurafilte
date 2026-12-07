-- 正式 OEM 目录人工覆盖层。idempotent 可重跑: CREATE TABLE IF NOT EXISTS，重复执行安全。
-- 原始 catalog 是导入基线；人工修改只写 override，重跑 Excel 导入不会静默覆盖人工值。

BEGIN;

CREATE TABLE IF NOT EXISTS catalog.oem_product_overrides (
    oem_product_id BIGINT PRIMARY KEY REFERENCES catalog.oem_products(id) ON DELETE CASCADE,
    override_values JSONB NOT NULL DEFAULT '{}'::jsonb,
    updated_by TEXT NOT NULL,
    change_reason TEXT,
    updated_at TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE TABLE IF NOT EXISTS catalog.oem_product_override_audit (
    id BIGINT GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    oem_product_id BIGINT NOT NULL REFERENCES catalog.oem_products(id) ON DELETE CASCADE,
    oem_no_1 TEXT NOT NULL,
    changed_fields JSONB NOT NULL,
    before_values JSONB NOT NULL,
    after_values JSONB NOT NULL,
    changed_by TEXT NOT NULL,
    change_reason TEXT,
    created_at TIMESTAMPTZ NOT NULL DEFAULT now()
);

CREATE INDEX IF NOT EXISTS idx_oem_product_override_audit_product
    ON catalog.oem_product_override_audit (oem_product_id, created_at DESC);

CREATE OR REPLACE FUNCTION catalog.apply_oem_product_override(
    p_oem_no_1 TEXT,
    p_values JSONB,
    p_expected_xmin TEXT,
    p_changed_by TEXT,
    p_change_reason TEXT
)
RETURNS TABLE (new_xmin TEXT, effective_values JSONB)
LANGUAGE plpgsql
AS $$
DECLARE
    v_product_id BIGINT;
    v_oem_key TEXT;
    v_current JSONB := '{}'::jsonb;
    v_expected TEXT;
    v_actual TEXT;
    v_after JSONB;
    v_changed JSONB;
BEGIN
    IF jsonb_typeof(p_values) <> 'object' THEN
        RAISE EXCEPTION '覆盖值必须是 JSON 对象' USING ERRCODE = '22023';
    END IF;
    IF p_values ?| ARRAY['oemNo1', 'oem_no_1', 'mr1', 'mr_1'] THEN
        RAISE EXCEPTION 'OEM NO 1 和 MR.1 不是可编辑字段' USING ERRCODE = '22023';
    END IF;
    IF EXISTS (
        SELECT 1
          FROM jsonb_object_keys(p_values) AS keys(k)
         WHERE k NOT IN (
             'productName1', 'productName2', 'type', 'oemBrand', 'oemNo3', 'oem2',
             'h1', 'h2', 'h3', 'h4', 'd1', 'd2', 'd3', 'd4', 'd7', 'd8',
             'media', 'mediaModel', 'sealingMaterial', 'efficiency1', 'efficiency2', 'remark')) THEN
        RAISE EXCEPTION '包含不支持的 Catalog 编辑字段' USING ERRCODE = '22023';
    END IF;
    SELECT p.id, p.oem_key, COALESCE(o.override_values, '{}'::jsonb),
           COALESCE(o.xmin::text, p.xmin::text)
      INTO v_product_id, v_oem_key, v_current, v_actual
      FROM catalog.oem_products p
      LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id = p.id
     WHERE p.oem_key = catalog.normalize_oem_no1(p_oem_no_1)
     FOR UPDATE OF p;
    IF v_product_id IS NULL THEN
        RAISE EXCEPTION 'OEM NO 1 不存在: %', p_oem_no_1 USING ERRCODE = 'P0002';
    END IF;
    v_expected := NULLIF(btrim(p_expected_xmin), '');
    IF v_expected IS NOT NULL AND v_expected <> v_actual THEN
        RAISE EXCEPTION '目录记录已被其他用户修改' USING ERRCODE = '40001';
    END IF;
    v_after := v_current || p_values;
    SELECT COALESCE(jsonb_object_agg(k, jsonb_build_object('before', v_current -> k, 'after', v_after -> k)), '{}'::jsonb)
      INTO v_changed
      FROM jsonb_object_keys(p_values) AS keys(k)
     WHERE v_current -> k IS DISTINCT FROM v_after -> k;
    INSERT INTO catalog.oem_product_overrides (oem_product_id, override_values, updated_by, change_reason)
    VALUES (v_product_id, v_after, p_changed_by, NULLIF(btrim(p_change_reason), ''))
    ON CONFLICT (oem_product_id) DO UPDATE
       SET override_values = EXCLUDED.override_values, updated_by = EXCLUDED.updated_by,
           change_reason = EXCLUDED.change_reason, updated_at = now();
    INSERT INTO catalog.oem_product_override_audit
        (oem_product_id, oem_no_1, changed_fields, before_values, after_values, changed_by, change_reason)
    VALUES (v_product_id, v_oem_key, v_changed, v_current, v_after, p_changed_by, NULLIF(btrim(p_change_reason), ''));
    SELECT o.xmin::text, o.override_values INTO new_xmin, effective_values
      FROM catalog.oem_product_overrides o WHERE o.oem_product_id = v_product_id;
    RETURN NEXT;
END;
$$;

COMMIT;
