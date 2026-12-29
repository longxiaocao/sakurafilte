-- 065_catalog_override_public_sync.sql
-- idempotent 可重跑: 幂等迁移，重复执行安全（CREATE OR REPLACE FUNCTION）。
-- 目的: 目录编辑覆盖（PUT /api/admin/oem-catalog/products/override）在同一事务内同步
--       public.products 兼容投影层并写入 search_index_pending，消除旧公开搜索/SEO 详情页
--       仍显示旧值的双存储偏差；catalog 侧行为、返回契约与字段白名单完全不变。
-- 说明: oemBrand/oemNo3/oem2 仅存于覆盖 JSON，不参与 catalog 生效派生，故不同步到 products。
--       匹配 public.products 时优先按 mr_1，mr_1 为 NULL 时按 oem_no_normalized 兜底
--       （快捷添加写入的 legacy 行 mr_1 可为空）；经 Meili 安全净化导致键不等的历史行安全跳过不报错。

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
    v_legacy_id BIGINT;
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
    -- 同步 public 兼容投影层与 Meili 重建信号（字段映射与 036 一致）
    -- 覆盖保存与派生同步在同一事务内：public 更新失败会整体回滚，杜绝半写。
    UPDATE public.products p
       SET product_name_1 = CASE WHEN v_after ? 'productName1' THEN NULLIF(v_after->>'productName1', '') ELSE p.product_name_1 END,
           product_name_2 = CASE WHEN v_after ? 'productName2' THEN NULLIF(v_after->>'productName2', '') ELSE p.product_name_2 END,
           type = CASE WHEN v_after ? 'type' THEN COALESCE(NULLIF(v_after->>'type', ''), 'others') ELSE p.type END,
           d1_mm = CASE WHEN v_after ? 'd1' THEN public.parse_spec_numeric(v_after->>'d1') ELSE p.d1_mm END,
           d1_mm_raw = CASE WHEN v_after ? 'd1' THEN NULLIF(v_after->>'d1', '') ELSE p.d1_mm_raw END,
           d2_mm = CASE WHEN v_after ? 'd2' THEN public.parse_spec_numeric(v_after->>'d2') ELSE p.d2_mm END,
           d2_mm_raw = CASE WHEN v_after ? 'd2' THEN NULLIF(v_after->>'d2', '') ELSE p.d2_mm_raw END,
           d3_mm = CASE WHEN v_after ? 'd3' THEN public.parse_spec_numeric(v_after->>'d3') ELSE p.d3_mm END,
           d3_mm_raw = CASE WHEN v_after ? 'd3' THEN NULLIF(v_after->>'d3', '') ELSE p.d3_mm_raw END,
           d4_mm = CASE WHEN v_after ? 'd4' THEN public.parse_spec_numeric(v_after->>'d4') ELSE p.d4_mm END,
           d4_mm_raw = CASE WHEN v_after ? 'd4' THEN NULLIF(v_after->>'d4', '') ELSE p.d4_mm_raw END,
           h1_mm = CASE WHEN v_after ? 'h1' THEN public.parse_spec_numeric(v_after->>'h1') ELSE p.h1_mm END,
           h1_mm_raw = CASE WHEN v_after ? 'h1' THEN NULLIF(v_after->>'h1', '') ELSE p.h1_mm_raw END,
           h2_mm = CASE WHEN v_after ? 'h2' THEN public.parse_spec_numeric(v_after->>'h2') ELSE p.h2_mm END,
           h2_mm_raw = CASE WHEN v_after ? 'h2' THEN NULLIF(v_after->>'h2', '') ELSE p.h2_mm_raw END,
           h3_mm = CASE WHEN v_after ? 'h3' THEN public.parse_spec_numeric(v_after->>'h3') ELSE p.h3_mm END,
           h3_mm_raw = CASE WHEN v_after ? 'h3' THEN NULLIF(v_after->>'h3', '') ELSE p.h3_mm_raw END,
           h4_mm = CASE WHEN v_after ? 'h4' THEN public.parse_spec_numeric(v_after->>'h4') ELSE p.h4_mm END,
           h4_mm_raw = CASE WHEN v_after ? 'h4' THEN NULLIF(v_after->>'h4', '') ELSE p.h4_mm_raw END,
           d7_thread = CASE WHEN v_after ? 'd7' THEN NULLIF(v_after->>'d7', '') ELSE p.d7_thread END,
           d8_thread = CASE WHEN v_after ? 'd8' THEN NULLIF(v_after->>'d8', '') ELSE p.d8_thread END,
           media = CASE WHEN v_after ? 'media' THEN NULLIF(v_after->>'media', '') ELSE p.media END,
           media_model = CASE WHEN v_after ? 'mediaModel' THEN NULLIF(v_after->>'mediaModel', '') ELSE p.media_model END,
           sealing_material = CASE WHEN v_after ? 'sealingMaterial' THEN NULLIF(v_after->>'sealingMaterial', '') ELSE p.sealing_material END,
           efficiency_1 = CASE WHEN v_after ? 'efficiency1' THEN NULLIF(v_after->>'efficiency1', '') ELSE p.efficiency_1 END,
           efficiency_2 = CASE WHEN v_after ? 'efficiency2' THEN NULLIF(v_after->>'efficiency2', '') ELSE p.efficiency_2 END,
           remark = CASE WHEN v_after ? 'remark' THEN NULLIF(v_after->>'remark', '') ELSE p.remark END,
           updated_at = (now() AT TIME ZONE 'UTC')
     WHERE p.mr_1 = v_oem_key
        OR (p.mr_1 IS NULL AND catalog.normalize_oem_no1(COALESCE(p.oem_no_normalized, p.oem_no_display)) = v_oem_key)
     RETURNING p.id INTO v_legacy_id;

    IF v_legacy_id IS NOT NULL THEN
        INSERT INTO public.search_index_pending (operation, payload, retry_count, created_at, next_retry_at)
        VALUES ('index', jsonb_build_object('product_id', v_legacy_id, 'mr1', v_oem_key, 'trigger', 'catalog_override'),
                0, (now() AT TIME ZONE 'UTC'), (now() AT TIME ZONE 'UTC'));
    END IF;

    RETURN NEXT;
END;
$$;

COMMIT;
