-- idempotent 可重跑: 只补录缺失品牌，ON CONFLICT 防止重复；重复执行不覆盖既有状态。
-- 049 从正式 OEM 目录补齐品牌字典，并统一停用品牌的公开可见性。
-- 已存在的 sort_order / deleted_at 原样保留；新发现的正式品牌默认启用。
-- 只补正式 OEM 数据实际引用的品牌，不删除孤立/人工维护字典项。
BEGIN;

DO $$
BEGIN
    IF EXISTS (
        SELECT 1
        FROM catalog.oem_cross_references
        WHERE oem_brand IS NOT NULL
          AND btrim(oem_brand) <> ''
          AND length(btrim(oem_brand)) > 100
    ) THEN
        RAISE EXCEPTION '正式 OEM 品牌名超过 xref_oem_brand.brand 的 100 字符上限，请先人工核对源数据';
    END IF;
END;
$$;

WITH source_brands AS (
    SELECT DISTINCT btrim(oem_brand) AS brand
    FROM catalog.oem_cross_references
    WHERE oem_brand IS NOT NULL
      AND btrim(oem_brand) <> ''
), missing_brands AS (
    SELECT s.brand
    FROM source_brands s
    WHERE NOT EXISTS (
        SELECT 1 FROM public.xref_oem_brand existing WHERE existing.brand = s.brand
    )
), sort_base AS (
    SELECT COALESCE(MAX(sort_order), 0) AS max_sort_order
    FROM public.xref_oem_brand
)
INSERT INTO public.xref_oem_brand (brand, sort_order)
SELECT m.brand,
       sort_base.max_sort_order + ROW_NUMBER() OVER (ORDER BY m.brand)::INTEGER * 10
FROM missing_brands m
CROSS JOIN sort_base
ON CONFLICT (brand) DO NOTHING;

COMMIT;
