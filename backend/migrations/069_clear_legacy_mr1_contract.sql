-- idempotent 可重跑: 069 客户 MR.1 数据契约收口（legacy products.mr_1 恒 NULL）
-- WHY: 客户已确认真实 MR.1 尚未设计、字段必须为空。历史上 036 为兼容旧 Meili/代码路径
--      把 catalog.oem_products.oem_key 写进 public.products.mr_1（037 又净化 325 行），
--      067 发布投影与 068 覆盖同步至今仍持续把 OEM 锚点键写回该列，违背客户契约。
--      真实 MR.1 的唯一载体是 catalog.oem_mr1_mappings（当前 0 行，待客户定稿后按 OEM 维护）。
--
-- 本迁移做三件事（全部幂等）:
--   1) 重定义 catalog.publish_oem_clean_batch: 投影到 public.products 时 mr_1 恒 NULL
--   2) 重定义 catalog.apply_oem_product_override: 定位 legacy 行只用 catalog_product_id /
--      oem_no_normalized，pending payload 的 mr1 恒 NULL，不再把 OEM 键当 MR.1
--   3) 清空存量 public.products.mr_1（保留列/约束/部分唯一索引，供未来客户 MR.1 启用）

DO $$
DECLARE
    v_def TEXT;
    v_old TEXT;
    v_new TEXT;
BEGIN
    -- 1. catalog.publish_oem_clean_batch
    v_def := pg_get_functiondef('catalog.publish_oem_clean_batch(bigint)'::regprocedure);

    v_old := $q$CASE WHEN s.oem_key ~ '^[A-Za-z0-9_-]{1,50}$' THEN s.oem_key ELSE NULL END AS mr_1,$q$;
    v_new := $q$NULL::varchar(50) AS mr_1,$q$;
    IF position(v_old IN v_def) > 0 THEN
        v_def := replace(v_def, v_old, v_new);
    ELSIF position(v_new IN v_def) = 0 THEN
        RAISE EXCEPTION '069: publish_oem_clean_batch 预期 mr_1 投影片段未找到，中止以免漏改';
    END IF;

    v_old := $q$mr_1                = COALESCE(pr.mr_1, p.mr_1),$q$;
    v_new := $q$mr_1                = NULL,$q$;
    IF position(v_old IN v_def) > 0 THEN
        v_def := replace(v_def, v_old, v_new);
    ELSIF position(v_new IN v_def) = 0 THEN
        RAISE EXCEPTION '069: publish_oem_clean_batch 预期 mr_1 更新片段未找到，中止以免漏改';
    END IF;

    v_old := $q$pr.catalog_id, pr.oem_key, pr.oem_no_1_display, pr.mr_1, COALESCE(pr.type, 'others'),$q$;
    v_new := $q$pr.catalog_id, pr.oem_key, pr.oem_no_1_display, NULL::varchar(50), COALESCE(pr.type, 'others'),$q$;
    IF position(v_old IN v_def) > 0 THEN
        v_def := replace(v_def, v_old, v_new);
    ELSIF position(v_new IN v_def) = 0 THEN
        RAISE EXCEPTION '069: publish_oem_clean_batch 预期 mr_1 插入片段未找到，中止以免漏改';
    END IF;

    EXECUTE v_def;

    -- 2. catalog.apply_oem_product_override
    v_def := pg_get_functiondef(
        'catalog.apply_oem_product_override(TEXT, JSONB, TEXT, TEXT, TEXT)'::regprocedure);

    v_old := $q$         WHERE p2.catalog_product_id = v_product_id
            OR p2.mr_1 = v_oem_key
            OR (p2.mr_1 IS NULL AND catalog.normalize_oem_no1(COALESCE(p2.oem_no_normalized, p2.oem_no_display)) = v_oem_key)
         ORDER BY CASE WHEN p2.catalog_product_id = v_product_id THEN 0
                       WHEN p2.mr_1 = v_oem_key THEN 1 ELSE 2 END, p2.id$q$;
    v_new := $q$         WHERE p2.catalog_product_id = v_product_id
            OR catalog.normalize_oem_no1(COALESCE(p2.oem_no_normalized, p2.oem_no_display)) = v_oem_key
         ORDER BY CASE WHEN p2.catalog_product_id = v_product_id THEN 0 ELSE 1 END, p2.id$q$;
    IF position(v_old IN v_def) > 0 THEN
        v_def := replace(v_def, v_old, v_new);
    ELSIF position(v_new IN v_def) = 0 THEN
        RAISE EXCEPTION '069: apply_oem_product_override 预期定位片段未找到，中止以免漏改';
    END IF;

    v_old := $q$'mr1', v_oem_key, 'trigger', 'catalog_override'$q$;
    v_new := $q$'oem_no_1', v_oem_key, 'trigger', 'catalog_override'$q$;
    IF position(v_old IN v_def) > 0 THEN
        v_def := replace(v_def, v_old, v_new);
    ELSIF position($q$'mr1', NULL, 'trigger', 'catalog_override'$q$ IN v_def) > 0 THEN
        -- 兼容已应用过 069 初版的库（初版曾把 mr1 置 NULL），幂等收敛到 oem_no_1
        v_def := replace(v_def, $q$'mr1', NULL, 'trigger', 'catalog_override'$q$, v_new);
    ELSIF position(v_new IN v_def) = 0 THEN
        RAISE EXCEPTION '069: apply_oem_product_override 预期 pending payload 片段未找到，中止以免漏改';
    END IF;

    EXECUTE v_def;
END $$;

-- 3. 清空存量占位值
UPDATE public.products SET mr_1 = NULL WHERE mr_1 IS NOT NULL;
