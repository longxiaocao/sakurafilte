-- ============================================================
-- 059 产品族分类: 补前缀共识兜底, 并让分类依据可追溯 — idempotent 可重跑。
--
-- ⚠️ 归因更正 (2026-12-08, 迁移 060)
--    下面 B 类"32 条竞品自有编号混入源表"的结论**已被证据推翻**:
--    自引用交叉引用(443 条无规格 + 5 条有规格)里仅 12 条是 others, 其余名称是
--    Complete Hydraulic Filter / Liquid Filter / Air Filter 等可正常归类;
--    48,733 个产品中 39,767 个(81.6%)的交叉引用没有任何 HIFI 品牌, 同样归类正常。
--    即"用竞品号做自有目录号"是常态做法, 不是噪音特征。
--    真正的共性是**类型证据为零**(名称只有 Filter / Complete Filter、无规格、
--    无机型适配)。对应的根治动作是"补类型", 不是"删记录"; 详见 060 头部。
--    本文件其余内容(三级派生链、前缀阈值、NULLIF 短路修复)仍然有效, 原样保留作历史记录。
--
-- 背景
-- ----
-- 056 回填产品名后 48,727/48,733 有名称; 057 建立 10 个产品族把 others 从
-- 9,908 压到 64; 058 把名称表外的正则兜底接上压到 56。
--
-- 剩余 56 条逐条核查后分成两类, 性质完全不同:
--
-- A. 6 条 SH 53xxx —— HIFI 自有产品, 名称只有 "Filter", 但 spec_payload 完整:
--      media = Glass Fiber, efficiency = 3µ @ β200 / 7µ @ β1000,
--      seal_material = Nitrile, remark = "Filtrec E711G06 Filter | Replaces the HiFi Filter SH 53506"
--    这是液压滤芯的标准三要素 (玻纤滤材 + beta 比值 + 丁腈密封), remark 里的
--    Filtrec E 系列本身就是液压回油/压力滤。两条独立信号交叉验证:
--      - SH 前缀全库 12,920 条, 12,914 条 (99.8%) 是 hydraulic, 逃逸的正好这 6 条
--      - 全库含 β 值规格 2,429 条, 2,423 条是 hydraulic, 逃逸的也正好这 6 条
--    同类还有 SI 48xxx (9 条)、SG 6027、SN 40217、SNK 40904, 都是 HIFI 前缀家族
--    里的名称盲区产品, 所属前缀的家族共识都在 93.4%~100%。
--
-- B. 32 条竞品自有编号 —— oem_no_1 与 xref 的 oem_no_3 归一后完全相同, 即
--    OEM NUMBER0827 第 1 列 (本应是 HIFI 产品号) 被填进了竞品自己的号:
--      SMC (AF40-F03D / AFM40-F04 / AFD40-F04 / AC40F04 / EAW2000F02X64 ...)
--      BALSTON·PARKER FINITE (95S6 / 95T-1/4 / EU2312G1B1DX ...)
--      DOMNICK HUNTER / FEST0 / PALL / MANN / FLEETGUARD / STANADYNE / FAUDI / PENTAIR
--    它们无规格、几乎无机型适配, 名称是竞品的通用叫法 ("Complete Filter"/"Filter")。
--    这是源数据的结构性问题, 不是分类缺陷; 靠品牌猜品类会造假 (MANN 覆盖全品类),
--    因此**保持 others** 是唯一诚实的归属。
--
-- 本迁移做三件事
-- --------------
-- 1) 名称/正则都没结果时, 按 OEM 前缀的家族共识兜底 (>=90% 且样本 >=30)。
--    阈值 30 是刻意设的: X 前缀只有 21 个样本 (20 个是 HIFI 自有配件 X 00-xxxx,
--    但 X03C2000 是 SMC 号, 只是恰好同字母), 小样本不足以支撑推断, 排除。
--    共识样本**排除 product_family_source='prefix' 的产品**, 避免判断自我强化。
-- 2) 新增 product_family_source 列, 记录分类依据:
--      name_table   命中 catalog.product_name_family (717 条人工裁决)
--      regex        正则兜底命中
--      prefix       前缀家族共识
--      unclassified 名称与规格都无信息, 待业务裁决
--    这样后台能直接筛出"待裁决队列", 不需要有人扫全表。
-- 3) 提供 catalog.product_family_summary / catalog.unclassified_products 两个视图,
--    让分类分布与未归类清单可直接查询。
-- ============================================================

BEGIN;

-- ------------------------------------------------------------
-- 1. 前缀抽取: OEM 号开头的 1-3 个字母 (后跟可选空格 + 数字)
-- ------------------------------------------------------------
CREATE OR REPLACE FUNCTION catalog.oem_prefix_of(p_display text)
RETURNS text
LANGUAGE sql
IMMUTABLE
AS $$
    SELECT substring(upper(p_display) from '^([A-Z]{1,3}) ?[0-9]')
$$;

COMMENT ON FUNCTION catalog.oem_prefix_of(text) IS
    'OEM 展示号的前缀 (1-3 字母 + 数字开头), 用于按家族共识兜底分类。';

-- ------------------------------------------------------------
-- 2. 分类来源列
-- ------------------------------------------------------------
ALTER TABLE catalog.oem_products
    ADD COLUMN IF NOT EXISTS product_family_source text;

COMMENT ON COLUMN catalog.oem_products.product_family_source IS
    '分类依据: name_table(名称表) / regex(正则) / prefix(前缀家族共识) / unclassified(无信息待裁决)。';

-- ------------------------------------------------------------
-- 3. 重定义 refresh_product_families: 名称表 → 正则 → 前缀共识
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
    -- 先去重: product_family_of 是 plpgsql, 逐行调用 500k+ 次会很慢;
    -- 去重后只有几百个不同名称, 调用成本可忽略。
    distinct_nm AS (
        SELECT DISTINCT nm FROM names
    ),
    -- WHY NULLIF(...,'others'): 057 把 "filter"/"complete filter" 这类名称**显式**裁决为
    --   others (名称本身不含任何品类信息)。若让它以 'others' 返回, 会短路掉后面的
    --   前缀共识兜底 —— 这正是 059 试跑时 6 条 SH 53xxx 未被救回的原因。
    --   others 在名称层等于"无结论", 必须继续往下传给 prefix pass。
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
    -- 名称驱动结果 (已剔除 others)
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
                        'unclassified') AS src
          FROM catalog.oem_products p
          LEFT JOIN pick     pk ON pk.pid = p.id
          LEFT JOIN pfx_ok   po ON po.pfx = catalog.oem_prefix_of(p.oem_no_1_display)
    ),
    upd AS (
        UPDATE catalog.oem_products p
           SET product_category      = f.cat,
               product_family_source = f.src
          FROM final f
         WHERE p.id = f.pid
           AND (p.product_category      IS DISTINCT FROM f.cat
             OR p.product_family_source IS DISTINCT FROM f.src)
        RETURNING 1
    )
    SELECT count(*) INTO v_changed FROM upd;

    RETURN v_changed;
END;
$fn$;

COMMENT ON FUNCTION catalog.refresh_product_families() IS
    '全量重算产品族: 名称表 → 正则 → OEM 前缀家族共识; 同时写入 product_family_source。';

-- ------------------------------------------------------------
-- 4. 可观测视图
-- ------------------------------------------------------------
CREATE OR REPLACE VIEW catalog.product_family_summary AS
SELECT product_category AS family,
       coalesce(product_family_source, 'unknown') AS source,
       count(*) AS products
  FROM catalog.oem_products
 GROUP BY 1, 2
 ORDER BY 1, 2;

COMMENT ON VIEW catalog.product_family_summary IS
    '产品族 × 分类依据 的计数, 用于判断"有多少是靠前缀推断、多少完全无信息"。';

CREATE OR REPLACE VIEW catalog.unclassified_products AS
SELECT p.id,
       p.oem_no_1_display AS oem_no,
       p.product_name_candidates->>0 AS product_name,
       (SELECT count(*) FROM catalog.oem_cross_references c WHERE c.oem_product_id = p.id) AS xref_rows,
       (SELECT count(DISTINCT c.oem_brand) FROM catalog.oem_cross_references c WHERE c.oem_product_id = p.id) AS brand_count,
       (SELECT count(*) FROM catalog.oem_machine_applications a WHERE a.oem_product_id = p.id) AS app_rows,
       (p.spec_payload = '{}'::jsonb) AS spec_missing
  FROM catalog.oem_products p
 WHERE p.product_category = 'others'
 ORDER BY p.oem_no_1_display;

COMMENT ON VIEW catalog.unclassified_products IS
    '待裁决队列: 名称无品类信息且无前缀共识的产品 (含 xref/机型/规格覆盖度, 便于判断是否竞品号记录)。';

-- ------------------------------------------------------------
-- 5. 执行重算
-- ------------------------------------------------------------
SELECT catalog.refresh_product_families() AS changed_rows;

-- ------------------------------------------------------------
-- 6. 传播到公开层 (与 057 同一套连接口径)
-- ------------------------------------------------------------
UPDATE public.products p
   SET type = c.product_category
  FROM catalog.oem_products c
 WHERE p.mr_1 = c.oem_key
   AND p.type IS DISTINCT FROM c.product_category;

-- 兜底传播: mr_1 已被 037 净化为 Meili 安全形态 (/ . " + → -)
UPDATE public.products p
   SET type = c.product_category
  FROM catalog.oem_products c
 WHERE p.mr_1 = regexp_replace(c.oem_key, '[^A-Za-z0-9_-]', '-', 'g')
   AND NOT EXISTS (SELECT 1 FROM catalog.oem_products c2 WHERE c2.oem_key = p.mr_1)
   AND p.type IS DISTINCT FROM c.product_category;

COMMIT;

-- ============================================================
-- 报告 (迁移后人工核对用)
-- ============================================================
\echo '=== 产品族 × 分类依据 ==='
SELECT * FROM catalog.product_family_summary;

\echo '=== 归位明细: 被前缀共识救回来的产品 ==='
SELECT oem_no_1_display AS oem, coalesce(product_name_candidates->>0,'(无名)') AS name, product_category
  FROM catalog.oem_products
 WHERE product_family_source = 'prefix'
 ORDER BY product_category, oem_no_1_display;

\echo '=== 剩余未归类 ==='
SELECT * FROM catalog.unclassified_products;

\echo '=== catalog 与 public 层口径不一致行数 (应为 0) ==='
SELECT count(*) AS mismatch
  FROM public.products p
  JOIN catalog.oem_products c ON c.oem_key = p.mr_1
 WHERE p.type IS DISTINCT FROM c.product_category;
