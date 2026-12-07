-- 058 产品族派生改用 product_family_of 兜底 — idempotent 可重跑。
--
-- 背景 (2026-12-07 第三轮, 057 落地后自查):
--   057 的 refresh_product_families() 里, 名称→族 是直接 JOIN catalog.product_name_family,
--   表里没有的名称会被 JOIN 丢掉, 该产品最终落到 others。
--   也就是说 057 头注释承诺的"未命中走 product_family_of 正则兜底"在批量路径上**没有生效** ——
--   只有后台单条新建 (AdminProductService → catalog.product_family_of) 走了兜底。
--   后果: 未来 ETL 带进新名称时, 会静默整批落 others, 而不是按正则规则归类。
--
--   实测残留 64 条 others, 其中 12 条本可归类:
--     Maintenance Kit 250H+750H ×2 / Maintenance Kit 50 H ×2  → 命中 \ykit\y → accessory
--     Desiccator Granule                  → 干燥剂颗粒, 属配件 (注意: 不能走 'desiccator' 正则, 那是 process)
--     In line filter                      → 管路直插式液压滤 → hydraulic
--     Secondary + Primary filter          → 空滤主副滤芯组 → air
--     Mechanical Diesel Meter             → 计量表, 属配件 (注意: 不能走 'diesel' 正则, 那是 fuel)
--   另有 49 条 (Complete Filter ×27 / Filter ×22) 与 6 条完全无名者保持 others,
--   这是正确口径 —— 名字本身不含任何品类信息, 不为"分类好看"硬塞。
--
-- 做法:
--   1) 把上述 4 个需要精确裁决的名称补进查找表 (正则会把它们判错, 必须走表);
--   2) 重定义 refresh_product_families: 先对**去重后的名称**调用 product_family_of,
--      再回连到每个产品。去重后只有几百次函数调用, 不影响性能, 但让兜底真正生效。
--
-- 幂等: 表 ON CONFLICT DO UPDATE; 函数 CREATE OR REPLACE; 回填只改不一致行。

BEGIN;

-- ============================================================
-- 1. 补充需精确裁决的名称 (正则会判错的那些)
-- ============================================================
INSERT INTO catalog.product_name_family (name, family) VALUES
    ('desiccator granule',        'accessory'),
    ('in line filter',            'hydraulic'),
    ('secondary + primary filter','air'),
    ('mechanical diesel meter',   'accessory')
ON CONFLICT (name) DO UPDATE SET family = EXCLUDED.family;

-- ============================================================
-- 2. 重定义派生函数: 名称去重后逐一走 product_family_of
-- ============================================================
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
    -- WHY 先去重: product_family_of 是 plpgsql, 逐行调用 539k 次会很慢;
    --   去重后只有几百个不同名称, 调用成本可忽略。
    distinct_nm AS (
        SELECT DISTINCT nm FROM names
    ),
    fam_of AS (
        SELECT d.nm, catalog.product_family_of(d.nm) AS family
          FROM distinct_nm d
    ),
    fam AS (
        SELECT n.pid,
               f.family,
               CASE f.family
                 WHEN 'hydraulic' THEN 1 WHEN 'air'  THEN 2 WHEN 'cabin'    THEN 3
                 WHEN 'fuel'      THEN 4 WHEN 'oil'  THEN 5 WHEN 'separator' THEN 6
                 WHEN 'breather'  THEN 7 WHEN 'process' THEN 8 WHEN 'accessory' THEN 9
                 ELSE 10
               END AS rk
          FROM names n
          JOIN fam_of f ON f.nm = n.nm
         WHERE f.family <> 'others'
    ),
    pick AS (
        SELECT DISTINCT ON (pid) pid, family
          FROM fam
         ORDER BY pid, rk
    ),
    upd AS (
        UPDATE catalog.oem_products p
           SET product_category = COALESCE(pk.family, 'others')
          FROM (SELECT a.id AS pid, pk2.family
                  FROM catalog.oem_products a
                  LEFT JOIN pick pk2 ON pk2.pid = a.id) pk
         WHERE p.id = pk.pid
           AND p.product_category IS DISTINCT FROM COALESCE(pk.family, 'others')
        RETURNING 1
    )
    SELECT count(*) INTO v_changed FROM upd;

    RETURN v_changed;
END;
$fn$;

COMMENT ON FUNCTION catalog.refresh_product_families() IS
    '重算 catalog.oem_products.product_category (10 族)。名称去重后经 product_family_of (查表+正则兜底) 归族, 按族优先级归一, 无名归 others。返回变更行数。幂等。';

-- ============================================================
-- 3. 执行一次重算
-- ============================================================
SELECT catalog.refresh_product_families() AS changed_rows;

-- ============================================================
-- 4. 传播到公开层
-- ============================================================
UPDATE public.products p
   SET type = c.product_category
  FROM catalog.oem_products c
 WHERE p.mr_1 = c.oem_key
   AND p.type IS DISTINCT FROM c.product_category;

UPDATE public.products p
   SET type = c.product_category
  FROM catalog.oem_products c
 WHERE p.mr_1 = regexp_replace(c.oem_key, '[^A-Za-z0-9_-]', '-', 'g')
   AND NOT EXISTS (SELECT 1 FROM catalog.oem_products c2 WHERE c2.oem_key = p.mr_1)
   AND p.type IS DISTINCT FROM c.product_category;

COMMIT;
