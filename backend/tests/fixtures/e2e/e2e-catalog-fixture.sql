-- 独立浏览器 E2E 的最小目录样本；不代表正式导入数据。
-- WHY: 搜索覆盖 OEM NO 1 新目录；旧 /product 链接兼容仍走 legacy products 表。
-- 与 PG 集成测试库分离，且本脚本幂等，重复启动隔离栈不会产生重复样本。
DO $$
DECLARE
    fixture_batch_id BIGINT;
    catalog_product_id BIGINT;
    legacy_product_id BIGINT;
    second_catalog_product_id BIGINT;
BEGIN
    SELECT id INTO fixture_batch_id
    FROM staging.import_batches
    WHERE specs_file_name = 'sakurafilter-e2e-fixture'
    ORDER BY id
    LIMIT 1;

    IF fixture_batch_id IS NULL THEN
        INSERT INTO staging.import_batches (status, specs_file_name, finished_at)
        VALUES ('completed', 'sakurafilter-e2e-fixture', now())
        RETURNING id INTO fixture_batch_id;
    END IF;

    INSERT INTO catalog.oem_products (
        oem_no_1_normalized, oem_no_1_display, product_name_candidates,
        spec_payload, source_batch_id
    ) VALUES (
        'SH56212', 'SH56212', '["Oil Filter"]'::jsonb,
        '{"d1":"100","h1":"120"}'::jsonb, fixture_batch_id
    )
    ON CONFLICT (oem_no_1_normalized) DO UPDATE
    SET oem_no_1_display = EXCLUDED.oem_no_1_display,
        product_name_candidates = EXCLUDED.product_name_candidates,
        spec_payload = EXCLUDED.spec_payload,
        source_batch_id = EXCLUDED.source_batch_id,
        updated_at = now()
    RETURNING id INTO catalog_product_id;

    INSERT INTO catalog.oem_cross_references (
        oem_product_id, source_batch_id, product_name_key, product_name_1,
        oem_brand_key, oem_brand, oem_no_3_key, oem_no_3,
        source_row_nos, merged_source_row_count
    ) VALUES (
        catalog_product_id, fixture_batch_id, 'oil filter', 'Oil Filter',
        'bosch', 'BOSCH', '4448401', '4448401', ARRAY[1], 1
    )
    ON CONFLICT (oem_product_id, product_name_key, oem_brand_key, oem_no_3_key) DO NOTHING;

    SELECT id INTO legacy_product_id
    FROM public.products
    WHERE oem_no_display = 'SH56212'
    ORDER BY id
    LIMIT 1;

    IF legacy_product_id IS NULL THEN
        INSERT INTO public.products (
            oem_no_normalized, oem_no_display, type, product_name_1, mr_1,
            is_published, created_at, updated_at
        ) VALUES (
            'SH56212', 'SH56212', 'oil', 'Oil Filter', NULL,
            true, now(), now()
        )
        RETURNING id INTO legacy_product_id;
    ELSE
        UPDATE public.products
        SET oem_no_normalized = 'SH56212', type = 'oil', product_name_1 = 'Oil Filter',
            mr_1 = NULL, is_published = true, is_discontinued = false, updated_at = now()
        WHERE id = legacy_product_id;
    END IF;

    INSERT INTO catalog.oem_products (
        oem_no_1_normalized, oem_no_1_display, product_name_candidates,
        spec_payload, source_batch_id
    ) VALUES (
        'E2ESECOND01', 'E2E-SECOND-01', '["Fuel Filter"]'::jsonb,
        '{"d1":"90","h1":"110"}'::jsonb, fixture_batch_id
    )
    ON CONFLICT (oem_no_1_normalized) DO UPDATE
    SET oem_no_1_display = EXCLUDED.oem_no_1_display,
        product_name_candidates = EXCLUDED.product_name_candidates,
        spec_payload = EXCLUDED.spec_payload,
        source_batch_id = EXCLUDED.source_batch_id,
        updated_at = now()
    RETURNING id INTO second_catalog_product_id;

    INSERT INTO catalog.oem_cross_references (
        oem_product_id, source_batch_id, product_name_key, product_name_1,
        oem_brand_key, oem_brand, oem_no_3_key, oem_no_3,
        source_row_nos, merged_source_row_count
    ) VALUES (
        second_catalog_product_id, fixture_batch_id, 'fuel filter', 'Fuel Filter',
        'bosch', 'BOSCH', '4448402', '4448402', ARRAY[2], 1
    )
    ON CONFLICT (oem_product_id, product_name_key, oem_brand_key, oem_no_3_key) DO NOTHING;

    IF NOT EXISTS (SELECT 1 FROM public.products WHERE oem_no_display = 'E2E-SECOND-01') THEN
        INSERT INTO public.products (
            oem_no_normalized, oem_no_display, type, product_name_1, mr_1,
            is_published, created_at, updated_at
        ) VALUES (
            'E2ESECOND01', 'E2E-SECOND-01', 'fuel', 'Fuel Filter', NULL,
            true, now(), now()
        );
    END IF;
END;
$$;
