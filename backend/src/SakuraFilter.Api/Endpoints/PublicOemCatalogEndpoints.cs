using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Npgsql;
using NpgsqlTypes;
using SakuraFilter.Api.Services;
// ADR #99: 规格别名读取助手抽到 CatalogSpecJson (公开端点与 SSR 详情页共享同一口径)
using static SakuraFilter.Api.Services.CatalogSpecJson;

namespace SakuraFilter.Api.Endpoints;

/// <summary>公开端只读正式 OEM NO.1 目录；旧 products 表保留给兼容入口，不作为当前目录的数据源。</summary>
public static class PublicOemCatalogEndpoints
{
    public static IEndpointRouteBuilder MapPublicOemCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/public/oem-catalog").WithTags("PublicOemCatalog").AllowAnonymous();

        group.MapGet("/compare", async (string? oemNo1, NpgsqlDataSource dataSource, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(oemNo1))
                return Results.BadRequest(new { code = "OEM_COMPARE_REQUIRED", detail = "至少提供一个 OEM NO 1" });

            var inputItems = oemNo1.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(value => !string.IsNullOrWhiteSpace(value)).ToArray();
            var normalizedItems = inputItems.Select(NormalizeOem).ToArray();
            if (normalizedItems.Any(value => value is null))
                return Results.BadRequest(new { code = "OEM_COMPARE_INVALID_ITEM", detail = "对比编号包含无效的 OEM NO 1" });

            var requested = normalizedItems.Select(value => value!)
                .Distinct(StringComparer.Ordinal).Take(7).ToArray();
            if (requested.Length == 0)
                return Results.BadRequest(new { code = "OEM_COMPARE_REQUIRED", detail = "至少提供一个有效 OEM NO 1" });
            if (requested.Length > 6)
                return Results.BadRequest(new { code = "OEM_COMPARE_MAX_ITEMS", detail = "最多对比 6 个产品" });

            // ADR #101: 目录对比优先按 OEM NO 1 直连; 未直连时按 catalog.oem_cross_references.oem_no_3
            //   紧凑回退解析到所属 OEM NO 1 (与公开详情端点/SSR 推荐块同语义)。
            //   WHY: SSR 详情页 JSON 数据岛 oemNoDisplay 为首个公开 OEM 3 (PublicProductDetailDto.From),
            //   CompareApp 将其送入本端点; 此前仅按 oem_key 匹配导致 SSR「加入对比」永远 0 项 (生产实测)。
            //   WHY 拆 direct / missed→xref: OR-JOIN 会使 planner 全表扫描 52 万 xref (653ms);
            //   仅回退未直连键后走 idx_oem_catalog_xrefs_no3_norm_btree (生产实测 4.4ms)。
            const string sql = """
                WITH requested AS (
                    SELECT value AS oem_key, ordinality
                    FROM unnest(@oem_no_1::text[]) WITH ORDINALITY AS input(value, ordinality)
                ),
                direct AS (
                    SELECT r.oem_key AS requested_key, p.id, 0 AS prio, r.ordinality
                    FROM requested r
                    JOIN catalog.oem_products p ON p.oem_key = r.oem_key
                ),
                missed AS (
                    SELECT r.oem_key, lower(r.oem_key) AS compact, r.ordinality
                    FROM requested r
                    WHERE NOT EXISTS (SELECT 1 FROM catalog.oem_products p WHERE p.oem_key = r.oem_key)
                ),
                xref AS (
                    SELECT DISTINCT ON (m.oem_key)
                           m.oem_key AS requested_key, x.oem_product_id AS id, 1 AS prio, m.ordinality
                    FROM missed m
                    JOIN catalog.oem_cross_references x
                      ON regexp_replace(lower(x.oem_no_3), '[^[:alnum:]]', '', 'g') = m.compact
                    WHERE NOT EXISTS (SELECT 1 FROM public.xref_oem_brand b
                                      WHERE b.brand = x.oem_brand AND b.deleted_at IS NOT NULL)
                    ORDER BY m.oem_key, x.id
                ),
                resolved AS (
                    -- 多个 OEM 3 回退到同一 OEM NO 1 时按目录产品去重, 保留用户最早的选择顺序
                    SELECT DISTINCT ON (u.id) u.requested_key, u.id, u.prio, u.ordinality
                    FROM (SELECT requested_key, id, prio, ordinality FROM direct
                          UNION ALL
                          SELECT requested_key, id, prio, ordinality FROM xref) u
                    ORDER BY u.id, u.ordinality, u.prio
                )
                SELECT p.id, p.oem_key, p.oem_no_1_display,
                       COALESCE(o.override_values->>'productName1', p.product_name_candidates->>0),
                       p.product_category,
                       p.spec_payload || jsonb_strip_nulls(jsonb_build_object(
                           'd1',o.override_values->'d1','d2',o.override_values->'d2','d3',o.override_values->'d3','d4',o.override_values->'d4',
                           'h1',o.override_values->'h1','h2',o.override_values->'h2','h3',o.override_values->'h3','h4',o.override_values->'h4',
                           'd7',o.override_values->'d7','d8',o.override_values->'d8','media',o.override_values->'media',
                           'media_model',o.override_values->'mediaModel','seal_material',o.override_values->'sealingMaterial',
                           'efficiency_1',o.override_values->'efficiency1','efficiency_2',o.override_values->'efficiency2',
                           'no_check_valves',o.override_values->'noCheckValves','no_bypass_valves',o.override_values->'noBypassValves',
                           'bypass_valve_lr',o.override_values->'bypassValveLr','bypass_valve_hr',o.override_values->'bypassValveHr',
                           'bypass_pressure',o.override_values->'bypassPressure','collapse_pressure_bar',o.override_values->'collapsePressureBar',
                           'temp_range',o.override_values->'tempRange','qty_per_carton',o.override_values->'qtyPerCarton',
                           'weight_kgs',o.override_values->'weightKgs','carton_length_mm',o.override_values->'cartonLengthMm',
                           'carton_width_mm',o.override_values->'cartonWidthMm','carton_height_mm',o.override_values->'cartonHeightMm',
                           'volume_per_carton_m3',o.override_values->'volumePerCartonM3','remark',o.override_values->'remark')),
                       COALESCE((SELECT jsonb_agg(jsonb_build_object(
                           'productName1',x.product_name_1,'oemBrand',x.oem_brand,'oemNo3',x.oem_no_3,
                           'sourceRowNos',x.source_row_nos,'mergedSourceRowCount',x.merged_source_row_count)
                           ORDER BY x.oem_brand_key,x.oem_no_3_key)
                        FROM catalog.oem_cross_references x
                        WHERE x.oem_product_id=p.id
                          AND NOT EXISTS (SELECT 1 FROM public.xref_oem_brand b WHERE b.brand=x.oem_brand AND b.deleted_at IS NOT NULL)), '[]'::jsonb),
                       COALESCE((SELECT jsonb_agg(jsonb_build_object(
                           'machineBrand',a.machine_brand,'machineModel',a.machine_model,'modelName',a.model_name,
                           'engineBrand',a.engine_brand,'engineType',a.engine_type)
                        ORDER BY a.source_row_no)
                        FROM catalog.oem_machine_applications a
                        JOIN catalog.oem_machine_dictionary d ON d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled
                        WHERE a.oem_product_id=p.id), '[]'::jsonb),
                       (SELECT jsonb_agg(jsonb_build_object('slot',i.slot,'imageKey',i.image_key,
                           'imageUrl','/api/public/images/' || i.image_key,'isPrimary',i.slot=1,
                           'imageRole',CASE WHEN i.slot=1 THEN 'primary' ELSE 'secondary' END,'showDimension',false)
                        ORDER BY i.slot)
                        FROM catalog.oem_product_images i WHERE i.oem_product_id=p.id),
                       (SELECT m.mr1 FROM catalog.oem_mr1_mappings m
                        WHERE m.oem_product_id=p.id AND m.ended_at IS NULL
                        ORDER BY m.id DESC LIMIT 1),
                       NULLIF(btrim(o.override_values->>'oem2'), ''),
                       COALESCE(
                         o.override_values->>'productName2',
                         (SELECT a.product_name_2 FROM catalog.oem_machine_applications a WHERE a.oem_product_id=p.id AND a.product_name_2 IS NOT NULL
                           AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d WHERE d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled)
                           ORDER BY a.id LIMIT 1)),
                       COALESCE(o.override_values->>'remark', p.spec_payload->>'remark')
                FROM resolved r
                JOIN catalog.oem_products p ON p.id=r.id
                LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id=p.id
                ORDER BY r.ordinality;
                """;
            await using var command = dataSource.CreateCommand(sql);
            command.Parameters.AddWithValue("oem_no_1", NpgsqlDbType.Array | NpgsqlDbType.Text, requested);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var items = new List<object>();
            while (await reader.ReadAsync(ct))
            {
                var specs = ReadJson(reader, 5);
                var imageRows = reader.IsDBNull(8) ? "[]" : reader.GetString(8);
                items.Add(new
                {
                    catalogId = reader.GetInt64(0),
                    oemNo1 = reader.GetString(1),
                    oemNo1Display = reader.GetString(2),
                    productName1 = reader.IsDBNull(3) ? null : reader.GetString(3),
                    type = reader.IsDBNull(4) ? null : reader.GetString(4),
                    // WHY: 公开对比页的 OEM 2 / MR.1 列此前写死 null，导致客户在对比页永远看到「—」。
                    mr1 = reader.IsDBNull(9) ? null : reader.GetString(9),
                    oem2 = reader.IsDBNull(10) ? null : reader.GetString(10),
                    productName2 = reader.IsDBNull(11) ? null : reader.GetString(11),
                    remark = reader.IsDBNull(12) ? null : reader.GetString(12),
                    d1Mm = SpecNumberAny(specs, "d1"), d2Mm = SpecNumberAny(specs, "d2"), d3Mm = SpecNumberAny(specs, "d3"), d4Mm = SpecNumberAny(specs, "d4"),
                    h1Mm = SpecNumberAny(specs, "h1"), h2Mm = SpecNumberAny(specs, "h2"), h3Mm = SpecNumberAny(specs, "h3"), h4Mm = SpecNumberAny(specs, "h4"),
                    d7Thread = ReadSpecText(specs, "d7"), d8Thread = ReadSpecText(specs, "d8"),
                    media = ReadSpecText(specs, "media"), mediaModel = ReadSpecText(specs, "media_model"),
                    sealingMaterial = ReadSpecText(specs, "seal_material"),
                    efficiency1 = ReadSpecText(specs, "efficiency_1"), efficiency2 = ReadSpecText(specs, "efficiency_2"),
                    // 与公开详情同口径：公开对比浮层需要旁通/耐压/温度/包装字段，历史规格键别名同样兼容。
                    noCheckValves = SpecIntAny(specs, "no_check_valves"),
                    noBypassValves = SpecIntAny(specs, "no_bypass_valves"),
                    bypassValveLr = SpecNumberAny(specs, "bypass_valve_lr", "bypass_valve_setting_lr"),
                    bypassValveHr = SpecNumberAny(specs, "bypass_valve_hr", "bypass_valve_setting_hr"),
                    bypassPressure = SpecNumberAny(specs, "bypass_pressure"),
                    collapsePressureBar = SpecNumberAny(specs, "collapse_pressure_bar", "δ_collapse_pressure"),
                    tempRange = SpecTextAny(specs, "temp_range", "temperature_range"),
                    qtyPerCarton = SpecIntAny(specs, "qty_per_carton"),
                    weightKgs = SpecNumberAny(specs, "weight_kgs"),
                    cartonLengthMm = SpecNumberAny(specs, "carton_length_mm"),
                    cartonWidthMm = SpecNumberAny(specs, "carton_width_mm"),
                    cartonHeightMm = SpecNumberAny(specs, "carton_height_mm"),
                    volumePerCartonM3 = SpecNumberAny(specs, "volume_per_carton_m3"),
                    crossReferences = ReadJson(reader, 6), machineApplications = ReadJson(reader, 7),
                    images = JsonSerializer.Deserialize<JsonElement>(imageRows)
                });
            }
            return Results.Ok(new { count = items.Count, items });
        }).WithName("PublicOemCatalogCompare").WithOpenApi().RequireRateLimiting("search");

        group.MapPost("/search", async (CatalogSearchRequest? request, NpgsqlDataSource dataSource, CancellationToken ct) =>
        {
            request ??= new CatalogSearchRequest();
            var page = Math.Clamp(request.Page, 1, 100_000);
            var pageSize = Math.Clamp(request.PageSize == 0 ? 20 : request.PageSize, 1, 100);
            var offset = (page - 1) * pageSize;
            var tolerance = request.Tolerance is 1 or 5 or 10 ? request.Tolerance : 5;
            var filters = Normalize(request);
            if (filters.Values.All(string.IsNullOrEmpty) && request.D1 is null && request.D2 is null
                && request.D3 is null && request.D4 is null && request.H1 is null && request.H2 is null
                && request.H3 is null && request.H4 is null)
                return Results.BadRequest(new { code = "SEARCH_QUERY_REQUIRED", detail = "至少需要输入一个搜索条件" });
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();

            // WHY: 把不同关系表上的全文本 OR/EXISTS 都挂在 products 行过滤上时，PG 会误估行数
            //      并扫描整张产品表。先在每张源表分别用 trigram 索引找候选，再合并产品 ID。
            // ⚠️ 每个分支内部只允许出现「同一张表、同一组列」的 OR：
            //   人工产品名覆盖(oem_product_overrides) 曾经塞在 products 分支的 OR 里，
            //   导致整条 OR 无法走 trigram → 退化为 oem_products 全表顺序扫描
            //   (实测 48,733 行 × 4 次 regexp_replace = 214ms，占 q 搜索耗时的大头)。
            //   拆成独立 UNION 分支后同一查询 780ms → 325ms (2026-12-07 EXPLAIN 实测)。
            var queryPredicate = string.IsNullOrEmpty(filters["q"])
                ? "TRUE"
                : """
                    p.id IN (
                        SELECT product.id FROM catalog.oem_products product
                        WHERE regexp_replace(lower(product.oem_no_1_display), '[^[:alnum:]]', '', 'g') LIKE '%' || @q || '%'
                           OR regexp_replace(lower(product.oem_no_1_normalized), '[^[:alnum:]]', '', 'g') LIKE '%' || @q || '%'
                           OR regexp_replace(lower(product.product_name_candidates::text), '[^[:alnum:]]', '', 'g') LIKE '%' || @q || '%'
                        UNION
                        SELECT manual_name.oem_product_id FROM catalog.oem_product_overrides manual_name
                        WHERE regexp_replace(lower(manual_name.override_values->>'productName1'), '[^[:alnum:]]', '', 'g') LIKE '%' || @q || '%'
                        UNION
                        SELECT x.oem_product_id FROM catalog.oem_cross_references x
                        WHERE NOT EXISTS (SELECT 1 FROM public.xref_oem_brand b WHERE b.brand=x.oem_brand AND b.deleted_at IS NOT NULL)
                          AND (regexp_replace(lower(x.oem_brand), '[^[:alnum:]]', '', 'g') LIKE '%' || @q || '%'
                               OR regexp_replace(lower(x.oem_no_3), '[^[:alnum:]]', '', 'g') LIKE '%' || @q || '%')
                        UNION
                        SELECT a.oem_product_id FROM catalog.oem_machine_applications a
                        WHERE EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d
                                      WHERE d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled)
                          AND (regexp_replace(lower(a.machine_brand), '[^[:alnum:]]', '', 'g') LIKE '%' || @q || '%'
                               OR regexp_replace(lower(a.machine_model), '[^[:alnum:]]', '', 'g') LIKE '%' || @q || '%'
                               OR regexp_replace(lower(a.model_name), '[^[:alnum:]]', '', 'g') LIKE '%' || @q || '%'
                               OR regexp_replace(lower(a.engine_brand), '[^[:alnum:]]', '', 'g') LIKE '%' || @q || '%'
                               OR regexp_replace(lower(a.engine_type), '[^[:alnum:]]', '', 'g') LIKE '%' || @q || '%')
                    )
                    """;
            // WHY 拆分 whereCore / whereDim:
            //   尺寸条件依赖 LATERAL 里的 e.specs (每行 jsonb 拼接, 代价高)；
            //   无线尺寸条件时计数与筛选都不该为 4.8 万行都算一遍 specs。
            // WHY 机型品牌/型号过滤改「字典反向驱动」(2026-12-07 实测):
            //   原来写成 `EXISTS (SELECT 1 FROM oem_machine_applications a WHERE a.oem_product_id=p.id ...)`，
            //   PG 会把它改写成 semi join 并选择「全量扫 apps 索引 (709,843 行) + 逐行 regexp 过滤」——
            //   光这一步 278~307ms (machineBrand=CAT 实测)。点目录里的品牌更慢 (叠加分类条件后 ~950ms)。
            //   改成先从字典 (104,331 行, 已按 brand+model 去重) 找出命中的 (brand, model)，
            //   再用 apps 的 (machine_brand, machine_model) 索引反查产品 id，同样语义只需 44ms。
            //   ⚠️ 只对字典里有列的 machine_brand / machine_model 这么做；
            //   model_name / engine_brand / engine_type 字典里没有，只能继续走 apps。
            var whereCore = $"""
                WHERE {queryPredicate}
                  AND (CAST(@oem_brand AS text) IS NULL OR EXISTS (SELECT 1 FROM catalog.oem_cross_references x WHERE x.oem_product_id=p.id
                    AND NOT EXISTS (SELECT 1 FROM public.xref_oem_brand b WHERE b.brand=x.oem_brand AND b.deleted_at IS NOT NULL)
                    AND regexp_replace(lower(x.oem_brand), '[^[:alnum:]]', '', 'g') LIKE '%' || @oem_brand || '%'))
                  AND CAST(@oem_no_2 AS text) IS NULL
                  AND (CAST(@oem_no_3 AS text) IS NULL OR EXISTS (SELECT 1 FROM catalog.oem_cross_references x WHERE x.oem_product_id=p.id
                    AND NOT EXISTS (SELECT 1 FROM public.xref_oem_brand b WHERE b.brand=x.oem_brand AND b.deleted_at IS NOT NULL)
                    AND regexp_replace(lower(x.oem_no_3), '[^[:alnum:]]', '', 'g') LIKE '%' || @oem_no_3 || '%'))
                  AND (CAST(@machine_brand AS text) IS NULL OR p.id IN (
                    SELECT a.oem_product_id FROM catalog.oem_machine_dictionary d
                    JOIN catalog.oem_machine_applications a ON a.machine_brand=d.machine_brand AND a.machine_model=d.machine_model
                    WHERE d.is_enabled AND regexp_replace(lower(d.machine_brand), '[^[:alnum:]]', '', 'g') LIKE '%' || @machine_brand || '%'))
                  AND (CAST(@machine_model AS text) IS NULL OR p.id IN (
                    SELECT a.oem_product_id FROM catalog.oem_machine_dictionary d
                    JOIN catalog.oem_machine_applications a ON a.machine_brand=d.machine_brand AND a.machine_model=d.machine_model
                    WHERE d.is_enabled AND regexp_replace(lower(d.machine_model), '[^[:alnum:]]', '', 'g') LIKE '%' || @machine_model || '%'))
                  AND (CAST(@model_name AS text) IS NULL OR EXISTS (SELECT 1 FROM catalog.oem_machine_applications a WHERE a.oem_product_id=p.id AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d WHERE d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled) AND regexp_replace(lower(a.model_name), '[^[:alnum:]]', '', 'g') LIKE '%' || @model_name || '%'))
                  AND (CAST(@engine_brand AS text) IS NULL OR EXISTS (SELECT 1 FROM catalog.oem_machine_applications a WHERE a.oem_product_id=p.id AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d WHERE d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled) AND regexp_replace(lower(a.engine_brand), '[^[:alnum:]]', '', 'g') LIKE '%' || @engine_brand || '%'))
                  AND (CAST(@engine_type AS text) IS NULL OR EXISTS (SELECT 1 FROM catalog.oem_machine_applications a WHERE a.oem_product_id=p.id AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d WHERE d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled) AND regexp_replace(lower(a.engine_type), '[^[:alnum:]]', '', 'g') LIKE '%' || @engine_type || '%'))
                  AND (CAST(@machine_category AS text) IS NULL OR p.id IN (
                    SELECT a.oem_product_id FROM catalog.oem_machine_dictionary d
                    JOIN catalog.oem_machine_applications a ON a.machine_brand=d.machine_brand AND a.machine_model=d.machine_model
                    WHERE d.is_enabled AND d.machine_category=@machine_category))
                  AND (CAST(@machine_name AS text) IS NULL OR p.id IN (
                    SELECT a.oem_product_id FROM catalog.oem_machine_dictionary d
                    JOIN catalog.oem_machine_applications a ON a.machine_brand=d.machine_brand AND a.machine_model=d.machine_model
                    -- ⚠️ 列的归一化必须与参数 NormalizeText 完全同口径: 参数去掉所有非字母数字并小写
                    --   ("Crawler tractor" -> "crawlertractor")。列若只 lower() 会保留空格 ("crawler tractor"),
                    --   等值比较恒 0 条 —— 450 个机型类型里 294 个含空格全废 (2026-12-14 实测)。
                    --   与文件中其它 LIKE 字段一致, 对列做 regexp_replace 去符号后比较。
                    WHERE d.is_enabled AND regexp_replace(lower(d.machine_name), '[^[:alnum:]]', '', 'g') = @machine_name))
                  AND (CAST(@type AS text) IS NULL OR regexp_replace(lower(p.product_category), '[^[:alnum:]]', '', 'g')=@type)
                """;
            var whereDim = $"""
                  AND (CAST(@d1 AS numeric) IS NULL OR catalog.spec_number(e.specs, 'd1') BETWEEN @d1 - @tolerance AND @d1 + @tolerance)
                  AND (CAST(@d2 AS numeric) IS NULL OR catalog.spec_number(e.specs, 'd2') BETWEEN @d2 - @tolerance AND @d2 + @tolerance)
                  AND (CAST(@d3 AS numeric) IS NULL OR catalog.spec_number(e.specs, 'd3') BETWEEN @d3 - @tolerance AND @d3 + @tolerance)
                  AND (CAST(@d4 AS numeric) IS NULL OR catalog.spec_number(e.specs, 'd4') BETWEEN @d4 - @tolerance AND @d4 + @tolerance)
                  AND (CAST(@h1 AS numeric) IS NULL OR catalog.spec_number(e.specs, 'h1') BETWEEN @h1 - @tolerance AND @h1 + @tolerance)
                  AND (CAST(@h2 AS numeric) IS NULL OR catalog.spec_number(e.specs, 'h2') BETWEEN @h2 - @tolerance AND @h2 + @tolerance)
                  AND (CAST(@h3 AS numeric) IS NULL OR catalog.spec_number(e.specs, 'h3') BETWEEN @h3 - @tolerance AND @h3 + @tolerance)
                  AND (CAST(@h4 AS numeric) IS NULL OR catalog.spec_number(e.specs, 'h4') BETWEEN @h4 - @tolerance AND @h4 + @tolerance)
                """;
            // 尺寸条件是否需要 specs (决定要不要 join overrides + LATERAL)
            var hasDimensionFilter = request.D1 is not null || request.D2 is not null || request.D3 is not null || request.D4 is not null
                || request.H1 is not null || request.H2 is not null || request.H3 is not null || request.H4 is not null;
            // ⚠️ C# 原始字符串 ("""...""") 的内容不含结尾换行 — 拼接时必须显式补 "\n",
            //   否则会出现 "...h1')FROM matched m" / "m.idLEFT JOIN" 这类语法错误 (2026-12-07 实测 500)。
            const string fromBase = "FROM catalog.oem_products p";
            const string fromSpecs = """
                LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id=p.id
                CROSS JOIN LATERAL (SELECT p.spec_payload || jsonb_strip_nulls(jsonb_build_object(
                    'd1',o.override_values->'d1','d2',o.override_values->'d2','d3',o.override_values->'d3','d4',o.override_values->'d4',
                    'h1',o.override_values->'h1','h2',o.override_values->'h2','h3',o.override_values->'h3','h4',o.override_values->'h4',
                    'media',o.override_values->'media','media_model',o.override_values->'mediaModel')) AS specs) e
                """;
            var whereForFilter = hasDimensionFilter ? whereCore + "\n" + whereDim : whereCore;
            var fromForFilter = hasDimensionFilter ? fromBase + "\n" + fromSpecs : fromBase;

            await using var countCommand = dataSource.CreateCommand("SELECT COUNT(*) " + fromForFilter + " " + whereForFilter);
            AddParameters(countCommand, filters, request, tolerance);
            var total = (long)(await countCommand.ExecuteScalarAsync(ct) ?? 0L);

            // WHY: 客户刷新/分享带 page 的链接（或加载更多越界）时，offset 可能已超过命中总数。
            //   原实现依旧执行 ORDER BY ... OFFSET 数十万行的明细查询，实测 page=99999 需 20s（并偶发 500），
            //   客户只能盯着「搜索中…」直到超时。总数已知后直接返回空页，不再跑明细查询。
            if (offset >= total)
            {
                return Results.Ok(new
                {
                    total,
                    page,
                    pageSize,
                    totalPages = (int)((total + pageSize - 1) / pageSize),
                    elapsedMs = stopwatch.ElapsedMilliseconds,
                    countMode = "exact",
                    hits = Array.Empty<object>()
                });
            }

            // WHY 先 MATERIALIZED 出命中产品 id 再排序:
            //   原写法 ORDER BY p.oem_no_1_normalized 会让 PG 走 oem_products 排序索引 + 半连接，
            //   过滤条件在 join filter 里逐条重算 → 实测 Rows Removed by Join Filter 1.45 亿行、18.2s
            //   (2026-12-07 走查: 点左侧机型分类「很久才出来」的根因)。
            var matchedCte = "WITH matched AS MATERIALIZED (SELECT p.id " + fromForFilter + "\n" + whereForFilter + ") ";
            var sql = """
                SELECT p.id, p.oem_no_1_normalized, p.oem_no_1_display,
                       COALESCE(o.override_values->>'productName1', p.product_name_candidates->>0, ''), COALESCE(p.product_category, ''),
                       e.specs->>'media',
                       (SELECT a.product_name_2 FROM catalog.oem_machine_applications a WHERE a.oem_product_id=p.id AND a.product_name_2 IS NOT NULL
                         AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d WHERE d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled)
                         ORDER BY a.id LIMIT 1),
                       COALESCE((SELECT jsonb_agg(jsonb_build_object('oemBrand',x.oem_brand,'oemNo3',x.oem_no_3,'oem2',NULL,'sortOrder',x.id,'machineType',NULL,'isPublished',true) ORDER BY x.id)
                                 FROM catalog.oem_cross_references x WHERE x.oem_product_id=p.id
                                   AND NOT EXISTS (SELECT 1 FROM public.xref_oem_brand b WHERE b.brand=x.oem_brand AND b.deleted_at IS NOT NULL)), '[]'::jsonb),
                       COALESCE((SELECT jsonb_agg(DISTINCT jsonb_build_object('machineBrand',a.machine_brand,'machineModel',a.machine_model,
                                   'modelName',a.model_name,'engineBrand',a.engine_brand,'engineType',a.engine_type,'machineCategory',d.machine_category))
                                 FROM catalog.oem_machine_applications a JOIN catalog.oem_machine_dictionary d
                                   ON d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled
                                 WHERE a.oem_product_id=p.id), '[]'::jsonb),
                       (SELECT i.image_key FROM catalog.oem_product_images i WHERE i.oem_product_id=p.id AND i.slot=1),
                       catalog.spec_number(e.specs, 'd1'), catalog.spec_number(e.specs, 'h1')
                """ + "\n" + """
                FROM matched m
                JOIN catalog.oem_products p ON p.id = m.id
                """ + "\n" + fromSpecs + "\n" + """
                ORDER BY p.oem_no_1_normalized LIMIT @limit OFFSET @offset
                """;
            // CTE 放在 select 之外拼接: 契约测试按 `var sql = """` 到 `+ from` 取 select 片段,
            //   保持 select 列表连续, 不把过滤条件塞进 select 中间。
            sql = matchedCte + sql;
            await using var command = dataSource.CreateCommand(sql);
            AddParameters(command, filters, request, tolerance);
            command.Parameters.AddWithValue("limit", pageSize);
            command.Parameters.AddWithValue("offset", offset);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var hits = new List<object>();
            while (await reader.ReadAsync(ct))
            {
                var imageKey = reader.IsDBNull(9) ? null : reader.GetString(9);
                var displayNo1 = reader.GetString(2);
                var name1 = reader.GetString(3);
                var oemList = ReadJson(reader, 7);
                var machineList = ReadJson(reader, 8);
                // 🔧 fix(2026-12-14 用户体验): 回填「命中依据」。
                //   WHY: 用户按 PIUSI 搜索 → 卡片只显示产品名，命中的 PIUSI 只在详情页下方
                //       "替代 OEM" 表格里 → 客户判定「这站没收录 PIUSI」并离开。
                //   命中项必须在结果里可见，否则搜索结果无法被客户核对。
                //   仅在当前页已取回的 JSON 上做字符串判断，不产生额外 SQL / 额外往返。
                var matches = BuildMatches(filters, request, displayNo1, name1, oemList, machineList);
                hits.Add(new
                {
                    key = reader.GetString(1),
                    productId = reader.GetInt64(0),
                    oemNo1Display = displayNo1,
                    productName1 = name1,
                    productName2 = reader.IsDBNull(6) ? null : reader.GetString(6),
                    type = reader.GetString(4),
                    media = reader.IsDBNull(5) ? null : reader.GetString(5),
                    primaryImageKey = imageKey,
                    primaryImageUrl = imageKey is null ? null : $"/api/public/images/{imageKey}",
                    oemList,
                    machineList,
                    matches,
                    crossReferenceCount = oemList.GetArrayLength(),
                    d1Mm = reader.IsDBNull(10) ? null : reader.GetDecimal(10).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    h1Mm = reader.IsDBNull(11) ? null : reader.GetDecimal(11).ToString(System.Globalization.CultureInfo.InvariantCulture)
                });
            }

            return Results.Ok(new { total, page, pageSize, totalPages = (int)((total + pageSize - 1) / pageSize), elapsedMs = stopwatch.ElapsedMilliseconds, countMode = "exact", hits });
        }).WithName("PublicOemCatalogSearch").WithOpenApi().RequireRateLimiting("search");

        group.MapGet("/typeahead", async (string? field, string? q, NpgsqlDataSource dataSource, CancellationToken ct) =>
        {
            var query = NormalizeText(q);
            if (query is null || query.Length < 2) return Results.Ok(new { count = 0, items = Array.Empty<string>() });
            var sql = field switch
            {
                "oem-brand" => OemTypeaheadSql("oem_brand"),
                "oem-no2" => null, // 原始正式数据没有 OEM 2 列，不从旧测试产品表补值。
                "oem-no3" => OemTypeaheadSql("oem_no_3"),
                "machine-brand" => MachineDictionaryTypeaheadSql("machine_brand"),
                "machine-model" => MachineDictionaryTypeaheadSql("machine_model"),
                "model-name" => MachineTypeaheadSql("model_name"),
                "engine-brand" => MachineTypeaheadSql("engine_brand"),
                "engine-type" => MachineTypeaheadSql("engine_type"),
                _ => null
            };
            if (sql is null)
            {
                if (field == "oem-no2") return Results.Ok(new { count = 0, items = Array.Empty<string>() });
                return Results.BadRequest(new { code = "INVALID_TYPEAHEAD_FIELD" });
            }
            await using var command = dataSource.CreateCommand(sql);
            command.Parameters.AddWithValue("query", query);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var items = new List<string>();
            while (await reader.ReadAsync(ct)) items.Add(reader.GetString(0));
            return Results.Ok(new { count = items.Count, items });
        }).WithName("PublicOemCatalogTypeahead").WithOpenApi().RequireRateLimiting("search");

        group.MapGet("/products/{**oemNo1}", async (
            string oemNo1, NpgsqlDataSource dataSource, [FromServices] OemCatalogImageService images, CancellationToken ct) =>
        {
            var requested = Uri.UnescapeDataString(oemNo1 ?? string.Empty);
            var compact = NormalizeOem(requested);
            if (compact is null)
                return Results.BadRequest(new { code = "OEM_NO_1_REQUIRED", detail = "OEM NO 1 不能为空" });

            const string sql = """
                SELECT p.id, p.oem_no_1_display,
                       COALESCE(o.override_values->>'productName1', p.product_name_candidates->>0),
                       COALESCE(
                         o.override_values->>'productName2',
                         (SELECT a.product_name_2 FROM catalog.oem_machine_applications a WHERE a.oem_product_id=p.id AND a.product_name_2 IS NOT NULL
                           AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d WHERE d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled)
                           ORDER BY a.id LIMIT 1)),
                       COALESCE(p.product_category, ''),
                       p.spec_payload || jsonb_strip_nulls(jsonb_build_object(
                         'd1',o.override_values->'d1','d2',o.override_values->'d2','d3',o.override_values->'d3','d4',o.override_values->'d4',
                         'h1',o.override_values->'h1','h2',o.override_values->'h2','h3',o.override_values->'h3','h4',o.override_values->'h4',
                         'd7',o.override_values->'d7','d8',o.override_values->'d8','media',o.override_values->'media','media_model',o.override_values->'mediaModel',
                         'seal_material',o.override_values->'sealingMaterial','efficiency_1',o.override_values->'efficiency1','efficiency_2',o.override_values->'efficiency2',
                         'no_check_valves',o.override_values->'noCheckValves','no_bypass_valves',o.override_values->'noBypassValves',
                         'bypass_valve_lr',o.override_values->'bypassValveLr','bypass_valve_hr',o.override_values->'bypassValveHr',
                         'bypass_pressure',o.override_values->'bypassPressure','collapse_pressure_bar',o.override_values->'collapsePressureBar',
                         'temp_range',o.override_values->'tempRange','qty_per_carton',o.override_values->'qtyPerCarton',
                         'weight_kgs',o.override_values->'weightKgs','carton_length_mm',o.override_values->'cartonLengthMm',
                         'carton_width_mm',o.override_values->'cartonWidthMm','carton_height_mm',o.override_values->'cartonHeightMm',
                         'volume_per_carton_m3',o.override_values->'volumePerCartonM3','remark',o.override_values->'remark')),
                       COALESCE((SELECT jsonb_agg(jsonb_build_object('id',x.id,'productName1',x.product_name_1,'oemBrand',x.oem_brand,'oemNo3',x.oem_no_3) ORDER BY x.id)
                                 FROM catalog.oem_cross_references x WHERE x.oem_product_id=p.id
                                   AND NOT EXISTS (SELECT 1 FROM public.xref_oem_brand b WHERE b.brand=x.oem_brand AND b.deleted_at IS NOT NULL)), '[]'::jsonb),
                       COALESCE((SELECT jsonb_agg(jsonb_build_object(
                           'id',app.id,'machineBrand',app.machine_brand,'machineModel',app.machine_model,'modelName',app.model_name,
                           'engineBrand',app.engine_brand,'engineType',app.engine_type,'engineEnergy',app.engine_energy,
                           'productionDateStart',app.production_date,'power',app.power,'engineModel',app.engine_model) ORDER BY app.id)
                                 FROM (SELECT a.* FROM catalog.oem_machine_applications a WHERE a.oem_product_id=p.id
                                   AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d WHERE d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled)
                                   ORDER BY a.id LIMIT 50) app), '[]'::jsonb),
                       (SELECT COUNT(*) FROM catalog.oem_machine_applications a WHERE a.oem_product_id=p.id
                         AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d WHERE d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled)),
                       o.override_values->>'oem2',
                       COALESCE(o.override_values->>'remark', p.spec_payload->>'remark')
                FROM catalog.oem_products p
                LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id=p.id
                WHERE regexp_replace(upper(p.oem_no_1_normalized), '[^[:alnum:]]', '', 'g')=@oem
                   OR (NOT EXISTS (SELECT 1 FROM catalog.oem_products direct
                       WHERE regexp_replace(upper(direct.oem_no_1_normalized), '[^[:alnum:]]', '', 'g')=@oem)
                    AND EXISTS (SELECT 1 FROM catalog.oem_cross_references x WHERE x.oem_product_id=p.id
                       AND NOT EXISTS (SELECT 1 FROM public.xref_oem_brand b WHERE b.brand=x.oem_brand AND b.deleted_at IS NOT NULL)
                       AND regexp_replace(upper(x.oem_no_3), '[^[:alnum:]]', '', 'g')=@oem)
                   )
                ORDER BY CASE WHEN regexp_replace(upper(p.oem_no_1_normalized), '[^[:alnum:]]', '', 'g')=@oem THEN 0 ELSE 1 END,
                         p.oem_no_1_normalized
                LIMIT 2;
                """;
            await using var command = dataSource.CreateCommand(sql);
            command.Parameters.AddWithValue("oem", compact);
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                return Results.NotFound(new { code = "OEM_CATALOG_PRODUCT_NOT_FOUND", detail = "未找到该 OEM NO 1 目录记录" });
            var id = reader.GetInt64(0);
            var display = reader.GetString(1);
            var name1 = reader.IsDBNull(2) ? null : reader.GetString(2);
            var name2 = reader.IsDBNull(3) ? null : reader.GetString(3);
            var category = reader.GetString(4);
            var specs = ReadJson(reader, 5);
            var crossReferences = ReadJson(reader, 6);
            var applications = ReadJson(reader, 7);
            var applicationCount = reader.GetInt64(8);
            var oem2 = reader.IsDBNull(9) ? null : reader.GetString(9);
            var remark = reader.IsDBNull(10) ? null : reader.GetString(10);
            if (await reader.ReadAsync(ct))
                return Results.Conflict(new { code = "OEM_CATALOG_OEM_ALIAS_AMBIGUOUS", detail = "该编号忽略分隔符后对应多个目录记录，请使用完整 OEM NO 1" });
            await reader.DisposeAsync();
            var imageRows = await images.ListAsync(display, ct);

            return Results.Ok(new
            {
                id, oemNoDisplay = display, oem2, productName1 = name1, productName2 = name2,
                type = category, remark,
                d1Mm = SpecNumberAny(specs, "d1"), d2Mm = SpecNumberAny(specs, "d2"),
                d3Mm = SpecNumberAny(specs, "d3"), d4Mm = SpecNumberAny(specs, "d4"),
                h1Mm = SpecNumberAny(specs, "h1"), h2Mm = SpecNumberAny(specs, "h2"),
                h3Mm = SpecNumberAny(specs, "h3"), h4Mm = SpecNumberAny(specs, "h4"),
                d7Thread = ReadSpecText(specs, "d7"), d8Thread = ReadSpecText(specs, "d8"),
                // WHY: 历史 ETL 规格键与新手工建档键名不同（temperature_range/temp_range、δ_collapse_pressure/collapse_pressure_bar、
                //   bypass_valve_setting_lr/bypass_valve_lr），这里按别名统一读取，避免公开详情页有值却显示「—」。
                noCheckValves = SpecIntAny(specs, "no_check_valves"),
                noBypassValves = SpecIntAny(specs, "no_bypass_valves"),
                noCheckValvesRaw = (string?)null, noBypassValvesRaw = (string?)null,
                media = ReadSpecText(specs, "media"), mediaModel = ReadSpecText(specs, "media_model"),
                bypassValveLr = SpecNumberAny(specs, "bypass_valve_lr", "bypass_valve_setting_lr"),
                bypassValveHr = SpecNumberAny(specs, "bypass_valve_hr", "bypass_valve_setting_hr"),
                efficiency1 = ReadSpecText(specs, "efficiency_1"), efficiency2 = ReadSpecText(specs, "efficiency_2"),
                bypassPressure = SpecNumberAny(specs, "bypass_pressure"),
                collapsePressureBar = SpecNumberAny(specs, "collapse_pressure_bar", "δ_collapse_pressure"),
                bypassValveLrRaw = (string?)null, bypassValveHrRaw = (string?)null, bypassPressureRaw = (string?)null, collapsePressureBarRaw = (string?)null,
                sealingMaterial = ReadSpecText(specs, "seal_material"),
                tempRange = SpecTextAny(specs, "temp_range", "temperature_range"),
                qtyPerCarton = SpecIntAny(specs, "qty_per_carton"),
                weightKgs = SpecNumberAny(specs, "weight_kgs"),
                cartonLengthMm = SpecNumberAny(specs, "carton_length_mm"),
                cartonWidthMm = SpecNumberAny(specs, "carton_width_mm"),
                cartonHeightMm = SpecNumberAny(specs, "carton_height_mm"),
                volumePerCartonM3 = SpecNumberAny(specs, "volume_per_carton_m3"),
                crossReferences, machineApplications = applications, machineApplicationCount = applicationCount,
                images = imageRows.Select(image => new
                {
                    image.Slot, image.ImageKey, image.ImageUrl, isPrimary = image.Slot == 1,
                    oemNo3 = (string?)null, imageRole = image.Slot == 1 ? "primary" : "secondary", showDimension = false
                })
            });
        }).WithName("PublicOemCatalogProductDetail").WithOpenApi().RequireRateLimiting("public");

        group.MapGet("/applications/{**oemNo1}", async (
            string oemNo1, int page, int pageSize, NpgsqlDataSource dataSource, CancellationToken ct) =>
        {
            var compact = NormalizeOem(Uri.UnescapeDataString(oemNo1 ?? string.Empty));
            if (compact is null) return Results.BadRequest(new { code = "OEM_NO_1_REQUIRED" });
            var normalizedPage = Math.Clamp(page, 1, 100_000);
            var normalizedPageSize = Math.Clamp(pageSize == 0 ? 50 : pageSize, 1, 200);
            // 与详情接口使用相同的 OEM1 / OEM3 解析规则；不能在别名冲突时静默挑一个产品。
            const string resolveSql = """
                SELECT p.id
                FROM catalog.oem_products p
                WHERE regexp_replace(upper(p.oem_no_1_normalized), '[^[:alnum:]]', '', 'g')=@oem
                   OR EXISTS (SELECT 1 FROM catalog.oem_cross_references x WHERE x.oem_product_id=p.id
                       AND NOT EXISTS (SELECT 1 FROM public.xref_oem_brand b WHERE b.brand=x.oem_brand AND b.deleted_at IS NOT NULL)
                       AND regexp_replace(upper(x.oem_no_3), '[^[:alnum:]]', '', 'g')=@oem)
                ORDER BY CASE WHEN regexp_replace(upper(p.oem_no_1_normalized), '[^[:alnum:]]', '', 'g')=@oem THEN 0 ELSE 1 END,
                         p.oem_no_1_normalized
                LIMIT 2
                """;
            var candidateIds = new List<long>(2);
            await using (var resolve = dataSource.CreateCommand(resolveSql))
            {
                resolve.Parameters.AddWithValue("oem", compact);
                await using var resolver = await resolve.ExecuteReaderAsync(ct);
                while (await resolver.ReadAsync(ct)) candidateIds.Add(resolver.GetInt64(0));
            }
            if (candidateIds.Count == 0)
                return Results.NotFound(new { code = "OEM_CATALOG_PRODUCT_NOT_FOUND", detail = "未找到该 OEM NO 1 目录记录" });
            if (candidateIds.Count > 1)
                return Results.Conflict(new { code = "OEM_CATALOG_OEM_ALIAS_AMBIGUOUS", detail = "该编号忽略分隔符后对应多个目录记录，请使用完整 OEM NO 1" });

            const string sql = """
                SELECT a.id, jsonb_build_object('id',a.id,'machineBrand',a.machine_brand,'machineModel',a.machine_model,
                    'modelName',a.model_name,'engineBrand',a.engine_brand,'engineType',a.engine_type,'engineEnergy',a.engine_energy,
                    'productionDateStart',a.production_date,'power',a.power,'engineModel',a.engine_model),
                    COUNT(*) OVER() AS total
                FROM catalog.oem_machine_applications a JOIN catalog.oem_products p ON p.id=a.oem_product_id
                WHERE EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d WHERE d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled)
                  AND p.id = @product_id
                ORDER BY a.id LIMIT @limit OFFSET @offset
                """;
            await using var command = dataSource.CreateCommand(sql);
            command.Parameters.AddWithValue("product_id", candidateIds[0]);
            command.Parameters.AddWithValue("limit", normalizedPageSize);
            command.Parameters.AddWithValue("offset", (normalizedPage - 1) * normalizedPageSize);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var items = new List<JsonElement>();
            long total = 0;
            while (await reader.ReadAsync(ct)) { items.Add(ReadJson(reader, 1)); total = reader.GetInt64(2); }
            return Results.Ok(new { page = normalizedPage, pageSize = normalizedPageSize, total, items });
        }).WithName("PublicOemCatalogProductApplications").WithOpenApi().RequireRateLimiting("public");

        return app;
    }

    // 🔧 fix(2026-12-07 走查 P0): 模糊匹配类条件在 SQL 里都对**列**做了
    //   regexp_replace(lower(col), '[^[:alnum:]]', '', 'g'), 但参数一直是原样传入。
    //   于是含空格/连字符的输入永远匹配不上 —— 生产库 3,960 个品牌里 653 个含空格,
    //   点 JOHN DEERE / NEW HOLLAND / CASE IH 全部返回 0 条 (实测: 未归一化 0 条, 归一化后 916 条)。
    //   这就是用户报的"点很多目录都没有任何数据"的另一半原因。
    //   统一: 凡是走 LIKE 的字段, 参数必须做与列一致的归一化。
    internal static Dictionary<string, string?> Normalize(CatalogSearchRequest request) => new()
    {
        ["q"] = NormalizeLoose(request.Q), ["oemBrand"] = NormalizeLoose(request.OemBrand),
        ["oemNo2"] = NormalizeText(request.OemNo2), ["oemNo3"] = NormalizeLoose(request.OemNo3),
        ["machineBrand"] = NormalizeLoose(request.MachineBrand), ["machineModel"] = NormalizeLoose(request.MachineModel),
        ["modelName"] = NormalizeLoose(request.ModelName), ["engineBrand"] = NormalizeLoose(request.EngineBrand),
                ["engineType"] = NormalizeLoose(request.EngineType), ["type"] = NormalizeLoose(request.Type),
                ["machineCategory"] = NormalizeText(request.MachineCategory)?.ToLowerInvariant(),
                // 🔧 fix(2026-12-07 走查): 目录二级导航是真实机型类型 (machine_name), 需要能按类型精确过滤
                ["machineName"] = NormalizeText(request.MachineName)
    };

    /// <summary>
    /// 与 SQL 侧 regexp_replace(lower(col), '[^[:alnum:]]', '', 'g') 对齐的归一化:
    /// 去空格、连字符、点号等一切非字母数字字符。中文等 Unicode 字母数字保留 (PG 的 [:alnum:] 同样包含)。
    /// </summary>
    public static string? NormalizeLoose(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim().ToLowerInvariant();
        var buffer = new System.Text.StringBuilder(trimmed.Length);
        foreach (var ch in trimmed)
            if (char.IsLetterOrDigit(ch)) buffer.Append(ch);
        return buffer.Length == 0 ? null : buffer.ToString();
    }

    private static string? NormalizeText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = new string(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        return normalized.Length == 0 ? null : normalized;
    }

    private static string? NormalizeOem(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = new string(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        return normalized.Length == 0 ? null : normalized;
    }

    /// <summary>
    /// 计算「这条结果为什么出现在本次搜索里」—— 命中依据（2026-12-14 用户体验修复）。
    /// 口径与 SQL 完全一致：列值经 NormalizeLoose 后 Contains(已归一化的输入)，
    /// 即 SQL 的 regexp_replace(lower(col),'[^[:alnum:]]','','g') LIKE '%'||@param||'%'。
    /// 只在当前页（≤100 条）已取回的 oemList/machineList 上判断，不新增任何 SQL 或往返。
    /// </summary>
    internal static List<SearchMatch> BuildMatches(
        IReadOnlyDictionary<string, string?> filters,
        CatalogSearchRequest request,
        string oemNo1Display,
        string productName1,
        JsonElement oemList,
        JsonElement machineList)
    {
        const int maxMatches = 3;
        var matches = new List<SearchMatch>(maxMatches);

        void Add(string field, string label, string? value, string? originalQuery)
        {
            if (matches.Count >= maxMatches || string.IsNullOrWhiteSpace(value)) return;
            if (matches.Any(m => m.Field == field && string.Equals(m.Value, value, StringComparison.OrdinalIgnoreCase))) return;
            matches.Add(new SearchMatch(field, label, value, (originalQuery ?? string.Empty).Trim()));
        }

        static bool Contains(string? column, string? normalizedNeedle)
            => !string.IsNullOrEmpty(normalizedNeedle)
               && NormalizeLoose(column) is { } loose
               && loose.Contains(normalizedNeedle, StringComparison.Ordinal);

        static string? Prop(JsonElement element, string name)
            => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
               && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

        // 1) 8 字段显式筛选 —— 客户点的是哪个框，卡片就该回显哪个字段
        var oemBrand = filters.GetValueOrDefault("oemBrand");
        var oemNo3 = filters.GetValueOrDefault("oemNo3");
        if (oemBrand is not null || oemNo3 is not null)
        {
            foreach (var xref in oemList.EnumerateArray())
            {
                var brand = Prop(xref, "oemBrand");
                var no3 = Prop(xref, "oemNo3");
                if (Contains(brand, oemBrand)) Add("oemBrand", "OEM Brand", brand, request.OemBrand);
                if (Contains(no3, oemNo3)) Add("oemNo3", "OEM 3", no3, request.OemNo3);
            }
        }

        var machineFilters = new (string Filter, string Property, string Label, string? Query)[]
        {
            ("machineBrand", "machineBrand", "Machine Brand", request.MachineBrand),
            ("machineModel", "machineModel", "Machine Model", request.MachineModel),
            ("modelName", "modelName", "Model Name", request.ModelName),
            ("engineBrand", "engineBrand", "Engine Brand", request.EngineBrand),
            ("engineType", "engineType", "Engine Type", request.EngineType)
        };
        foreach (var (filter, property, label, query) in machineFilters)
        {
            var needle = filters.GetValueOrDefault(filter);
            if (needle is null) continue;
            foreach (var app in machineList.EnumerateArray())
            {
                var value = Prop(app, property);
                if (Contains(value, needle)) Add(filter, label, value, query);
            }
        }

        // 2) 全局关键词 q —— 与 SQL 的 4 个 UNION 分支同序：产品 → 交叉引用 → 机型
        var keyword = filters.GetValueOrDefault("q");
        if (keyword is not null)
        {
            if (Contains(oemNo1Display, keyword)) Add("oemNo1", "OEM NO.1", oemNo1Display, request.Q);
            if (Contains(productName1, keyword)) Add("productName1", "Product Name 1", productName1, request.Q);
            foreach (var xref in oemList.EnumerateArray())
            {
                var brand = Prop(xref, "oemBrand");
                var no3 = Prop(xref, "oemNo3");
                if (Contains(brand, keyword)) Add("oemBrand", "OEM Brand", brand, request.Q);
                if (Contains(no3, keyword)) Add("oemNo3", "OEM 3", no3, request.Q);
            }
            foreach (var app in machineList.EnumerateArray())
            {
                foreach (var (property, label) in new[]
                {
                    ("machineBrand", "Machine Brand"), ("machineModel", "Machine Model"),
                    ("modelName", "Model Name"), ("engineBrand", "Engine Brand"), ("engineType", "Engine Type")
                })
                {
                    var value = Prop(app, property);
                    if (Contains(value, keyword)) Add(property, label, value, request.Q);
                }
            }
        }

        // 3) 品类 / 机型分类 —— 等值语义，命中即整个分类
        if (filters.GetValueOrDefault("type") is { } type && NormalizeLoose(request.Type) == type)
            Add("type", "Type", request.Type, request.Type);
        if (filters.GetValueOrDefault("machineCategory") is { } category)
        {
            foreach (var app in machineList.EnumerateArray())
            {
                var value = Prop(app, "machineCategory");
                if (NormalizeLoose(value) != category) continue;
                Add("machineCategory", "Machine Category", request.MachineCategory, request.MachineCategory);
                break;
            }
        }
        return matches;
    }

    // ADR #99: ReadSpecText/SpecNumberAny/SpecIntAny/SpecTextAny/ReadJson 已抽至 Services/CatalogSpecJson 共享。

    private static string OemTypeaheadSql(string column) => $"""
        SELECT DISTINCT x.{column}
        FROM catalog.oem_cross_references x
        WHERE x.{column} IS NOT NULL
          AND NOT EXISTS (SELECT 1 FROM public.xref_oem_brand b WHERE b.brand=x.oem_brand AND b.deleted_at IS NOT NULL)
          AND regexp_replace(lower(x.{column}), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'
        ORDER BY x.{column}
        LIMIT 20;
        """;

    private static string MachineTypeaheadSql(string column) => $"""
        SELECT DISTINCT a.{column}
        FROM catalog.oem_machine_applications a
        JOIN catalog.oem_machine_dictionary d
          ON d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled
        WHERE a.{column} IS NOT NULL
          AND regexp_replace(lower(a.{column}), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'
        ORDER BY a.{column}
        LIMIT 20;
        """;

    // WHY 机型品牌/型号联想直接读字典表 (2026-12-07 实测):
    //   字典就是 (brand, model) 的去重集合 (104,331 行)，apps 是逐条应用 (709,843 行)。
    //   走 apps 需要扫 70 万行再 DISTINCT，machine-brand 联想 480ms / machine-model 356ms；
    //   直接读字典 66ms，且候选集完全一致 (字典行来自 apps, 且同样要求 is_enabled)。
    //   ⚠️ model_name / engine_brand / engine_type 字典里没有列，仍走 MachineTypeaheadSql。
    private static string MachineDictionaryTypeaheadSql(string column) => $"""
        SELECT DISTINCT d.{column}
        FROM catalog.oem_machine_dictionary d
        WHERE d.is_enabled
          AND d.{column} IS NOT NULL
          AND regexp_replace(lower(d.{column}), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'
        ORDER BY d.{column}
        LIMIT 20;
        """;

    private static void AddParameters(NpgsqlCommand command, IReadOnlyDictionary<string, string?> filters,
        CatalogSearchRequest request, int tolerance)
    {
        foreach (var filter in filters)
        {
            // 空全局关键词不参与 SQL；避免为未引用的 @q 绑定参数。
            if (filter.Key == "q" && filter.Value is null) continue;
            command.Parameters.AddWithValue(filter.Key switch
            {
                "oemBrand" => "oem_brand", "oemNo2" => "oem_no_2", "oemNo3" => "oem_no_3",
                "machineBrand" => "machine_brand", "machineModel" => "machine_model", "modelName" => "model_name",
                "engineBrand" => "engine_brand", "engineType" => "engine_type", "machineCategory" => "machine_category",
                // SQL 里用的是 @machine_name (下划线), 键是 machineName — 漏映射会直接 Npgsql 参数不存在 500
                "machineName" => "machine_name", _ => filter.Key
            }, NpgsqlDbType.Text, (object?)filter.Value ?? DBNull.Value);
        }
        command.Parameters.AddWithValue("tolerance", tolerance);
        command.Parameters.AddWithValue("d1", NpgsqlDbType.Numeric, (object?)request.D1 ?? DBNull.Value);
        command.Parameters.AddWithValue("d2", NpgsqlDbType.Numeric, (object?)request.D2 ?? DBNull.Value);
        command.Parameters.AddWithValue("d3", NpgsqlDbType.Numeric, (object?)request.D3 ?? DBNull.Value);
        command.Parameters.AddWithValue("d4", NpgsqlDbType.Numeric, (object?)request.D4 ?? DBNull.Value);
        command.Parameters.AddWithValue("h1", NpgsqlDbType.Numeric, (object?)request.H1 ?? DBNull.Value);
        command.Parameters.AddWithValue("h2", NpgsqlDbType.Numeric, (object?)request.H2 ?? DBNull.Value);
        command.Parameters.AddWithValue("h3", NpgsqlDbType.Numeric, (object?)request.H3 ?? DBNull.Value);
        command.Parameters.AddWithValue("h4", NpgsqlDbType.Numeric, (object?)request.H4 ?? DBNull.Value);
    }
}

public sealed record CatalogSearchRequest(
    string? Q = null, int Page = 1, int PageSize = 20, int Tolerance = 5,
    string? Type = null, string? MachineCategory = null, string? OemBrand = null, string? OemNo2 = null, string? OemNo3 = null,
    string? MachineBrand = null, string? MachineModel = null, string? ModelName = null,
    string? EngineBrand = null, string? EngineType = null,
    // 🔧 fix(2026-12-07 走查): 机型类型 (machine_name, 450 种真实取值) — 目录二级导航点选即用它过滤
    string? MachineName = null,
    decimal? D1 = null, decimal? D2 = null, decimal? D3 = null, decimal? D4 = null,
    decimal? H1 = null, decimal? H2 = null, decimal? H3 = null, decimal? H4 = null);

/// <summary>
/// 公开搜索结果里的单条命中依据：哪个字段、哪个原值命中了本次查询。
/// WHY (2026-12-14): 客户搜 PIUSI 后需要在结果卡片上立刻核对「我的号被收录了」，
///   而不是翻到详情页底部的替代 OEM 表格才发现。Field 与 8 字段 key 同名，前端可直接复用。
/// Value 是命中列的原值（保留大小写/符号，供客户核对），Query 是客户输入的原始文本。
/// </summary>
public sealed record SearchMatch(string Field, string Label, string Value, string Query);
