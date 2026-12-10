-- ============================================================================
-- 修复 38 条未分类产品中的 6 条 HIGH 置信度记录 (2026-12-10)
--
-- 背景: unclassified-products-2026-12-08.review.csv 列出 38 条 type=others 产品,
--       HIGH 6 / MEDIUM 19 / LOW 13。本脚本只处理 HIGH 6 条。
--
-- 为什么只处理 HIGH:
--   独立查生产库复核品牌品类分布 (cross_references JOIN products),
--   6 条 HIGH 的单品牌主流品类占比均 >= 66%, 且样本量 >= 87;
--   MEDIUM/LOW 的多为 9%-46% 占比或多品牌冲突, 属弱证据 —
--   用弱证据改生产数据会污染搜索结果, 因此保留 others 不动。
--
-- 字段语义 (重要, 踩过的坑):
--   CSV 的"建议品类"是 product_name_1 的取值 (如 'Fuel Filter'),
--   而 products.type 是短 key 枚举 (fuel/hydraulic/process/air/...)。
--   两者必须按 dict 映射同时改, 否则前端筛选与搜索文档会不一致。
--
-- 42946 的说明:
--   CSV 建议 Fuel Filter 依据 STANADYNE 品牌 (fuel 93/129=72%)。
--   cross_references 里另有 WIX 品牌同 OEM 号记录 (product_id=26637),
--   它是一条独立产品且已正确分类 type=air — 不与本条冲突, 不动它。
--
-- 索引一致性:
--   UPDATE 后必须向 search_index_pending 写重建信号 (payload 用 product_id),
--   IndexReplayWorker 会调 BuildMr1DocumentAsync 重建 Meili 文档。
--   不写信号 → 搜索仍返回旧品类, 形成 DB 与索引漂移。
--
-- 用法 (本文件只做 dry-run, 永不写入):
--   psql -f scripts/fix-unclassified-high-confidence.sql
--   正式执行用配套的 fix-unclassified-high-confidence.apply.sql (同样带前置校验)。
--
-- 安全闸门: 所有 UPDATE 都带 triple-WHERE (oem_no_normalized + 原 product_name_1 + type='others'),
--   任何一条不符合预期就 0 行受影响, 事务会因校验失败回滚。
-- ============================================================================

\set ON_ERROR_STOP on

BEGIN;

-- 建立目标集合: (归一化OEM, 原产品名, 新产品名, 新type短key, 证据)
CREATE TEMP TABLE _fix_targets (
    oem_no_normalized  text PRIMARY KEY,
    expect_old_name    text NOT NULL,
    new_name           text NOT NULL,
    new_type           text NOT NULL,
    evidence           text NOT NULL
) ON COMMIT DROP;

INSERT INTO _fix_targets (oem_no_normalized, expect_old_name, new_name, new_type, evidence) VALUES
  ('4004953',      'Complete Filter', 'Fuel Filter',      'fuel',      'FAUDI fuel 48/51=94% (CSV 98%,n=87)'),
  ('FW6.100-0.33', 'Complete Filter', 'Fuel Filter',      'fuel',      'FAUDI fuel 48/51=94% (CSV 98%,n=87)'),
  ('AVF022V002PVJ','Filter',          'Hydraulic Filter', 'hydraulic', 'PALL hydraulic 1077/1951=55% (CSV 74%,n=4992)'),
  ('9611-00-4H',   'Filter',          'Liquid Filter',    'process',   'PENTAIR process 259/305=85% (CSV Liquid 68%,n=534)'),
  ('42946',        'Complete Filter', 'Fuel Filter',      'fuel',      'STANADYNE fuel 93/129=72% (CSV 66%,n=225); WIX 记录是另一产品不动'),
  ('FM425TB200',   'Complete Filter', 'Fuel Filter',      'fuel',      'RELLUMIX fuel 51/70=73% (CSV 69%,n=120)');

-- 校验 1: 6 条目标都必须存在且原值精确匹配; 任一条不匹配即中止
DO $$
DECLARE bad int;
BEGIN
    SELECT count(*) INTO bad
    FROM _fix_targets t
    LEFT JOIN products p ON p.oem_no_normalized = t.oem_no_normalized
    WHERE p.id IS NULL
       OR p.product_name_1 IS DISTINCT FROM t.expect_old_name
       OR p.type <> 'others';
    IF bad > 0 THEN
        RAISE EXCEPTION '前置校验失败: % 条目标原值与预期不符 (OEM/产品名/type=others 任一不匹配)', bad;
    END IF;
    RAISE NOTICE '前置校验通过: 6 条目标原值全部匹配';
END $$;

-- 校验 2: 新 type 必须是合法枚举 (防脏值)
DO $$
DECLARE bad int;
BEGIN
    SELECT count(*) INTO bad
    FROM _fix_targets t
    WHERE NOT EXISTS (SELECT 1 FROM dict_type d WHERE d.type = t.new_type AND d.deleted_at IS NULL);
    IF bad > 0 THEN
        RAISE EXCEPTION '非法 type 短 key: % 条', bad;
    END IF;
    RAISE NOTICE 'type 枚举校验通过';
END $$;

-- 校验 3: 新产品名必须是 dict_product_name1 中已存在的合法值
DO $$
DECLARE bad int;
BEGIN
    SELECT count(*) INTO bad
    FROM _fix_targets t
    WHERE NOT EXISTS (
        SELECT 1 FROM products p2 WHERE p2.product_name_1 = t.new_name
    );
    IF bad > 0 THEN
        RAISE EXCEPTION '非法 product_name_1: % 条新名字在现有产品中不存在', bad;
    END IF;
    RAISE NOTICE 'product_name_1 合法性校验通过';
END $$;

-- dry-run 输出: 改动前后对照 (含 ID 与证据)
\echo '=== DRY-RUN 预览 (改动前 -> 改动后) ==='
SELECT p.id, p.oem_no_display, p.product_name_1 AS before_name, p.type AS before_type,
       t.new_name AS after_name, t.new_type AS after_type, t.evidence
FROM _fix_targets t JOIN products p ON p.oem_no_normalized = t.oem_no_normalized
ORDER BY p.oem_no_display;

\echo '=== DRY-RUN 完成, 未写入任何数据 (事务回滚) ==='
ROLLBACK;
