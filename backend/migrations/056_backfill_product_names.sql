-- 056 产品名回填 (恢复 80.8% 缺失的产品名) — idempotent 可重跑: 只补空缺, 重复执行不再变更。
--
-- 背景 (2026-12-07 第三轮, 用户要求"先从源 excel 确定好数据再考虑处理"):
--   生产 48,733 个产品里 39,357 个 (80.8%) 的 product_name_candidates 是空数组,
--   前端卡片因此没有产品名可显示 (MeiliSearchProvider 回退成 productName1 ??= type,
--   于是卡片上显示的是 "air"/"hydraulic" 这类分类词)。
--
-- 源数据核查结论 (三个源文件 + 库内既有表, 数字均为实测):
--   data0827.xlsx      22,229 行 / 27 列  HIFI 自有产品主表 (142 个产品名, 22,229 行都有名)
--   dataa0827.xlsx    738,086 行 / 28 列  机型适配 (product_name_1 覆盖 709,804/709,843)
--   OEM NUMBER0827.xlsx 529,630 行 / 4 列  交叉参考 (696 个产品名)
--
--   根因: 原 ETL 只用 data0827 填候选名 (10,019 个 OEM → 入库 9,376, 另 643 个因 oem_key
--         归一差异落空), 完全没读另外两处。而这两处**数据早已在库内**:
--           catalog.oem_cross_references.product_name_1  非空 529,453/529,491 = 99.99%
--           catalog.oem_machine_applications.product_name_1/2  覆盖 709,804/709,843
--         所以本迁移**不重新解析 Excel**, 全部在库内完成。
--
--   覆盖率测算 (只读 dry-run 实测):
--     39,357 条空名中, 38,834 条可从 xref 回填, 517 条可从 apps 回填, 仅 6 条三源皆无
--     (LM24ASR / 21101070 / CC 2700 / SNK 40904 / WO 4000 / UPF 040)
--     → 回填后 48,727/48,733 = 99.99%
--
-- 为什么不覆盖而是追加:
--   9,376 条已有名的产品, 其候选名来自 data0827 (HIFI 自有细分, 如 "Return Filter"),
--   而 xref 名是行业通用名 (如 "Hydraulic Filter"), 二者互补而非冲突 ——
--   实测 9,376 条中同族 7,858 条、跨族仅 27 条 (0.29%)。
--   前端展示取 product_name_candidates->>0, 所以"追加在尾部"不改动任何既有展示,
--   同时让检索命中的文本 (下文 136 行整数组 LIKE) 自然变宽。
--
-- 另一处独立缺口 (本迁移一并修复):
--   public.products.product_name_1 / product_name_2 实测 0/48,733 全空 ——
--   036 建表时没装这两个字段。Meili 文档由 "Join Products 取 ProductName1" 构建,
--   所以搜索卡片的无名字其实是这一处造成的。此处从 catalog 回填。
--
-- 脏值处理:
--   catalog.oem_machine_applications 有 20,834 行被 CSV 合并污染, 形如
--     "Main filter', 'HEPA dust filter"
--   清洗规则: 先按 "', '" 切出首段, 再剥掉残留单引号, 再 btrim (见 clean_product_name)。
--
-- 幂等: 三处 UPDATE 都有 NOT EXISTS / IS DISTINCT FROM 守卫; 函数为 CREATE OR REPLACE。

BEGIN;

-- ============================================================
-- 1. 名称清洗函数 (纯字符串处理, 可安全用于 20k 行)
-- ============================================================
CREATE OR REPLACE FUNCTION catalog.clean_product_name(p_raw text)
RETURNS text
LANGUAGE sql
IMMUTABLE
AS $$
    SELECT NULLIF(
             btrim(
               replace(
                 split_part(btrim(coalesce(p_raw, '')), chr(39) || ', ' || chr(39), 1),
                 chr(39), '')
             ), '')
$$;

COMMENT ON FUNCTION catalog.clean_product_name(text) IS
    '清洗 source Excel 合并单元格残留: 按 ", " 取首段并剥除单引号。返回 NULL 表示无有效名。';

-- ============================================================
-- 2. 用交叉引用名追加候选名 (覆盖 38,834 条空名产品的主力来源)
--    每个产品实测只有 1 个去重 xref 名 (max=1), 不会造成数组膨胀。
-- ============================================================
WITH src AS (
    SELECT c.oem_product_id AS pid,
           btrim(c.product_name_1) AS name
      FROM catalog.oem_cross_references c
     WHERE c.product_name_1 IS NOT NULL
       AND btrim(c.product_name_1) <> ''
     GROUP BY 1, 2
),
addable AS (
    SELECT s.pid,
           jsonb_agg(s.name ORDER BY s.name) AS names
      FROM src s
      JOIN catalog.oem_products p ON p.id = s.pid
     WHERE NOT EXISTS (
             SELECT 1
               FROM jsonb_array_elements_text(p.product_name_candidates) e
              WHERE lower(btrim(e)) = lower(s.name))
     GROUP BY s.pid
)
UPDATE catalog.oem_products p
   SET product_name_candidates = p.product_name_candidates || a.names
  FROM addable a
 WHERE p.id = a.pid;

-- ============================================================
-- 3. 交叉引用也拿不到名的孤儿产品, 改用机型适配表的名字
--    同一产品可能命中多条, 取出现次数最多的一条 (更可能是该产品的真实名)。
--    优先 product_name_1 (产品族名), 缺失时退 product_name_2 (功能细分名)。
-- ============================================================
WITH src AS (
    SELECT a.oem_product_id AS pid,
           catalog.clean_product_name(
               coalesce(nullif(btrim(a.product_name_1), ''), a.product_name_2)) AS name
      FROM catalog.oem_machine_applications a
),
ranked AS (
    SELECT pid, name, count(*) AS hits
      FROM src
     WHERE name IS NOT NULL
     GROUP BY 1, 2
),
best AS (
    SELECT DISTINCT ON (pid) pid, name
      FROM ranked
     ORDER BY pid, hits DESC, name
)
UPDATE catalog.oem_products p
   SET product_name_candidates = jsonb_build_array(b.name)
  FROM best b
 WHERE p.id = b.pid
   AND jsonb_array_length(p.product_name_candidates) = 0;

-- ============================================================
-- 4. 传播到公开层 (Meili 文档与 /api/public 卡片读的是这里)
--    4a. 常规连接: mr_1 = catalog.oem_key (实测 48,408 行)
-- ============================================================
UPDATE public.products p
   SET product_name_1 = c.product_name_candidates ->> 0,
       product_name_2 = c.product_name_candidates ->> 1
  FROM catalog.oem_products c
 WHERE p.mr_1 = c.oem_key
   AND (p.product_name_1 IS DISTINCT FROM c.product_name_candidates ->> 0
     OR p.product_name_2 IS DISTINCT FROM c.product_name_candidates ->> 1);

-- ============================================================
--    4b. 兜底连接: 325 行 mr_1 已被 037 净化为 Meili 安全形态
--        (如 catalog 'FLS100/02' vs public 'FLS100-02'), 按同一净化规则对齐。
-- ============================================================
UPDATE public.products p
   SET product_name_1 = c.product_name_candidates ->> 0,
       product_name_2 = c.product_name_candidates ->> 1
  FROM catalog.oem_products c
 WHERE p.mr_1 = regexp_replace(c.oem_key, '[^A-Za-z0-9_-]', '-', 'g')
   AND NOT EXISTS (SELECT 1 FROM catalog.oem_products c2 WHERE c2.oem_key = p.mr_1)
   AND (p.product_name_1 IS DISTINCT FROM c.product_name_candidates ->> 0
     OR p.product_name_2 IS DISTINCT FROM c.product_name_candidates ->> 1);

COMMIT;
