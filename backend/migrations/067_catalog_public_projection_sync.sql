-- idempotent 可重跑: CREATE OR REPLACE FUNCTION；不修改任何表结构，不触碰已有数据。
-- 067_catalog_public_projection_sync.sql
-- 目的: 双存储第三步阶段 E（ADR #70）——正式 OEM 目录发布（catalog.publish_oem_clean_batch）
--       在同事务内把本次批次涉及的目录产品派生到 public 兼容投影层（products / cross_references /
--       machine_applications），并让分类派生（catalog.refresh_product_families）同步 public.products.type，
--       使 public 成为 catalog 的派生投影，而不是只在 036 一次性装载后靠管理端各写路径零零散散地同步。
--
-- 背景: 036 一次性切换把 catalog 48,733 个锚点装载到 public；此后：
--   * 目录手工创建（AdminOemCatalogEndpoints）同事务写 catalog + public；
--   * 目录覆盖编辑（065）同事务更新 public 产品字段并写 search_index_pending；
--   * OEM 3 白名单/排序（066）同事务经 catalog.sync_public_xref 派生 public.cross_references；
--   * 但正式导入入口（/api/admin/oem-import/* -> StagingImportService -> StagingCleanService ->
--     OemCatalogPublishService -> catalog.publish_oem_clean_batch）只写 catalog，不同步 public。
--     客户通过新导入入口发布新目录后，旧公开读端点（/api/public/search/aggregate、
--     /api/public/product/{*slug}、SEO SSR 详情页、/api/public/featured 等仍读 public 的端点）
--     看不到新数据，双存储再次分叉。
--
-- 方案选择: 在发布函数内用集合 SQL 同事务派生，不在 catalog 表上装逐行 AFTER 触发器。
--   WHY: 一次全量发布涉及 4.8 万产品 / 52 万交叉号 / 56 万机型，逐行触发器会让发布超时；
--        发布函数本身是唯一的批量写入口，其余单行写路径（手工创建/覆盖/白名单）已有同事务派生。
--   WHY 不批量写 search_index_pending: 与 ADR #68 口径一致——发布到 catalog 后公开目录搜索
--        直接读 catalog；聚合搜索的 Meili 索引重建仍走运维入口（/api/admin/etl/reindex-all）。
--
-- 口径: 产品投影字段映射与 036 装载 / 065 覆盖 / 064 手工创建一致；覆盖优先级
--       catalog.oem_product_overrides > catalog 导入值（spec_payload / product_name_candidates）> public 既有值。
--       public.products.mr_1 仅写入满足 chk_mr_1_format（^[A-Za-z0-9_-]{1,50}$）的 oem_key，其余置 NULL
--       （生产现存 325 条含 ./" 等字符的锚点即按此口径处理）。
--       public.cross_references / public.machine_applications 按受影响产品重建为 catalog 当前集合。
--       public.products.type 由 catalog.refresh_product_families 同步（覆盖显式 type 优先）。
--
-- 前置: 已执行 035（publish_oem_clean_batch 锚点收敛版）、045/046/061/064/065/066。

BEGIN;

CREATE OR REPLACE FUNCTION catalog.publish_oem_clean_batch(p_batch_id BIGINT)
RETURNS VOID
LANGUAGE plpgsql
AS $$
DECLARE
    v_oem_product_rows BIGINT := 0;
    v_cross_reference_rows BIGINT := 0;
    v_machine_application_rows BIGINT := 0;
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM staging.clean_runs
        WHERE batch_id = p_batch_id AND status = 'completed'
    ) THEN
        RAISE EXCEPTION '批次 % 尚未完成 clean 层，不能发布 OEM 目录', p_batch_id;
    END IF;

    PERFORM pg_advisory_xact_lock(hashtext('catalog.publish_oem_clean_batch'), p_batch_id::INTEGER);

    INSERT INTO catalog.oem_import_runs (batch_id, status, started_at, finished_at, error_message)
    VALUES (p_batch_id, 'running', now(), NULL, NULL)
    ON CONFLICT (batch_id) DO UPDATE
    SET status = 'running', started_at = now(), finished_at = NULL, error_message = NULL;

    WITH anchors AS (
        SELECT catalog.normalize_oem_no1(s.oem_no_1_normalized) AS oem_key,
               MIN(s.oem_no_1_normalized) AS oem_no_1_normalized,
               MIN(s.oem_no_1_display) AS oem_no_1_display
        FROM (
            SELECT oem_no_1_normalized, oem_no_1_display
            FROM staging.product_specs_clean WHERE batch_id = p_batch_id
            UNION ALL
            SELECT oem_no_1_normalized, oem_no_1_display
            FROM staging.oem_numbers_clean WHERE batch_id = p_batch_id
            UNION ALL
            SELECT oem_no_1_normalized,
                   COALESCE(NULLIF(btrim(oem_no_1_raw), ''), oem_no_1_normalized)
            FROM staging.applications_clean
            WHERE batch_id = p_batch_id AND oem_no_1_normalized IS NOT NULL
        ) s
        GROUP BY catalog.normalize_oem_no1(s.oem_no_1_normalized)
    )
    INSERT INTO catalog.oem_products (
        oem_no_1_normalized, oem_no_1_display, product_name_candidates, spec_payload,
        spec_conflict_field_count, source_batch_id, updated_at)
    SELECT
        a.oem_no_1_normalized,
        a.oem_no_1_display,
        COALESCE(s.product_name_candidates, '[]'::jsonb),
        COALESCE(s.spec_payload, '{}'::jsonb),
        COALESCE(s.conflict_field_count, 0),
        p_batch_id,
        now()
    FROM anchors a
    -- WHY 去重: 归一到 oem_key 后，'FS 104' 与 'FS104' 两个 staging 规格行会同时命中
    --          同一锚点，导致 INSERT 提议两行相同 oem_key（ON CONFLICT 不允许二次命中）。
    --          用 DISTINCT ON 每键只取一行（键内取 oem_no_1_normalized 最小者）。
    LEFT JOIN (
        SELECT DISTINCT ON (catalog.normalize_oem_no1(oem_no_1_normalized))
               catalog.normalize_oem_no1(oem_no_1_normalized) AS oem_key,
               product_name_candidates, spec_payload, conflict_field_count
        FROM staging.product_specs_clean
        WHERE batch_id = p_batch_id
        ORDER BY catalog.normalize_oem_no1(oem_no_1_normalized), oem_no_1_normalized
    ) s ON s.oem_key = a.oem_key
    ON CONFLICT (oem_key) DO UPDATE
    SET oem_no_1_normalized = EXCLUDED.oem_no_1_normalized,
        oem_no_1_display = EXCLUDED.oem_no_1_display,
        product_name_candidates = EXCLUDED.product_name_candidates,
        spec_payload = EXCLUDED.spec_payload,
        spec_conflict_field_count = EXCLUDED.spec_conflict_field_count,
        source_batch_id = EXCLUDED.source_batch_id,
        updated_at = now();

    GET DIAGNOSTICS v_oem_product_rows = ROW_COUNT;

    DELETE FROM catalog.oem_cross_references x
    USING catalog.oem_products p
    WHERE x.oem_product_id = p.id AND p.source_batch_id = p_batch_id;

    DELETE FROM catalog.oem_machine_applications a
    USING catalog.oem_products p
    WHERE a.oem_product_id = p.id AND p.source_batch_id = p_batch_id;

    INSERT INTO catalog.oem_cross_references (
        oem_product_id, source_batch_id, product_name_key, product_name_1,
        oem_brand_key, oem_brand, oem_no_3_key, oem_no_3, source_row_nos, merged_source_row_count)
    -- WHY DISTINCT ON: 锚点收敛后，同一 OEM 号的两种写法会挂到同一产品，
    --   其同名交叉号（product/brand/oem3 相同）会撞 uq 约束；每键只保留
    --   merged_source_row_count 最大的一行，避免发布中断。
    SELECT DISTINCT ON (p.id, x.product_name_key, x.oem_brand_key, x.oem_no_3_key)
        p.id, p_batch_id, x.product_name_key, x.product_name_1,
        x.oem_brand_key, x.oem_brand, x.oem_no_3_key, x.oem_no_3,
        x.source_row_nos, x.merged_source_row_count
    FROM staging.oem_numbers_clean x
    JOIN catalog.oem_products p
      ON p.oem_key = catalog.normalize_oem_no1(x.oem_no_1_normalized)
    WHERE x.batch_id = p_batch_id
    ORDER BY p.id, x.product_name_key, x.oem_brand_key, x.oem_no_3_key,
             x.merged_source_row_count DESC, x.oem_no_1_normalized;

    GET DIAGNOSTICS v_cross_reference_rows = ROW_COUNT;

    INSERT INTO catalog.oem_machine_applications (
        oem_product_id, source_batch_id, source_application_id, source_row_no,
        machine_brand, machine_model, product_name_2, product_name_1, model_name,
        engine_brand, engine_type, engine_energy, production_date, power, engine_model,
        row_hash, raw_payload)
    SELECT
        p.id, p_batch_id, a.source_application_id, a.source_row_no,
        a.machine_brand, a.machine_model, a.product_name_2, a.product_name_1, a.model_name,
        a.engine_brand, a.engine_type, a.engine_energy, a.production_date, a.power, a.engine_model,
        a.row_hash, a.raw_payload
    FROM staging.applications_clean a
    JOIN catalog.oem_products p
      ON p.oem_key = catalog.normalize_oem_no1(a.oem_no_1_normalized)
    WHERE a.batch_id = p_batch_id
      AND a.oem_no_1_normalized IS NOT NULL;

    GET DIAGNOSTICS v_machine_application_rows = ROW_COUNT;

    -- ===== ADR #70（阶段 E）：catalog 发布同事务派生 public 兼容投影层 =====
    -- WHY 在此函数内集合式派生而非在 catalog 表上装逐行 AFTER 触发器：
    --   一次全量发布涉及 4.8 万产品 / 52 万交叉号 / 56 万机型，逐行触发器会把单条发布拖到分钟级甚至超时；
    --   集合 SQL 在数秒内完成，且与发布同事务，任一步失败整体回滚，不会出现半写投影。
    --   覆盖优先级：catalog.oem_product_overrides > catalog 导入值 > public 既有值（新数据缺失的列不清空已有投影）。
    --   注意：不向 search_index_pending 批量入队；发布后的 Meili 聚合索引重建仍走运维入口（ADR #68 口径不变）。

    -- E1) 尚未映射的 public 行按规范化 OEM 键补上 catalog_product_id；已存在映射的目录产品不再认领第二行，避免重复行冲突
    UPDATE public.products p
       SET catalog_product_id = cp.id
      FROM catalog.oem_products cp
     WHERE cp.source_batch_id = p_batch_id
       AND p.catalog_product_id IS NULL
       AND catalog.normalize_oem_no1(COALESCE(p.oem_no_normalized, p.oem_no_display)) = cp.oem_key
       AND NOT EXISTS (SELECT 1 FROM public.products p2 WHERE p2.catalog_product_id = cp.id);

    -- E2) 产品投影：已存在行 UPDATE、缺失行 INSERT（同一条语句，CTE 共享投影源）
    WITH src AS (
        SELECT
            cp.id AS catalog_id,
            cp.oem_key,
            cp.oem_no_1_display,
            cp.product_category,
            cp.product_name_candidates,
            cp.spec_payload AS sp,
            COALESCE(o.override_values, '{}'::jsonb) AS ov
        FROM catalog.oem_products cp
        LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id = cp.id
        WHERE cp.source_batch_id = p_batch_id
    ),
    proj AS (
        SELECT
            s.catalog_id,
            s.oem_key,
            s.oem_no_1_display,
            CASE WHEN s.oem_key ~ '^[A-Za-z0-9_-]{1,50}$' THEN s.oem_key ELSE NULL END AS mr_1,
            COALESCE(NULLIF(s.ov->>'productName1', ''), NULLIF(s.product_name_candidates->>0, '')) AS product_name_1,
            NULLIF(s.ov->>'productName2', '') AS product_name_2,
            COALESCE(NULLIF(s.ov->>'type', ''), NULLIF(s.product_category, '')) AS type,
            COALESCE(NULLIF(s.ov->>'remark', ''), NULLIF(s.sp->>'remark', '')) AS remark,
            public.parse_spec_numeric(COALESCE(NULLIF(s.ov->>'d1', ''), NULLIF(s.sp->>'d1', ''))) AS d1_mm,
            COALESCE(NULLIF(s.ov->>'d1', ''), NULLIF(s.sp->>'d1', '')) AS d1_mm_raw,
            public.parse_spec_numeric(COALESCE(NULLIF(s.ov->>'d2', ''), NULLIF(s.sp->>'d2', ''))) AS d2_mm,
            COALESCE(NULLIF(s.ov->>'d2', ''), NULLIF(s.sp->>'d2', '')) AS d2_mm_raw,
            public.parse_spec_numeric(COALESCE(NULLIF(s.ov->>'d3', ''), NULLIF(s.sp->>'d3', ''))) AS d3_mm,
            COALESCE(NULLIF(s.ov->>'d3', ''), NULLIF(s.sp->>'d3', '')) AS d3_mm_raw,
            public.parse_spec_numeric(COALESCE(NULLIF(s.ov->>'d4', ''), NULLIF(s.sp->>'d4', ''))) AS d4_mm,
            COALESCE(NULLIF(s.ov->>'d4', ''), NULLIF(s.sp->>'d4', '')) AS d4_mm_raw,
            public.parse_spec_numeric(COALESCE(NULLIF(s.ov->>'h1', ''), NULLIF(s.sp->>'h1', ''))) AS h1_mm,
            COALESCE(NULLIF(s.ov->>'h1', ''), NULLIF(s.sp->>'h1', '')) AS h1_mm_raw,
            public.parse_spec_numeric(COALESCE(NULLIF(s.ov->>'h2', ''), NULLIF(s.sp->>'h2', ''))) AS h2_mm,
            COALESCE(NULLIF(s.ov->>'h2', ''), NULLIF(s.sp->>'h2', '')) AS h2_mm_raw,
            public.parse_spec_numeric(COALESCE(NULLIF(s.ov->>'h3', ''), NULLIF(s.sp->>'h3', ''))) AS h3_mm,
            COALESCE(NULLIF(s.ov->>'h3', ''), NULLIF(s.sp->>'h3', '')) AS h3_mm_raw,
            public.parse_spec_numeric(COALESCE(NULLIF(s.ov->>'h4', ''), NULLIF(s.sp->>'h4', ''))) AS h4_mm,
            COALESCE(NULLIF(s.ov->>'h4', ''), NULLIF(s.sp->>'h4', '')) AS h4_mm_raw,
            COALESCE(NULLIF(s.ov->>'d7', ''), NULLIF(s.sp->>'d7', ''), NULLIF(s.sp->>'thread', '')) AS d7_thread,
            COALESCE(NULLIF(s.ov->>'d8', ''), NULLIF(s.sp->>'d8', '')) AS d8_thread,
            COALESCE(NULLIF(s.ov->>'media', ''), NULLIF(s.sp->>'media', '')) AS media,
            COALESCE(NULLIF(s.ov->>'mediaModel', ''), NULLIF(s.sp->>'media_model', '')) AS media_model,
            COALESCE(NULLIF(s.ov->>'sealingMaterial', ''), NULLIF(s.sp->>'seal_material', '')) AS sealing_material,
            COALESCE(NULLIF(s.ov->>'efficiency1', ''), NULLIF(s.sp->>'efficiency_1', '')) AS efficiency_1,
            COALESCE(NULLIF(s.ov->>'efficiency2', ''), NULLIF(s.sp->>'efficiency_2', '')) AS efficiency_2,
            COALESCE(NULLIF(s.sp->>'temp_range', ''), NULLIF(s.sp->>'temperature_range', '')) AS temp_range,
            COALESCE(
                public.parse_spec_numeric(NULLIF(s.sp->>'δ_collapse_pressure', '')),
                public.parse_spec_numeric(NULLIF(s.sp->>'collapse_pressure_bar', ''))) AS collapse_pressure_bar,
            COALESCE(NULLIF(s.sp->>'δ_collapse_pressure', ''), NULLIF(s.sp->>'collapse_pressure_bar', '')) AS collapse_pressure_bar_raw,
            public.parse_spec_numeric(NULLIF(s.sp->>'no_bypass_valves', ''))::int AS no_bypass_valves,
            NULLIF(s.sp->>'no_bypass_valves', '') AS no_bypass_valves_raw,
            public.parse_spec_numeric(NULLIF(s.sp->>'no_check_valves', ''))::int AS no_check_valves,
            NULLIF(s.sp->>'no_check_valves', '') AS no_check_valves_raw,
            public.parse_spec_numeric(NULLIF(s.sp->>'bypass_pressure', '')) AS bypass_pressure,
            NULLIF(s.sp->>'bypass_pressure', '') AS bypass_pressure_raw,
            COALESCE(
                public.parse_spec_numeric(NULLIF(s.sp->>'bypass_valve_lr', '')),
                public.parse_spec_numeric(NULLIF(s.sp->>'bypass_valve_setting_lr', ''))) AS bypass_valve_lr,
            COALESCE(NULLIF(s.sp->>'bypass_valve_lr', ''), NULLIF(s.sp->>'bypass_valve_setting_lr', '')) AS bypass_valve_lr_raw,
            COALESCE(
                public.parse_spec_numeric(NULLIF(s.sp->>'bypass_valve_hr', '')),
                public.parse_spec_numeric(NULLIF(s.sp->>'bypass_valve_setting_hr', ''))) AS bypass_valve_hr,
            COALESCE(NULLIF(s.sp->>'bypass_valve_hr', ''), NULLIF(s.sp->>'bypass_valve_setting_hr', '')) AS bypass_valve_hr_raw,
            public.parse_spec_numeric(NULLIF(s.sp->>'qty_per_carton', ''))::int AS qty_per_carton,
            public.parse_spec_numeric(NULLIF(s.sp->>'weight_kgs', '')) AS weight_kgs,
            public.parse_spec_numeric(NULLIF(s.sp->>'carton_length_mm', '')) AS carton_length_mm,
            public.parse_spec_numeric(NULLIF(s.sp->>'carton_width_mm', '')) AS carton_width_mm,
            public.parse_spec_numeric(NULLIF(s.sp->>'carton_height_mm', '')) AS carton_height_mm,
            public.parse_spec_numeric(NULLIF(s.sp->>'master_box_qty', ''))::int AS master_box_qty,
            public.parse_spec_numeric(NULLIF(s.sp->>'master_box_weight_kgs', '')) AS master_box_weight_kgs,
            public.parse_spec_numeric(NULLIF(s.sp->>'master_box_length_mm', '')) AS master_box_length_mm,
            public.parse_spec_numeric(NULLIF(s.sp->>'master_box_width_mm', '')) AS master_box_width_mm,
            public.parse_spec_numeric(NULLIF(s.sp->>'master_box_height_mm', '')) AS master_box_height_mm,
            public.parse_spec_numeric(NULLIF(s.sp->>'volume_per_carton_m3', '')) AS volume_per_carton_m3
        FROM src s
    ),
    upd AS (
        UPDATE public.products p
           SET oem_no_normalized   = pr.oem_key,
               oem_no_display      = pr.oem_no_1_display,
               mr_1                = COALESCE(pr.mr_1, p.mr_1),
               type                = COALESCE(pr.type, p.type, 'others'),
               product_name_1      = COALESCE(pr.product_name_1, p.product_name_1),
               product_name_2      = COALESCE(pr.product_name_2, p.product_name_2),
               remark              = COALESCE(pr.remark, p.remark),
               d1_mm               = COALESCE(pr.d1_mm, p.d1_mm),
               d1_mm_raw           = COALESCE(pr.d1_mm_raw, p.d1_mm_raw),
               d2_mm               = COALESCE(pr.d2_mm, p.d2_mm),
               d2_mm_raw           = COALESCE(pr.d2_mm_raw, p.d2_mm_raw),
               d3_mm               = COALESCE(pr.d3_mm, p.d3_mm),
               d3_mm_raw           = COALESCE(pr.d3_mm_raw, p.d3_mm_raw),
               d4_mm               = COALESCE(pr.d4_mm, p.d4_mm),
               d4_mm_raw           = COALESCE(pr.d4_mm_raw, p.d4_mm_raw),
               h1_mm               = COALESCE(pr.h1_mm, p.h1_mm),
               h1_mm_raw           = COALESCE(pr.h1_mm_raw, p.h1_mm_raw),
               h2_mm               = COALESCE(pr.h2_mm, p.h2_mm),
               h2_mm_raw           = COALESCE(pr.h2_mm_raw, p.h2_mm_raw),
               h3_mm               = COALESCE(pr.h3_mm, p.h3_mm),
               h3_mm_raw           = COALESCE(pr.h3_mm_raw, p.h3_mm_raw),
               h4_mm               = COALESCE(pr.h4_mm, p.h4_mm),
               h4_mm_raw           = COALESCE(pr.h4_mm_raw, p.h4_mm_raw),
               d7_thread           = COALESCE(pr.d7_thread, p.d7_thread),
               d8_thread           = COALESCE(pr.d8_thread, p.d8_thread),
               media               = COALESCE(pr.media, p.media),
               media_model         = COALESCE(pr.media_model, p.media_model),
               sealing_material    = COALESCE(pr.sealing_material, p.sealing_material),
               efficiency_1        = COALESCE(pr.efficiency_1, p.efficiency_1),
               efficiency_2        = COALESCE(pr.efficiency_2, p.efficiency_2),
               temp_range          = COALESCE(pr.temp_range, p.temp_range),
               collapse_pressure_bar     = COALESCE(pr.collapse_pressure_bar, p.collapse_pressure_bar),
               collapse_pressure_bar_raw = COALESCE(pr.collapse_pressure_bar_raw, p.collapse_pressure_bar_raw),
               no_bypass_valves    = COALESCE(pr.no_bypass_valves, p.no_bypass_valves),
               no_bypass_valves_raw = COALESCE(pr.no_bypass_valves_raw, p.no_bypass_valves_raw),
               no_check_valves     = COALESCE(pr.no_check_valves, p.no_check_valves),
               no_check_valves_raw = COALESCE(pr.no_check_valves_raw, p.no_check_valves_raw),
               bypass_pressure     = COALESCE(pr.bypass_pressure, p.bypass_pressure),
               bypass_pressure_raw = COALESCE(pr.bypass_pressure_raw, p.bypass_pressure_raw),
               bypass_valve_lr     = COALESCE(pr.bypass_valve_lr, p.bypass_valve_lr),
               bypass_valve_lr_raw = COALESCE(pr.bypass_valve_lr_raw, p.bypass_valve_lr_raw),
               bypass_valve_hr     = COALESCE(pr.bypass_valve_hr, p.bypass_valve_hr),
               bypass_valve_hr_raw = COALESCE(pr.bypass_valve_hr_raw, p.bypass_valve_hr_raw),
               qty_per_carton      = COALESCE(pr.qty_per_carton, p.qty_per_carton),
               weight_kgs          = COALESCE(pr.weight_kgs, p.weight_kgs),
               carton_length_mm    = COALESCE(pr.carton_length_mm, p.carton_length_mm),
               carton_width_mm     = COALESCE(pr.carton_width_mm, p.carton_width_mm),
               carton_height_mm    = COALESCE(pr.carton_height_mm, p.carton_height_mm),
               master_box_qty      = COALESCE(pr.master_box_qty, p.master_box_qty),
               master_box_weight_kgs = COALESCE(pr.master_box_weight_kgs, p.master_box_weight_kgs),
               master_box_length_mm = COALESCE(pr.master_box_length_mm, p.master_box_length_mm),
               master_box_width_mm = COALESCE(pr.master_box_width_mm, p.master_box_width_mm),
               master_box_height_mm = COALESCE(pr.master_box_height_mm, p.master_box_height_mm),
               volume_per_carton_m3 = COALESCE(pr.volume_per_carton_m3, p.volume_per_carton_m3),
               updated_at          = (now() AT TIME ZONE 'UTC')
          FROM proj pr
         WHERE p.catalog_product_id = pr.catalog_id
        RETURNING p.id
    )
    INSERT INTO public.products (
        catalog_product_id, oem_no_normalized, oem_no_display, mr_1, type,
        product_name_1, product_name_2, remark,
        d1_mm, d1_mm_raw, d2_mm, d2_mm_raw, d3_mm, d3_mm_raw, d4_mm, d4_mm_raw,
        h1_mm, h1_mm_raw, h2_mm, h2_mm_raw, h3_mm, h3_mm_raw, h4_mm, h4_mm_raw,
        d7_thread, d8_thread, media, media_model, sealing_material, efficiency_1, efficiency_2, temp_range,
        collapse_pressure_bar, collapse_pressure_bar_raw,
        no_bypass_valves, no_bypass_valves_raw, no_check_valves, no_check_valves_raw,
        bypass_pressure, bypass_pressure_raw, bypass_valve_lr, bypass_valve_lr_raw, bypass_valve_hr, bypass_valve_hr_raw,
        qty_per_carton, weight_kgs, carton_length_mm, carton_width_mm, carton_height_mm,
        master_box_qty, master_box_weight_kgs, master_box_length_mm, master_box_width_mm, master_box_height_mm,
        volume_per_carton_m3,
        created_at, updated_at)
    SELECT
        pr.catalog_id, pr.oem_key, pr.oem_no_1_display, pr.mr_1, COALESCE(pr.type, 'others'),
        pr.product_name_1, pr.product_name_2, pr.remark,
        pr.d1_mm, pr.d1_mm_raw, pr.d2_mm, pr.d2_mm_raw, pr.d3_mm, pr.d3_mm_raw, pr.d4_mm, pr.d4_mm_raw,
        pr.h1_mm, pr.h1_mm_raw, pr.h2_mm, pr.h2_mm_raw, pr.h3_mm, pr.h3_mm_raw, pr.h4_mm, pr.h4_mm_raw,
        pr.d7_thread, pr.d8_thread, pr.media, pr.media_model, pr.sealing_material, pr.efficiency_1, pr.efficiency_2, pr.temp_range,
        pr.collapse_pressure_bar, pr.collapse_pressure_bar_raw,
        pr.no_bypass_valves, pr.no_bypass_valves_raw, pr.no_check_valves, pr.no_check_valves_raw,
        pr.bypass_pressure, pr.bypass_pressure_raw, pr.bypass_valve_lr, pr.bypass_valve_lr_raw, pr.bypass_valve_hr, pr.bypass_valve_hr_raw,
        pr.qty_per_carton, pr.weight_kgs, pr.carton_length_mm, pr.carton_width_mm, pr.carton_height_mm,
        pr.master_box_qty, pr.master_box_weight_kgs, pr.master_box_length_mm, pr.master_box_width_mm, pr.master_box_height_mm,
        pr.volume_per_carton_m3,
        (now() AT TIME ZONE 'UTC'), (now() AT TIME ZONE 'UTC')
    FROM proj pr
    WHERE NOT EXISTS (SELECT 1 FROM public.products p WHERE p.catalog_product_id = pr.catalog_id)
      AND NOT EXISTS (
          SELECT 1 FROM public.products p
           WHERE p.catalog_product_id IS NULL
             AND catalog.normalize_oem_no1(COALESCE(p.oem_no_normalized, p.oem_no_display)) = pr.oem_key);

    -- E3) 交叉号投影重建：受影响目录产品在 public 的旧投影删除后按 catalog 当前集重新派生
    --     管理字段（排序/白名单/发布状态）取 catalog.oem_cross_reference_admin 当前值（发布重建后默认值）。
    DELETE FROM public.cross_references cr
     USING public.products p
     WHERE cr.product_id = p.id
       AND p.catalog_product_id IN (SELECT id FROM catalog.oem_products WHERE source_batch_id = p_batch_id);

    INSERT INTO public.cross_references
        (product_id, product_name_1, oem_brand, oem_no_3, oem_2, sort_order,
         is_published, is_discontinued, machine_type, is_whitelisted, catalog_xref_id, created_at)
    SELECT
        p.id,
        COALESCE(NULLIF(x.product_name_1, ''), NULLIF(p.product_name_1, '')),
        COALESCE(NULLIF(btrim(x.oem_brand), ''), x.oem_brand_key),
        COALESCE(NULLIF(btrim(x.oem_no_3), ''), x.oem_no_3_key),
        a.oem_2,
        COALESCE(a.sort_order, 0),
        COALESCE(a.is_published, true),
        COALESCE(a.is_discontinued, false),
        COALESCE(a.machine_type, 'others'),
        COALESCE(a.is_whitelisted, false),
        x.id,
        (now() AT TIME ZONE 'UTC')
    FROM catalog.oem_cross_references x
    JOIN catalog.oem_products cp ON cp.id = x.oem_product_id
    JOIN public.products p ON p.catalog_product_id = cp.id
    LEFT JOIN catalog.oem_cross_reference_admin a ON a.catalog_xref_id = x.id
    WHERE cp.source_batch_id = p_batch_id;

    -- E4) 机型适配投影重建：与 036 装载口径一致（is_ongoing=false / is_discontinued=false / machine_category='others'）
    DELETE FROM public.machine_applications ma
     USING public.products p
     WHERE ma.product_id = p.id
       AND p.catalog_product_id IN (SELECT id FROM catalog.oem_products WHERE source_batch_id = p_batch_id);

    INSERT INTO public.machine_applications
        (product_id, machine_brand, machine_model, model_name,
         engine_brand, engine_type, engine_energy, power, engine_model,
         is_ongoing, is_discontinued, machine_category, created_at)
    SELECT
        p.id,
        a.machine_brand, a.machine_model, a.model_name,
        a.engine_brand, a.engine_type, a.engine_energy, a.power, a.engine_model,
        false, false, 'others', a.created_at AT TIME ZONE 'UTC'
    FROM catalog.oem_machine_applications a
    JOIN catalog.oem_products cp ON cp.id = a.oem_product_id
    JOIN public.products p ON p.catalog_product_id = cp.id
    WHERE cp.source_batch_id = p_batch_id;

    UPDATE catalog.oem_import_runs
    SET status = 'completed',
        oem_product_rows = v_oem_product_rows,
        cross_reference_rows = v_cross_reference_rows,
        machine_application_rows = v_machine_application_rows,
        finished_at = now()
    WHERE batch_id = p_batch_id;
EXCEPTION WHEN OTHERS THEN
    UPDATE catalog.oem_import_runs
    SET status = 'failed', error_message = SQLERRM, finished_at = now()
    WHERE batch_id = p_batch_id;
    RAISE;
END;
$$;

CREATE OR REPLACE FUNCTION catalog.refresh_product_families()
RETURNS bigint
LANGUAGE plpgsql
AS $fn$
DECLARE
    v_changed bigint := 0;
BEGIN
    WITH names AS (
        SELECT p.id AS pid, lower(btrim(v)) AS nm
          FROM catalog.oem_products p
          CROSS JOIN LATERAL jsonb_array_elements_text(p.product_name_candidates) v
        UNION ALL
        SELECT c.oem_product_id, lower(btrim(c.product_name_1))
          FROM catalog.oem_cross_references c
         WHERE c.product_name_1 IS NOT NULL
           AND btrim(c.product_name_1) <> ''
        -- 后台覆盖的产品名 (061): 改名是补录类型最快的手段, 必须参与派生
        UNION ALL
        SELECT o.oem_product_id, lower(btrim(o.override_values ->> 'productName1'))
          FROM catalog.oem_product_overrides o
         WHERE btrim(coalesce(o.override_values ->> 'productName1', '')) <> ''
    ),
    distinct_nm AS (
        SELECT DISTINCT nm FROM names
    ),
    -- WHY NULLIF(...,'others'): "filter"/"complete filter" 在名称表里被显式裁决为
    --   others (名称本身不含品类信息)。以 'others' 返回会短路前缀共识兜底。
    nm_family AS (
        SELECT d.nm,
               COALESCE(NULLIF(t.family, 'others'),
                        NULLIF(catalog.product_family_of(d.nm), 'others')) AS family,
               CASE WHEN t.family IS NOT NULL AND t.family <> 'others' THEN 'name_table'
                    WHEN catalog.product_family_of(d.nm) <> 'others' THEN 'regex'
               END AS src
          FROM distinct_nm d
          LEFT JOIN catalog.product_name_family t ON t.name = d.nm
    ),
    fam AS (
        SELECT n.pid, f.family, f.src,
               CASE f.family
                 WHEN 'hydraulic' THEN 1 WHEN 'air'  THEN 2 WHEN 'cabin'    THEN 3
                 WHEN 'fuel'      THEN 4 WHEN 'oil'  THEN 5 WHEN 'separator' THEN 6
                 WHEN 'breather'  THEN 7 WHEN 'process' THEN 8 WHEN 'accessory' THEN 9
                 ELSE 10
               END AS rk
          FROM names n
          JOIN nm_family f ON f.nm = n.nm
         WHERE f.family IS NOT NULL
    ),
    pick AS (
        SELECT DISTINCT ON (pid) pid, family, src
          FROM fam
         ORDER BY pid, rk
    ),
    pfx_base AS (
        SELECT catalog.oem_prefix_of(oem_no_1_display) AS pfx,
               product_category AS cat,
               count(*) AS n
          FROM catalog.oem_products
         WHERE product_category <> 'others'
           AND product_family_source IS DISTINCT FROM 'prefix'
           AND oem_no_1_display ~ '^[A-Z]{1,3} ?[0-9]'
         GROUP BY 1, 2
    ),
    pfx_ranked AS (
        SELECT pfx, cat,
               sum(n) OVER (PARTITION BY pfx) AS sample,
               round(100.0 * n / sum(n) OVER (PARTITION BY pfx), 1) AS dom_pct,
               row_number() OVER (PARTITION BY pfx ORDER BY n DESC, cat) AS rk2
          FROM pfx_base
    ),
    pfx_ok AS (
        SELECT pfx, cat AS dominant
          FROM pfx_ranked
         WHERE rk2 = 1 AND dom_pct >= 90 AND sample >= 30
    ),
    final AS (
        SELECT p.id AS pid,
               COALESCE(pk.family, po.dominant, 'others') AS cat,
               COALESCE(pk.src,
                        CASE WHEN po.dominant IS NOT NULL THEN 'prefix' END,
                        'unclassified') AS src,
               p.product_name_candidates AS names
          FROM catalog.oem_products p
          LEFT JOIN pick     pk ON pk.pid = p.id
          LEFT JOIN pfx_ok   po ON po.pfx = catalog.oem_prefix_of(p.oem_no_1_display)
    ),
    final2 AS (
        SELECT pid, cat, src,
               CASE WHEN cat = 'others' THEN catalog.unclassified_reason_of(names) END AS reason
          FROM final
    ),
    upd AS (
        UPDATE catalog.oem_products p
           SET product_category      = f.cat,
               product_family_source = f.src,
               unclassified_reason   = f.reason
          FROM final2 f
         WHERE p.id = f.pid
           AND (p.product_category      IS DISTINCT FROM f.cat
             OR p.product_family_source IS DISTINCT FROM f.src
             OR p.unclassified_reason   IS DISTINCT FROM f.reason)
        RETURNING 1
    )
    SELECT count(*) INTO v_changed FROM upd;

    -- ADR #70（阶段 E）：分类派生结果同事务同步到 public 投影的 type（显式 type 覆盖优先，只在值变化时更新）
    UPDATE public.products lp
       SET type = COALESCE(NULLIF(o.override_values->>'type', ''), cp.product_category, lp.type, 'others'),
           updated_at = (now() AT TIME ZONE 'UTC')
      FROM catalog.oem_products cp
      LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id = cp.id
     WHERE lp.catalog_product_id = cp.id
       AND lp.type IS DISTINCT FROM COALESCE(NULLIF(o.override_values->>'type', ''), cp.product_category, lp.type, 'others');

    RETURN v_changed;
END;
$fn$;

COMMENT ON FUNCTION catalog.publish_oem_clean_batch(bigint) IS
    'OEM 目录发布（ADR #70 版）：按 catalog.normalize_oem_no1() 收敛锚点，冲突目标为 oem_key；'
    '发布成功后同事务将本次批次涉及的目录产品派生到 public 投影层（products / cross_references / machine_applications）。';

COMMENT ON FUNCTION catalog.refresh_product_families() IS
    '按 名称表 → 正则 → OEM 前缀家族共识 三级派生产品族, 并给未归类产品写诊断原因 (060)；ADR #70 起同事务把分类同步到 public.products.type。运行时调用方: ETL 发布完成 (OemCatalogPublishService) 与后台 POST /api/admin/dict/types/refresh-families (061)。输入包含后台覆盖的产品名 (oem_product_overrides.override_values->>productName1)。';

COMMIT;
