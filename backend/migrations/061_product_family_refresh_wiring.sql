-- ============================================================
-- 061 让产品族派生真正跑起来: 接上导入触发 + 后台重跑入口 — idempotent 可重跑。
--
-- 为什么还需要这一条
-- ----------------
-- 057~060 都是"在迁移里 SELECT refresh_product_families() 跑一次"。也就是说派生
-- 函数只在发版时被调用过 —— 生产库里 grep 不到任何运行时调用方:
--   - ETL 发布 (catalog.publish_oem_clean_batch) 完成后不派生 → 新导入的产品
--     一律停在 product_category 默认值 'others', 而且要等到下一次发版才被归类;
--   - 后台把产品名改对 (oem_product_overrides.override_values->>'productName1')
--     之后也没有任何东西重跑派生 → 名字改了、分类不变。
-- 060 把待裁决清单做成了"可按行补录"的可执行队列, 但如果补录完没有触发点,
-- 这个队列就永远只能靠发版收敛。本迁移补的就是这个触发点。
--
-- 本迁移做两件事
-- --------------
-- 1) 派生输入增加"后台覆盖的产品名": 覆盖名参与名称→族推导, 优先级与基础名相同
--    (通过原有的 rk 归一; 覆盖名与基础名冲突时仍按同一套族优先级裁决)。
--    WHY 需要: 后台改名是最快的补录手段 (38 条不必等下一次 Excel 重导)。
-- 2) 函数注释写明两个运行时调用方 (ETL 发布 / 后台重跑端点), 防止再出现
--    "有函数无人调用"的空转状态。
-- ============================================================

BEGIN;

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

    RETURN v_changed;
END;
$fn$;

COMMENT ON FUNCTION catalog.refresh_product_families() IS
    '按 名称表 → 正则 → OEM 前缀家族共识 三级派生产品族, 并给未归类产品写诊断原因 (060)。运行时调用方: ETL 发布完成 (OemCatalogPublishService) 与后台 POST /api/admin/dict/types/refresh-families (061)。输入包含后台覆盖的产品名 (oem_product_overrides.override_values->>productName1)。';

-- 自检: 函数必须能跑通且不产生越界状态
DO $$
DECLARE
    v_others   bigint;
    v_unreason bigint;
    v_bad      bigint;
    v_changed  bigint;
BEGIN
    SELECT catalog.refresh_product_families() INTO v_changed;

    SELECT count(*) INTO v_others   FROM catalog.oem_products WHERE product_category = 'others';
    SELECT count(*) INTO v_unreason FROM catalog.oem_products
     WHERE product_category = 'others' AND unclassified_reason IS NULL;
    SELECT count(*) INTO v_bad      FROM catalog.oem_products
     WHERE product_category <> 'others' AND unclassified_reason IS NOT NULL;

    IF v_unreason > 0 THEN
        RAISE EXCEPTION '061 失败: % 条 others 缺 unclassified_reason', v_unreason;
    END IF;
    IF v_bad > 0 THEN
        RAISE EXCEPTION '061 失败: % 条已归类产品残留 unclassified_reason', v_bad;
    END IF;

    RAISE NOTICE '061 完成: changed=% others=% (诊断完整)', v_changed, v_others;
END
$$;

COMMIT;
