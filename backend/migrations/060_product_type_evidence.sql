-- ============================================================
-- 060 产品类型证据缺口: 给「待裁决」加诊断, 并让它可追溯到源表行 — idempotent 可重跑。
--
-- 为什么需要本迁移
-- ----------------
-- 059 把 others 压到 38 条后, 留下的结论是「32 条是竞品自有编号混入源表」。
-- 该结论**不成立** —— 本迁移落地前对三份源文件和生产库做了交叉验证:
--
--   [反证 1] 自引用交叉引用不是噪音标志
--     「产品号 == 自己 xref 里的竞品号」的产品全库 443 条 (无规格) + 5 条 (有规格)。
--     这 448 条里只有 12 条是 others, 其余名称是 Complete Hydraulic Filter /
--     Liquid Filter / Air Filter / Gasket / Accessory —— 完全可归类。
--     即 HIFI 用竞品号做自有目录号是常态做法, 不能据此判定"号是别人的"。
--
--   [反证 2] 无 HIFI 品牌也不是噪音标志
--     48,733 个产品里 39,767 个 (81.6%) 的交叉引用里没有任何 HIFI 品牌,
--     它们绝大多数归类正常 —— 目录本来就是"一个号 + 若干竞品等价号"的结构。
--
--   [真正的共性] 38 条的一致特征是**类型证据为零**:
--     名称只有 "Filter" (4) / "Complete Filter" (27) / "Main filter" (1) / 空 (6);
--     规格 38/38 缺失; 机型适配 37/38 为零; 所属前缀不具备家族共识。
--     语料里根本没有能推出品类的证据 —— 此时唯一诚实的归属就是 others。
--
--   所以这不是"源数据混进了别人的号", 而是**源表的类型列对这批号是空的**。
--   对应的根治动作是"补类型", 不是"删记录"。
--
-- 本迁移做四件事
-- --------------
-- 1) 新增 catalog.oem_products.unclassified_reason, 把"为什么没归类"写成可枚举的
--    诊断值 (只有两个, 都直接对应一种补录动作):
--      name_missing  三源皆无名称        → 需补产品名 (顺带品类)
--      name_generic  有名称但不含品类词  → 需把名称改成具体品类 (如 Air Filter)
-- 2) 重定义 refresh_product_families(), 每次派生时同步写入/清除该原因
--    (归上类了就置 NULL, 避免陈旧原因残留)。
-- 3) 重定义 catalog.unclassified_products: 增加原因、品牌列表、**源表行号**。
--    行号来自 xref 的 source_row_nos, 业务方可直接打开 OEM NUMBER0827.xlsx 定位该行补录。
-- 4) 新增 catalog.unclassified_summary: 按原因看缺口规模。
-- ============================================================

BEGIN;

-- ------------------------------------------------------------
-- 1. 诊断列 + 取值约束
-- ------------------------------------------------------------
ALTER TABLE catalog.oem_products
    ADD COLUMN IF NOT EXISTS unclassified_reason text;

COMMENT ON COLUMN catalog.oem_products.unclassified_reason IS
    '仅当 product_category=''others'' 时有值: name_missing(三源皆无名称) / name_generic(名称不含品类词 → 需改成具体品类)。归上类后置 NULL。';

-- 取值白名单: 防止以后有人随手写自由文本, 让"可枚举"退化
DO $$
BEGIN
    IF NOT EXISTS (
        SELECT 1 FROM pg_constraint
         WHERE conrelid = 'catalog.oem_products'::regclass
           AND conname  = 'chk_oem_products_unclassified_reason'
    ) THEN
        ALTER TABLE catalog.oem_products
            ADD CONSTRAINT chk_oem_products_unclassified_reason
            CHECK (unclassified_reason IS NULL
                OR unclassified_reason IN ('name_missing', 'name_generic'));
    END IF;
END
$$;

-- ------------------------------------------------------------
-- 2. 原因判定: 只回答"缺的是名称还是具体品类", 不做任何猜测
--    WHY 用 jsonb 入参: 与 product_name_candidates 同类型, 免去数组转换;
--       '[]' 与 ["", " "] 都算无名称。
-- ------------------------------------------------------------
CREATE OR REPLACE FUNCTION catalog.unclassified_reason_of(p_names jsonb)
RETURNS text
LANGUAGE sql
IMMUTABLE
AS $$
    SELECT CASE
             WHEN NOT EXISTS (
                    SELECT 1 FROM jsonb_array_elements_text(coalesce(p_names, '[]'::jsonb)) v
                     WHERE btrim(v) <> ''
                  ) THEN 'name_missing'
             ELSE 'name_generic'
           END
$$;

COMMENT ON FUNCTION catalog.unclassified_reason_of(jsonb) IS
    '待裁决产品的缺失维度: name_missing(三源皆无名称) / name_generic(有名称但不含品类词)。';

-- ------------------------------------------------------------
-- 3. 重定义派生函数: 三级链路不变, 只补"原因"的写入与清除
--    与 059 的差异仅在两处 (final 带出名称 / 多写一列 + WHERE 带上该列),
--    派生的优先级、前缀共识阈值、NULLIF(others) 短路修复全部原样保留。
-- ------------------------------------------------------------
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
    ),
    distinct_nm AS (
        SELECT DISTINCT nm FROM names
    ),
    -- WHY NULLIF(...,'others'): "filter"/"complete filter" 在名称表里被显式裁决为
    --   others (名称本身不含品类信息)。以 'others' 返回会短路前缀共识兜底 ——
    --   这正是 059 试跑时 6 条 SH 53xxx 未被救回的原因。others 在名称层 = 无结论。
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
    -- 前缀家族共识: 样本只用名称/正则已建立的产品, 排除 prefix 来源避免自我强化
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
    '按 名称表 → 正则 → OEM 前缀家族共识 三级派生产品族, 并给未归类产品写诊断原因 (060)。';

-- ------------------------------------------------------------
-- 4. 待裁决视图: 加原因 / 品牌 / 源表行号
--    源表行号 = 该产品在 OEM NUMBER0827.xlsx 中的行, 业务方据此直接定位补录,
--    不必再从 48,733 条里反向找。
-- ------------------------------------------------------------
DROP VIEW IF EXISTS catalog.unclassified_products;

CREATE VIEW catalog.unclassified_products AS
SELECT p.id,
       p.oem_no_1_display                                        AS oem_no,
       p.product_name_candidates ->> 0                            AS product_name,
       p.unclassified_reason                                      AS unclassified_reason,
       (SELECT count(*) FROM catalog.oem_cross_references c
         WHERE c.oem_product_id = p.id)                            AS xref_rows,
       (SELECT count(DISTINCT c.oem_brand) FROM catalog.oem_cross_references c
         WHERE c.oem_product_id = p.id)                             AS brand_count,
       (SELECT string_agg(DISTINCT c.oem_brand, ', ' ORDER BY c.oem_brand)
          FROM catalog.oem_cross_references c
         WHERE c.oem_product_id = p.id)                              AS brands,
       (SELECT count(*) FROM catalog.oem_machine_applications a
         WHERE a.oem_product_id = p.id)                              AS app_rows,
       p.spec_payload = '{}'::jsonb                                  AS spec_missing,
       (SELECT min(n) FROM catalog.oem_cross_references c
          CROSS JOIN LATERAL unnest(c.source_row_nos) n
         WHERE c.oem_product_id = p.id)                               AS source_row
  FROM catalog.oem_products p
 WHERE p.product_category = 'others'
 ORDER BY p.oem_no_1_display;

COMMENT ON VIEW catalog.unclassified_products IS
    '待裁决队列 (product_category=others): 带缺失原因、品牌、源表行号, 供后台与数据补录使用 (060)。';

-- ------------------------------------------------------------
-- 5. 缺口规模视图: 按原因汇总, 让人一眼看出"要补 32 条名称 / 6 条整条"
-- ------------------------------------------------------------
DROP VIEW IF EXISTS catalog.unclassified_summary;

CREATE VIEW catalog.unclassified_summary AS
SELECT coalesce(unclassified_reason, 'unnamed')                AS reason,
       count(*)                                                AS products,
       count(*) FILTER (WHERE NOT spec_missing)                AS with_spec,
       count(*) FILTER (WHERE app_rows > 0)                     AS with_app,
       count(*) FILTER (WHERE xref_rows > 1)                    AS with_multi_xref
  FROM catalog.unclassified_products
 GROUP BY 1;

COMMENT ON VIEW catalog.unclassified_summary IS
    '待裁决产品按缺失原因汇总 (060)。';

-- ------------------------------------------------------------
-- 6. 回填: 对现存的 38 条写入原因 (其余产品 reason 保持 NULL)
-- ------------------------------------------------------------
SELECT catalog.refresh_product_families() AS changed_rows;

-- 自检: 落库结果必须与"有名称与否"一致, 否则说明函数写错了, 直接失败中止
DO $$
DECLARE
    v_others   bigint;
    v_unreason bigint;
    v_bad      bigint;
BEGIN
    SELECT count(*) INTO v_others   FROM catalog.oem_products WHERE product_category = 'others';
    SELECT count(*) INTO v_unreason FROM catalog.oem_products
     WHERE product_category = 'others' AND unclassified_reason IS NULL;
    SELECT count(*) INTO v_bad      FROM catalog.oem_products
     WHERE product_category <> 'others' AND unclassified_reason IS NOT NULL;

    IF v_unreason > 0 THEN
        RAISE EXCEPTION '060 失败: % 条 others 未写入 unclassified_reason', v_unreason;
    END IF;
    IF v_bad > 0 THEN
        RAISE EXCEPTION '060 失败: % 条已归类产品残留 unclassified_reason', v_bad;
    END IF;

    RAISE NOTICE '060 完成: others=% 条, 全部带诊断原因', v_others;
END
$$;

COMMIT;
