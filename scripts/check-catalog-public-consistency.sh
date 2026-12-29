#!/usr/bin/env bash
# 只读一致性巡检：catalog（正式目录层） vs public（兼容投影层） + Meili 待同步队列。
# 目的：#60 补齐写入同步后，提供零业务影响的基线/回归检查，防止未来再出现双存储静默分叉。
#
# 用法:
#   scripts/check-catalog-public-consistency.sh [--container sakura-postgres] [--database sakurafilter] [--max-field-diff 10]
#
# 退出码: 0 = 产品集合一致且差异未超阈值；1 = 超过阈值（需排查）；2 = 参数/环境错误。
# 说明: 只执行 SELECT，绝不修改任何数据；按「去非字母数字」净化键比对，
#       历史 Meili 安全净化（. / " 等被替换为 -）造成的 325 对键别名不算分叉。

set -euo pipefail

CONTAINER="sakura-postgres"
DATABASE="sakurafilter"
MAX_FIELD_DIFF=10

while [[ $# -gt 0 ]]; do
  case "$1" in
    --container) CONTAINER="$2"; shift 2 ;;
    --database) DATABASE="$2"; shift 2 ;;
    --max-field-diff) MAX_FIELD_DIFF="$2"; shift 2 ;;
    -h|--help) sed -n '2,10p' "$0"; exit 0 ;;
    *) echo "未知参数: $1" >&2; exit 2 ;;
  esac
done

if ! docker inspect "$CONTAINER" >/dev/null 2>&1; then
  echo "容器不存在: $CONTAINER" >&2; exit 2
fi

SQL=$(cat <<'SQL'
WITH
  c AS (
    SELECT oem_key,
           oem_no_1_display,
           regexp_replace(lower(oem_key), '[^a-z0-9]', '', 'g') AS pure_key
    FROM catalog.oem_products
  ),
  p AS (
    SELECT coalesce(nullif(mr_1, ''), catalog.normalize_oem_no1(oem_no_display)) AS oem_key,
           nullif(mr_1, '') AS raw_mr1,
           oem_no_display,
           regexp_replace(lower(coalesce(nullif(mr_1, ''), catalog.normalize_oem_no1(oem_no_display))), '[^a-z0-9]', '', 'g') AS pure_key
    FROM public.products
  ),
  counts AS (
    SELECT
      (SELECT count(*) FROM catalog.oem_products) AS catalog_products,
      (SELECT count(*) FROM public.products) AS legacy_products,
      (SELECT count(*) FROM catalog.oem_cross_references) AS catalog_xrefs,
      (SELECT count(*) FROM public.cross_references) AS legacy_xrefs,
      (SELECT count(*) FROM catalog.oem_machine_applications) AS catalog_apps,
      (SELECT count(*) FROM public.machine_applications) AS legacy_apps,
      (SELECT count(*) FROM catalog.oem_product_overrides) AS overrides,
      (SELECT count(*) FROM public.search_index_pending) AS pending
  ),
  sets AS (
    SELECT
      (SELECT count(*) FROM c WHERE NOT EXISTS (SELECT 1 FROM p WHERE p.pure_key = c.pure_key)) AS catalog_only,
      (SELECT count(*) FROM p WHERE NOT EXISTS (SELECT 1 FROM c WHERE c.pure_key = p.pure_key)) AS legacy_only,
      (SELECT count(*) FROM c JOIN p ON p.pure_key = c.pure_key WHERE c.oem_key <> p.oem_key) AS purified_alias_pairs,
      (SELECT count(*) FROM c JOIN p ON p.raw_mr1 = c.oem_key) AS exact_mr1_join
  ),
  fields AS (
    SELECT
      count(*) FILTER (WHERE NULLIF(cp.product_name_candidates->>0, '') IS DISTINCT FROM NULLIF(lp.product_name_1, '')) AS name_diff,
      count(*) FILTER (WHERE public.parse_spec_numeric(cp.spec_payload->>'d1') IS DISTINCT FROM lp.d1_mm) AS d1_diff,
      count(*) FILTER (WHERE NULLIF(cp.spec_payload->>'media', '') IS DISTINCT FROM NULLIF(lp.media, '')) AS media_diff
    FROM catalog.oem_products cp
    JOIN public.products lp ON lp.mr_1 = cp.oem_key
  )
SELECT
  counts.*, sets.*, fields.*
FROM counts, sets, fields;
SQL
)

RAW=$(docker exec -i "$CONTAINER" psql -U postgres -d "$DATABASE" -v ON_ERROR_STOP=1 -At -F'|' -c "$SQL")
IFS='|' read -r catalog_products legacy_products catalog_xrefs legacy_xrefs catalog_apps legacy_apps overrides pending \
  catalog_only legacy_only purified_alias_pairs exact_mr1_join name_diff d1_diff media_diff <<< "$RAW"

field_diff=$((name_diff + d1_diff + media_diff))
xref_diff=$((catalog_xrefs - legacy_xrefs))
if [[ $xref_diff -lt 0 ]]; then xref_diff=$((-xref_diff)); fi
app_diff=$((catalog_apps - legacy_apps))
if [[ $app_diff -lt 0 ]]; then app_diff=$((-app_diff)); fi

echo "=== catalog / public 一致性巡检 (只读) ==="
printf "容器=%s 数据库=%s\n" "$CONTAINER" "$DATABASE"
printf "产品数       catalog=%s  public=%s\n" "$catalog_products" "$legacy_products"
printf "交叉引用数   catalog=%s  public=%s  差值=%s\n" "$catalog_xrefs" "$legacy_xrefs" "$xref_diff"
printf "机型适配数   catalog=%s  public=%s  差值=%s\n" "$catalog_apps" "$legacy_apps" "$app_diff"
printf "覆盖层=%s  索引待同步队列=%s\n" "$overrides" "$pending"
printf "净化键集合   catalog_only=%s  legacy_only=%s  历史净化别名对=%s  mr_1 精确匹配=%s\n" \
  "$catalog_only" "$legacy_only" "$purified_alias_pairs" "$exact_mr1_join"
printf "字段差异(精确匹配行) name=%s d1=%s media=%s 合计=%s (阈值=%s)\n" \
  "$name_diff" "$d1_diff" "$media_diff" "$field_diff" "$MAX_FIELD_DIFF"

if [[ "$catalog_only" -ne 0 || "$legacy_only" -ne 0 || "$field_diff" -gt "$MAX_FIELD_DIFF" ]]; then
  echo "结论: FAIL — 存在产品集合分叉或字段差异超阈值，请排查写入口。"
  exit 1
fi
echo "结论: PASS — 产品集合一致，字段差异在阈值内（历史净化别名与少量投影差异非分叉）。"
