using System.Globalization;
using System.Text.Json;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using NpgsqlTypes;
using SakuraFilter.Etl.Staging;
using SakuraFilter.Core.DTOs;
using SakuraFilter.Api.Services;

namespace SakuraFilter.Api.Endpoints;

/// <summary>
/// OEM NO 1 锚点目录的后台核验接口。只读 catalog schema，不依赖尚未提供的 MR.1。
/// </summary>
public static class AdminOemCatalogEndpoints
{
    public static IEndpointRouteBuilder MapAdminOemCatalogEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/oem-catalog").WithTags("AdminOemCatalog")
            .RequireAuthorization("Admin");

        group.MapGet("/summary", async (NpgsqlDataSource dataSource, CancellationToken ct) =>
        {
            const string sql = """
                SELECT
                    (SELECT batch_id FROM catalog.oem_import_runs
                     WHERE status = 'completed' ORDER BY finished_at DESC NULLS LAST, batch_id DESC LIMIT 1),
                    (SELECT COUNT(*) FROM catalog.oem_products),
                    (SELECT COUNT(*) FROM catalog.oem_products WHERE spec_payload <> '{}'::jsonb),
                    (SELECT COUNT(*) FROM catalog.oem_cross_references),
                    (SELECT COUNT(*) FROM catalog.oem_machine_applications),
                    (SELECT COUNT(*) FROM catalog.oem_mr1_mappings WHERE ended_at IS NULL);
                """;
            await using var command = dataSource.CreateCommand(sql);
            await using var reader = await command.ExecuteReaderAsync(ct);
            await reader.ReadAsync(ct);

            return Results.Ok(new
            {
                lastPublishedBatchId = reader.IsDBNull(0) ? (long?)null : reader.GetInt64(0),
                oemProductCount = reader.GetInt64(1),
                productWithSpecCount = reader.GetInt64(2),
                crossReferenceCount = reader.GetInt64(3),
                machineApplicationCount = reader.GetInt64(4),
                activeMr1MappingCount = reader.GetInt64(5)
            });
        }).WithName("AdminOemCatalogSummary").WithOpenApi();

        group.MapGet("/products", async (
            string? q,
            int page,
            int pageSize,
            NpgsqlDataSource dataSource,
            CancellationToken ct) =>
        {
            var normalizedPage = Math.Clamp(page, 1, 100_000);
            var normalizedPageSize = Math.Clamp(pageSize == 0 ? 50 : pageSize, 1, 100);
            var offset = (normalizedPage - 1) * normalizedPageSize;
            var query = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
            const string countSql = """
                SELECT COUNT(*)
                FROM catalog.oem_products p
                WHERE @query IS NULL
                   OR p.oem_no_1_normalized ILIKE '%' || @query || '%'
                   OR p.oem_no_1_display ILIKE '%' || @query || '%'
                   OR p.product_name_candidates::text ILIKE '%' || @query || '%';
                """;
            await using var countCommand = dataSource.CreateCommand(countSql);
            AddSearchParameter(countCommand, query);
            var total = (long)(await countCommand.ExecuteScalarAsync(ct) ?? 0L);

            const string itemsSql = """
                WITH filtered AS (
                    SELECT p.id, p.oem_no_1_normalized, p.oem_no_1_display, p.product_name_candidates,
                           p.spec_conflict_field_count, p.source_batch_id, p.updated_at
                    FROM catalog.oem_products p
                    WHERE @query IS NULL
                       OR p.oem_no_1_normalized ILIKE '%' || @query || '%'
                       OR p.oem_no_1_display ILIKE '%' || @query || '%'
                       OR p.product_name_candidates::text ILIKE '%' || @query || '%'
                    ORDER BY p.oem_no_1_normalized
                    LIMIT @limit OFFSET @offset
                )
                SELECT p.oem_no_1_normalized, p.oem_no_1_display, p.product_name_candidates,
                       p.spec_conflict_field_count, p.source_batch_id, p.updated_at,
                       (SELECT COUNT(*) FROM catalog.oem_cross_references x WHERE x.oem_product_id = p.id),
                       (SELECT COUNT(*) FROM catalog.oem_machine_applications a WHERE a.oem_product_id = p.id),
                       (SELECT m.mr1 FROM catalog.oem_mr1_mappings m
                        WHERE m.oem_product_id = p.id AND m.ended_at IS NULL LIMIT 1)
                FROM filtered p;
                """;
            await using var command = dataSource.CreateCommand(itemsSql);
            AddSearchParameter(command, query);
            command.Parameters.AddWithValue("limit", normalizedPageSize);
            command.Parameters.AddWithValue("offset", offset);
            await using var reader = await command.ExecuteReaderAsync(ct);

            var items = new List<object>();
            while (await reader.ReadAsync(ct))
            {
                items.Add(new
                {
                    oemNo1 = reader.GetString(0),
                    oemNo1Display = reader.GetString(1),
                    productNameCandidates = ReadJson(reader, 2),
                    specConflictFieldCount = reader.GetInt32(3),
                    sourceBatchId = reader.GetInt64(4),
                    updatedAt = reader.GetDateTime(5),
                    crossReferenceCount = reader.GetInt64(6),
                    machineApplicationCount = reader.GetInt64(7),
                    activeMr1 = reader.IsDBNull(8) ? null : reader.GetString(8)
                });
            }

            return Results.Ok(new { page = normalizedPage, pageSize = normalizedPageSize, total, items });
        }).WithName("AdminOemCatalogProducts").WithOpenApi();

        group.MapGet("/product-management/typeahead", async (
            string? field,
            string? q,
            NpgsqlDataSource dataSource,
            CancellationToken ct) =>
        {
            var query = NormalizeManagementSearch(q);
            if (query is null || query.Length < 2)
                return Results.Ok(new { items = Array.Empty<string>() });

            var sql = field?.Trim() switch
            {
                "oemNo1" => """
                    SELECT DISTINCT oem_no_1_display,
                           CASE WHEN regexp_replace(lower(oem_no_1_display), '[^[:alnum:]]', '', 'g') LIKE @query || '%' THEN 0 ELSE 1 END AS prefix_rank
                    FROM catalog.oem_products
                    WHERE regexp_replace(lower(oem_no_1_display), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'
                    ORDER BY prefix_rank, oem_no_1_display
                    LIMIT 20;
                    """,
                "productName1" => """
                    SELECT DISTINCT candidate,
                           CASE WHEN regexp_replace(lower(candidate), '[^[:alnum:]]', '', 'g') LIKE @query || '%' THEN 0 ELSE 1 END AS prefix_rank
                    FROM catalog.oem_products p
                    LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id = p.id
                    CROSS JOIN LATERAL jsonb_array_elements_text(
                        CASE WHEN o.override_values->>'productName1' IS NOT NULL
                             THEN jsonb_build_array(o.override_values->>'productName1')
                             ELSE p.product_name_candidates END) AS candidate
                    WHERE regexp_replace(lower(candidate), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'
                    ORDER BY prefix_rank, candidate
                    LIMIT 20;
                    """,
                "productName2" => """
                    SELECT DISTINCT product_name_2,
                           CASE WHEN regexp_replace(lower(product_name_2), '[^[:alnum:]]', '', 'g') LIKE @query || '%' THEN 0 ELSE 1 END AS prefix_rank
                    FROM catalog.oem_machine_applications
                    WHERE product_name_2 IS NOT NULL
                      AND regexp_replace(lower(product_name_2), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'
                    ORDER BY prefix_rank, product_name_2
                    LIMIT 20;
                    """,
                "oemBrand" => """
                    SELECT DISTINCT oem_brand,
                           CASE WHEN regexp_replace(lower(oem_brand), '[^[:alnum:]]', '', 'g') LIKE @query || '%' THEN 0 ELSE 1 END AS prefix_rank
                    FROM catalog.oem_cross_references
                    WHERE oem_brand IS NOT NULL
                      AND regexp_replace(lower(oem_brand), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'
                    ORDER BY prefix_rank, oem_brand
                    LIMIT 20;
                    """,
                "oemNo3" => """
                    SELECT DISTINCT oem_no_3,
                           CASE WHEN regexp_replace(lower(oem_no_3), '[^[:alnum:]]', '', 'g') LIKE @query || '%' THEN 0 ELSE 1 END AS prefix_rank
                    FROM catalog.oem_cross_references
                    WHERE oem_no_3 IS NOT NULL
                      AND regexp_replace(lower(oem_no_3), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'
                    ORDER BY prefix_rank, oem_no_3
                    LIMIT 20;
                    """,
                "machineBrand" => ManagementTypeaheadSql("machine_brand"),
                "machineModel" => ManagementTypeaheadSql("machine_model"),
                "modelName" => ManagementTypeaheadSql("model_name"),
                "engineBrand" => ManagementTypeaheadSql("engine_brand"),
                "engineType" => ManagementTypeaheadSql("engine_type"),
                "media" => ManagementSpecTypeaheadSql("media", "media"),
                "mediaModel" => ManagementSpecTypeaheadSql("media_model", "mediaModel"),
                "sealingMaterial" => ManagementSpecTypeaheadSql("seal_material", "sealingMaterial"),
                "efficiency1" => ManagementSpecTypeaheadSql("efficiency_1", "efficiency1"),
                "d7Thread" => ManagementSpecTypeaheadSql("d7", "d7"),
                "d8Thread" => ManagementSpecTypeaheadSql("d8", "d8"),
                _ => null
            };
            if (sql is null) return Results.BadRequest(new { code = "INVALID_TYPEAHEAD_FIELD" });

            await using var command = dataSource.CreateCommand(sql);
            AddSearchParameter(command, query);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var items = new List<string>();
            while (await reader.ReadAsync(ct)) items.Add(reader.GetString(0));
            return Results.Ok(new { items });
        }).WithName("AdminOemCatalogProductManagementTypeahead").WithOpenApi();

        group.MapGet("/product-management", async (
            string? q,
            string? productName1,
            string? productName2,
            string? oemBrand,
            string? oemNo3,
            string? machineBrand,
            string? machineModel,
            string? modelName,
            string? engineBrand,
            string? engineType,
            string? media,
            string? mediaModel,
            string? sealingMaterial,
            string? efficiency1,
            string? d7Thread,
            string? d8Thread,
            string? type,
            int? sizeTolerance,
            decimal? d1, decimal? d2, decimal? d3, decimal? d4,
            decimal? h1, decimal? h2, decimal? h3, decimal? h4,
            int page, int pageSize,
            NpgsqlDataSource dataSource,
            CancellationToken ct) =>
        {
            var normalizedPage = Math.Clamp(page, 1, 100_000);
            var normalizedPageSize = Math.Clamp(pageSize == 0 ? 50 : pageSize, 1, 200);
            var offset = (normalizedPage - 1) * normalizedPageSize;
            var query = NormalizeManagementSearch(q);
            var productName = NormalizeManagementSearch(productName1);
            var productName2Filter = NormalizeManagementSearch(productName2);
            var brand = NormalizeManagementSearch(oemBrand);
            var no3 = NormalizeManagementSearch(oemNo3);
            var machineBrandFilter = NormalizeManagementSearch(machineBrand);
            var machineModelFilter = NormalizeManagementSearch(machineModel);
            var modelNameFilter = NormalizeManagementSearch(modelName);
            var engineBrandFilter = NormalizeManagementSearch(engineBrand);
            var engineTypeFilter = NormalizeManagementSearch(engineType);
            var mediaFilter = NormalizeManagementSearch(media);
            var mediaModelFilter = NormalizeManagementSearch(mediaModel);
            var sealingMaterialFilter = NormalizeManagementSearch(sealingMaterial);
            var efficiency1Filter = NormalizeManagementSearch(efficiency1);
            var d7Filter = NormalizeManagementSearch(d7Thread);
            var d8Filter = NormalizeManagementSearch(d8Thread);
            var category = string.IsNullOrWhiteSpace(type) ? null : type.Trim().ToLowerInvariant();
            var tolerance = sizeTolerance is 1 or 5 or 10 ? sizeTolerance.Value : 5;
            // 客户统一为「单值 ± 容差」模型：不再区分 MIN/MAX，也无需 min>max 校验。
            const string whereSql = """
                WHERE (@query IS NULL OR regexp_replace(lower(p.oem_no_1_display), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'
                    OR regexp_replace(lower(p.oem_no_1_normalized), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'
                    OR regexp_replace(lower(e.effective_product_names::text), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'
                    OR EXISTS (SELECT 1 FROM catalog.oem_cross_references qx
                        WHERE qx.oem_product_id = p.id AND regexp_replace(lower(qx.oem_no_3), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'))
                  AND (@brand IS NULL OR EXISTS (SELECT 1 FROM catalog.oem_cross_references bx
                      WHERE bx.oem_product_id = p.id AND regexp_replace(lower(bx.oem_brand), '[^[:alnum:]]', '', 'g') LIKE '%' || @brand || '%'))
                  AND (@product_name IS NULL OR regexp_replace(lower(e.effective_product_names::text), '[^[:alnum:]]', '', 'g') LIKE '%' || @product_name || '%')
                  AND (@no3 IS NULL OR EXISTS (SELECT 1 FROM catalog.oem_cross_references nx
                      WHERE nx.oem_product_id = p.id AND regexp_replace(lower(nx.oem_no_3), '[^[:alnum:]]', '', 'g') LIKE '%' || @no3 || '%'))
                  AND (@product_name_2 IS NULL OR EXISTS (SELECT 1 FROM catalog.oem_machine_applications a
                      WHERE a.oem_product_id = p.id AND regexp_replace(lower(a.product_name_2), '[^[:alnum:]]', '', 'g') LIKE '%' || @product_name_2 || '%'))
                  AND ((@machine_brand IS NULL AND @machine_model IS NULL AND @model_name IS NULL AND @engine_brand IS NULL AND @engine_type IS NULL)
                    OR EXISTS (SELECT 1 FROM catalog.oem_machine_applications a
                      WHERE a.oem_product_id = p.id AND (@machine_brand IS NULL OR regexp_replace(lower(a.machine_brand), '[^[:alnum:]]', '', 'g') LIKE '%' || @machine_brand || '%')
                        AND (@machine_model IS NULL OR regexp_replace(lower(a.machine_model), '[^[:alnum:]]', '', 'g') LIKE '%' || @machine_model || '%')
                        AND (@model_name IS NULL OR regexp_replace(lower(a.model_name), '[^[:alnum:]]', '', 'g') LIKE '%' || @model_name || '%')
                        AND (@engine_brand IS NULL OR regexp_replace(lower(a.engine_brand), '[^[:alnum:]]', '', 'g') LIKE '%' || @engine_brand || '%')
                        AND (@engine_type IS NULL OR regexp_replace(lower(a.engine_type), '[^[:alnum:]]', '', 'g') LIKE '%' || @engine_type || '%')))
                  AND (@media IS NULL OR regexp_replace(lower(e.effective_spec_payload->>'media'), '[^[:alnum:]]', '', 'g') LIKE '%' || @media || '%')
                  AND (@media_model IS NULL OR regexp_replace(lower(e.effective_spec_payload->>'media_model'), '[^[:alnum:]]', '', 'g') LIKE '%' || @media_model || '%')
                  AND (@sealing_material IS NULL OR regexp_replace(lower(e.effective_spec_payload->>'seal_material'), '[^[:alnum:]]', '', 'g') LIKE '%' || @sealing_material || '%')
                  AND (@efficiency_1 IS NULL OR regexp_replace(lower(e.effective_spec_payload->>'efficiency_1'), '[^[:alnum:]]', '', 'g') LIKE '%' || @efficiency_1 || '%')
                  AND (@d7 IS NULL OR regexp_replace(lower(e.effective_spec_payload->>'d7'), '[^[:alnum:]]', '', 'g') LIKE '%' || @d7 || '%')
                  AND (@d8 IS NULL OR regexp_replace(lower(e.effective_spec_payload->>'d8'), '[^[:alnum:]]', '', 'g') LIKE '%' || @d8 || '%')
                  AND (@category IS NULL OR p.product_category = @category)
                  AND (@d1 IS NULL OR catalog.spec_number(e.effective_spec_payload, 'd1') BETWEEN @d1 - @tolerance AND @d1 + @tolerance)
                  AND (@d2 IS NULL OR catalog.spec_number(e.effective_spec_payload, 'd2') BETWEEN @d2 - @tolerance AND @d2 + @tolerance)
                  AND (@d3 IS NULL OR catalog.spec_number(e.effective_spec_payload, 'd3') BETWEEN @d3 - @tolerance AND @d3 + @tolerance)
                  AND (@d4 IS NULL OR catalog.spec_number(e.effective_spec_payload, 'd4') BETWEEN @d4 - @tolerance AND @d4 + @tolerance)
                  AND (@h1 IS NULL OR catalog.spec_number(e.effective_spec_payload, 'h1') BETWEEN @h1 - @tolerance AND @h1 + @tolerance)
                  AND (@h2 IS NULL OR catalog.spec_number(e.effective_spec_payload, 'h2') BETWEEN @h2 - @tolerance AND @h2 + @tolerance)
                  AND (@h3 IS NULL OR catalog.spec_number(e.effective_spec_payload, 'h3') BETWEEN @h3 - @tolerance AND @h3 + @tolerance)
                  AND (@h4 IS NULL OR catalog.spec_number(e.effective_spec_payload, 'h4') BETWEEN @h4 - @tolerance AND @h4 + @tolerance)
                """;
            var fromSql = $"""
                FROM catalog.oem_products p
                LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id = p.id
                CROSS JOIN LATERAL (
                    SELECT p.spec_payload || jsonb_strip_nulls(jsonb_build_object(
                        'd1', o.override_values->'d1', 'd2', o.override_values->'d2',
                        'd3', o.override_values->'d3', 'd4', o.override_values->'d4',
                        'h1', o.override_values->'h1', 'h2', o.override_values->'h2',
                        'h3', o.override_values->'h3', 'h4', o.override_values->'h4',
                        'd7', o.override_values->'d7', 'd8', o.override_values->'d8',
                        'media', o.override_values->'media', 'media_model', o.override_values->'mediaModel',
                        'seal_material', o.override_values->'sealingMaterial',
                        'efficiency_1', o.override_values->'efficiency1', 'efficiency_2', o.override_values->'efficiency2'
                    )) AS effective_spec_payload,
                    CASE WHEN o.override_values->>'productName1' IS NOT NULL
                         THEN jsonb_build_array(o.override_values->>'productName1')
                         ELSE p.product_name_candidates END AS effective_product_names
                ) e
                {whereSql}
                """;
            var countSql = "SELECT COUNT(*) " + fromSql;
            await using var countCommand = dataSource.CreateCommand(countSql);
            AddManagementFilters(countCommand, query, productName, productName2Filter, brand, no3, machineBrandFilter, machineModelFilter, modelNameFilter, engineBrandFilter, engineTypeFilter,
                mediaFilter, mediaModelFilter, sealingMaterialFilter, efficiency1Filter, d7Filter, d8Filter, category, tolerance, d1, d2, d3, d4, h1, h2, h3, h4);
            var total = (long)(await countCommand.ExecuteScalarAsync(ct) ?? 0L);

            // 无筛选时先按主键取页，避免为深分页的全部产品逐行构造合并 JSON。
            // WHY: 目录列表默认排序稳定，筛选条件为空时可安全把昂贵的覆盖合并延迟到当前页。
            var hasManagementFilters = query is not null || productName is not null || productName2Filter is not null
                || brand is not null || no3 is not null || machineBrandFilter is not null || machineModelFilter is not null
                || modelNameFilter is not null || engineBrandFilter is not null || engineTypeFilter is not null
                || mediaFilter is not null || mediaModelFilter is not null || sealingMaterialFilter is not null
                || efficiency1Filter is not null || d7Filter is not null || d8Filter is not null || category is not null
                || d1 is not null || d2 is not null || d3 is not null || d4 is not null
                || h1 is not null || h2 is not null || h3 is not null || h4 is not null;
            var itemsSql = hasManagementFilters
                ? BuildProductManagementItemsSql(fromSql)
                : BuildProductManagementItemsSqlFastPath();
            await using var command = dataSource.CreateCommand(itemsSql);
            if (hasManagementFilters)
            {
                AddManagementFilters(command, query, productName, productName2Filter, brand, no3, machineBrandFilter, machineModelFilter, modelNameFilter, engineBrandFilter, engineTypeFilter,
                    mediaFilter, mediaModelFilter, sealingMaterialFilter, efficiency1Filter, d7Filter, d8Filter, category, tolerance, d1, d2, d3, d4, h1, h2, h3, h4);
            }
            command.Parameters.AddWithValue("limit", normalizedPageSize);
            command.Parameters.AddWithValue("offset", offset);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var items = new List<object>();
            while (await reader.ReadAsync(ct))
            {
                items.Add(new
                {
                    id = reader.GetInt64(0), oemNoDisplay = reader.GetString(1),
                    oemBrand = reader.IsDBNull(2) ? null : reader.GetString(2),
                    oemNo3 = reader.IsDBNull(3) ? null : reader.GetString(3),
                    productName1 = reader.IsDBNull(4) ? null : reader.GetString(4),
                    type = reader.IsDBNull(5) ? null : reader.GetString(5),
                    // OEM 2 读目录覆盖值（目录层无独立列）；MR.1 读当前生效映射，供列表两列真实展示
                    mr1 = reader.IsDBNull(20) ? null : reader.GetString(20),
                    oem2 = reader.IsDBNull(21) ? null : reader.GetString(21),
                    d1Mm = ReadDecimal(reader, 6), d2Mm = ReadDecimal(reader, 7), d3Mm = ReadDecimal(reader, 8), d4Mm = ReadDecimal(reader, 9),
                    h1Mm = ReadDecimal(reader, 10), h2Mm = ReadDecimal(reader, 11), h3Mm = ReadDecimal(reader, 12), h4Mm = ReadDecimal(reader, 13),
                    d7Thread = reader.IsDBNull(14) ? null : reader.GetString(14),
                    d8Thread = reader.IsDBNull(15) ? null : reader.GetString(15),
                    media = reader.IsDBNull(16) ? null : reader.GetString(16),
                    mediaModel = reader.IsDBNull(17) ? null : reader.GetString(17),
                    updatedAt = reader.GetDateTime(18), isCatalog = true,
                    // 客户按单个 OEM 号检索时，oemRefs 仅含与本次搜索词命中的「品牌↔号码」配对，
                    // 保证一对一的所见即所搜；无搜索词时保留全量交叉引用供管理视角查看。
                    // 若搜索词命中产品自身 OEM NO.1/产品名而没有任何 xref.oem_no_3 命中，
                    // 则回退为该产品全部配对（前端仍按一行一个配对展开并受 30 行上限保护）。
                    oemRefs = ReadJson(reader, 19)
                });
            }

            return Results.Ok(new { page = normalizedPage, pageSize = normalizedPageSize, total, items });
        }).WithName("AdminOemCatalogProductManagement").WithOpenApi();

        // ===== 产品管理「批量粘贴 / 搜索逐一列出」逐行明细查询 =====
        // WHY: 客户确认范例样式——按粘贴顺序逐行展示每个 OEM 命中的全部「品牌↔号码」配对与完整产品明细，
        //   一个 OEM 命中多条配对时全部展开（不再聚合成一格），未命中行留给「快捷添加」。
        //   与 /api/public/search/batch-oem（Perf 门禁压测靶子，一号仅取最佳匹配）完全隔离：
        //   本端点仅服务后台管理视图，不动公开端点语义，符合 docs/api-contract.md §3.0 收敛规则。
        group.MapPost("/batch-lookup", async (
            BatchLookupRequest body,
            NpgsqlDataSource dataSource,
            CancellationToken ct) =>
        {
            // WHY: 客户要求保留粘贴原始顺序与重复行（去重会打乱客户核对思路）；
            //   重复项在返回行上标记 Duplicate=true，由前端标红提示，绝不静默丢弃。
            var oems = body?.Oems?
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Select(s => s.Trim())
                .ToList() ?? new List<string>();
            if (oems.Count == 0)
                return Results.Ok(new { total = 0, hits = 0, miss = 0, rows = Array.Empty<object>() });
            if (oems.Count > 500)
                return Results.BadRequest(new { error = "oems 最多 500 个", given = oems.Count });

            // WHY: 先只用归一化索引定位命中配对，再对 rn<=30 后的少量产品计算 LATERAL 覆盖合并；
            //   原版把全表 50 万产品物化为 prod CTE，400 OEM 查询会退化到 30s 超时。
            const string sql = """
                WITH input AS MATERIALIZED (
                    SELECT ord, oem, regexp_replace(lower(oem), '[^[:alnum:]]', '', 'g') AS norm
                    FROM unnest(@oems::text[]) WITH ORDINALITY AS t(oem, ord)
                ),
                exact AS (
                    -- 段落 1: 交叉引用 oem_no_3 精确命中（同一 OEM 的全部品牌↔号码配对）
                    SELECT i.ord, i.oem, x.oem_brand, x.oem_no_3,
                           p.id AS product_id, p.oem_no_1_display, p.product_category, p.updated_at, false AS fuzzy
                    FROM input i
                    JOIN catalog.oem_cross_references x
                      ON regexp_replace(lower(x.oem_no_3), '[^[:alnum:]]', '', 'g') = i.norm
                    JOIN catalog.oem_products p ON p.id = x.oem_product_id
                    WHERE i.norm <> ''
                    UNION
                    -- 段落 2: 产品 OEM NO.1 精确命中（展开该产品的全部交叉引用配对）
                    SELECT i.ord, i.oem, x.oem_brand, x.oem_no_3,
                           p.id AS product_id, p.oem_no_1_display, p.product_category, p.updated_at, false AS fuzzy
                    FROM input i
                    JOIN catalog.oem_products p
                      ON regexp_replace(lower(p.oem_no_1_display), '[^[:alnum:]]', '', 'g') = i.norm
                      OR regexp_replace(lower(p.oem_no_1_normalized), '[^[:alnum:]]', '', 'g') = i.norm
                    LEFT JOIN catalog.oem_cross_references x ON x.oem_product_id = p.id
                    WHERE i.norm <> ''
                ),
                cand AS (
                    SELECT *, row_number() OVER (PARTITION BY ord ORDER BY oem_no_1_display, oem_brand, oem_no_3) AS rn,
                           COUNT(*) OVER (PARTITION BY ord) AS total_pairs
                    FROM exact
                    UNION ALL
                    -- 兜底模糊匹配：仅对精确完全无命中的输入生效，避免宽泛输入把结果撑爆
                    SELECT i.ord, i.oem, x.oem_brand, x.oem_no_3,
                           p.id AS product_id, p.oem_no_1_display, p.product_category, p.updated_at, true AS fuzzy,
                           row_number() OVER (PARTITION BY i.ord ORDER BY p.oem_no_1_display, x.oem_brand, x.oem_no_3) AS rn,
                           COUNT(*) OVER (PARTITION BY i.ord) AS total_pairs
                    FROM input i
                    JOIN catalog.oem_cross_references x
                      ON regexp_replace(lower(x.oem_no_3), '[^[:alnum:]]', '', 'g') LIKE '%' || i.norm || '%'
                    JOIN catalog.oem_products p ON p.id = x.oem_product_id
                    WHERE i.norm <> '' AND length(i.norm) >= 3
                      AND NOT EXISTS (SELECT 1 FROM exact e WHERE e.ord = i.ord)
                ),
                top_cand AS MATERIALIZED (
                    SELECT * FROM cand WHERE rn <= 30
                ),
                prod AS MATERIALIZED (
                    SELECT p.id,
                           (SELECT m.mr1 FROM catalog.oem_mr1_mappings m
                            WHERE m.oem_product_id = p.id AND m.ended_at IS NULL LIMIT 1) AS mr1,
                           NULLIF(btrim(o.override_values->>'oem2'), '') AS oem2,
                           e.effective_product_names, e.effective_spec_payload
                    FROM (SELECT DISTINCT product_id AS id FROM top_cand) tp
                    JOIN catalog.oem_products p ON p.id = tp.id
                    LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id = p.id
                    CROSS JOIN LATERAL (
                        SELECT p.spec_payload || jsonb_strip_nulls(jsonb_build_object(
                            'd1', o.override_values->'d1', 'd2', o.override_values->'d2',
                            'd3', o.override_values->'d3', 'd4', o.override_values->'d4',
                            'h1', o.override_values->'h1', 'h2', o.override_values->'h2',
                            'h3', o.override_values->'h3', 'h4', o.override_values->'h4',
                            'd7', o.override_values->'d7', 'd8', o.override_values->'d8',
                            'media', o.override_values->'media', 'media_model', o.override_values->'mediaModel'
                        )) AS effective_spec_payload,
                        CASE WHEN o.override_values->>'productName1' IS NOT NULL
                             THEN jsonb_build_array(o.override_values->>'productName1')
                             ELSE p.product_name_candidates END AS effective_product_names
                    ) e
                )
                SELECT c.ord, c.oem, c.fuzzy, c.oem_no_1_display, c.oem_brand, pr.mr1, c.oem_no_3,
                       pr.effective_product_names->>0 AS product_name_1, c.product_category, c.updated_at,
                       catalog.spec_number(pr.effective_spec_payload, 'd1') AS d1,
                       catalog.spec_number(pr.effective_spec_payload, 'd2') AS d2,
                       catalog.spec_number(pr.effective_spec_payload, 'd3') AS d3,
                       catalog.spec_number(pr.effective_spec_payload, 'd4') AS d4,
                       catalog.spec_number(pr.effective_spec_payload, 'h1') AS h1,
                       catalog.spec_number(pr.effective_spec_payload, 'h2') AS h2,
                       catalog.spec_number(pr.effective_spec_payload, 'h3') AS h3,
                       catalog.spec_number(pr.effective_spec_payload, 'h4') AS h4,
                       pr.effective_spec_payload->>'d7' AS d7,
                       pr.effective_spec_payload->>'d8' AS d8,
                       pr.effective_spec_payload->>'media' AS media,
                       pr.effective_spec_payload->>'media_model' AS media_model,
                       c.total_pairs, pr.oem2
                FROM top_cand c
                JOIN prod pr ON pr.id = c.product_id
                ORDER BY ord, fuzzy, rn;
                """;

            await using var command = dataSource.CreateCommand(sql);
            command.Parameters.AddWithValue("oems", NpgsqlDbType.Array | NpgsqlDbType.Text, oems.ToArray());
            await using var reader = await command.ExecuteReaderAsync(ct);

            // 按 ord 收集明细行，保证严格沿用粘贴顺序；未命中输入补一行空明细供「快捷添加」。
            // 直接构造扁平行（含 firstOfOrder 供前端决定是否显示序号/OEM，续行显示 ↳）。
            var rowsByOrd = new Dictionary<int, List<BatchLookupRow>>();
            while (await reader.ReadAsync(ct))
            {
                var ord = reader.GetInt32(0);
                if (!rowsByOrd.TryGetValue(ord, out var list))
                {
                    list = new List<BatchLookupRow>();
                    rowsByOrd[ord] = list;
                }
                list.Add(new BatchLookupRow(
                    Order: ord,
                    FirstOfOrder: false,
                    InputOem: reader.GetString(1),
                    Fuzzy: reader.GetBoolean(2),
                    Hit: true,
                    OemNo1: reader.GetString(3),
                    OemBrand: reader.IsDBNull(4) ? null : reader.GetString(4),
                    Mr1: reader.IsDBNull(5) ? null : reader.GetString(5),
                    OemNo3: reader.IsDBNull(6) ? null : reader.GetString(6),
                    ProductName1: reader.IsDBNull(7) ? null : reader.GetString(7),
                    Type: reader.IsDBNull(8) ? null : reader.GetString(8),
                    UpdatedAt: reader.GetDateTime(9),
                    D1Mm: ReadDecimal(reader, 10), D2Mm: ReadDecimal(reader, 11),
                    D3Mm: ReadDecimal(reader, 12), D4Mm: ReadDecimal(reader, 13),
                    H1Mm: ReadDecimal(reader, 14), H2Mm: ReadDecimal(reader, 15),
                    H3Mm: ReadDecimal(reader, 16), H4Mm: ReadDecimal(reader, 17),
                    D7Thread: reader.IsDBNull(18) ? null : reader.GetString(18),
                    D8Thread: reader.IsDBNull(19) ? null : reader.GetString(19),
                    Media: reader.IsDBNull(20) ? null : reader.GetString(20),
                    MediaModel: reader.IsDBNull(21) ? null : reader.GetString(21),
                    IsCatalog: true,
                    TotalPairs: reader.GetInt32(22),
                    Oem2: reader.IsDBNull(23) ? null : reader.GetString(23)));
            }

            var rows = new List<BatchLookupRow>();
            var hits = 0;
            // 规范化去重键仅用于判定「是否重复出现」，不影响查询与行顺序；
            // 忽略大小写与分隔符，与 SQL 中 i.norm 的匹配口径保持一致。
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < oems.Count; i++)
            {
                var ord = i + 1;
                var dedupKey = NormalizeCatalogOemKey(oems[i]) ?? oems[i].ToUpperInvariant();
                var duplicate = !seen.Add(dedupKey);
                if (rowsByOrd.TryGetValue(ord, out var matched) && matched.Count > 0)
                {
                    hits++;
                    for (var k = 0; k < matched.Count; k++)
                    {
                        rows.Add(matched[k] with { FirstOfOrder = k == 0, Duplicate = duplicate });
                    }
                }
                else
                {
                    rows.Add(new BatchLookupRow(
                        Order: ord, FirstOfOrder: true, InputOem: oems[i],
                        Fuzzy: false, Hit: false, Duplicate: duplicate, IsCatalog: false));
                }
            }

            return Results.Ok(new
            {
                total = oems.Count,
                hits,
                miss = oems.Count - hits,
                rows
            });
        }).WithName("AdminOemCatalogBatchLookup").WithOpenApi();

        group.MapPost("/products/compare", async (
            CatalogCompareRequest body,
            NpgsqlDataSource dataSource,
            CancellationToken ct) =>
        {
            var requested = body.OemNo1?
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => NormalizeCatalogOemKey(value))
                .Where(value => value is not null)
                .Select(value => value!)
                .Distinct(StringComparer.Ordinal)
                .ToArray() ?? [];
            if (requested.Length > 6)
                return Results.BadRequest(new { code = "OEM_COMPARE_MAX_ITEMS", detail = "最多提供 6 个不同的 OEM NO 1" });
            if (requested.Length < 2)
                return Results.BadRequest(new { code = "OEM_COMPARE_MIN_ITEMS", detail = "至少提供 2 个 OEM NO 1，最多 6 个" });

            const string sql = """
                WITH requested AS (
                    SELECT value AS oem_key, ordinality
                    FROM unnest(@oem_no_1::text[]) WITH ORDINALITY AS input(value, ordinality)
                )
                SELECT p.oem_no_1_normalized, p.oem_no_1_display,
                       (SELECT string_agg(DISTINCT x.oem_brand, ', ' ORDER BY x.oem_brand)
                        FROM catalog.oem_cross_references x WHERE x.oem_product_id = p.id AND x.oem_brand IS NOT NULL),
                       (SELECT string_agg(DISTINCT x.oem_no_3, ', ' ORDER BY x.oem_no_3)
                        FROM catalog.oem_cross_references x WHERE x.oem_product_id = p.id AND x.oem_no_3 IS NOT NULL),
                       COALESCE(o.override_values->>'productName1', p.product_name_candidates->>0),
                       p.product_category,
                       catalog.spec_number(e.effective_spec_payload, 'd1'), catalog.spec_number(e.effective_spec_payload, 'd2'),
                       catalog.spec_number(e.effective_spec_payload, 'd3'), catalog.spec_number(e.effective_spec_payload, 'd4'),
                       catalog.spec_number(e.effective_spec_payload, 'h1'), catalog.spec_number(e.effective_spec_payload, 'h2'),
                       catalog.spec_number(e.effective_spec_payload, 'h3'), catalog.spec_number(e.effective_spec_payload, 'h4'),
                       e.effective_spec_payload->>'d7', e.effective_spec_payload->>'d8',
                       e.effective_spec_payload->>'media', e.effective_spec_payload->>'media_model',
                       COALESCE((SELECT jsonb_agg(jsonb_build_object(
                           'productName1', x.product_name_1, 'oemBrand', x.oem_brand, 'oemNo3', x.oem_no_3,
                           'sourceRowNos', x.source_row_nos, 'mergedSourceRowCount', x.merged_source_row_count)
                           ORDER BY x.oem_brand_key, x.oem_no_3_key)
                        FROM catalog.oem_cross_references x WHERE x.oem_product_id = p.id), '[]'::jsonb),
                       COALESCE((SELECT jsonb_agg(jsonb_build_object(
                           'machineBrand', a.machine_brand, 'machineModel', a.machine_model, 'modelName', a.model_name,
                           'engineBrand', a.engine_brand, 'engineModel', a.engine_model, 'productionDate', a.production_date,
                           'power', a.power, 'sourceRowNo', a.source_row_no) ORDER BY a.source_row_no)
                        FROM catalog.oem_machine_applications a WHERE a.oem_product_id = p.id), '[]'::jsonb),
                       (SELECT m.mr1 FROM catalog.oem_mr1_mappings m
                         WHERE m.oem_product_id = p.id AND m.ended_at IS NULL LIMIT 1),
                       o.override_values->>'oem2',
                       -- 与公开对比/旧后台对比同口径返回产品图片，供对比页展示主图缩略图
                       COALESCE((SELECT jsonb_agg(jsonb_build_object('slot', i.slot, 'imageKey', i.image_key,
                           'imageUrl', '/api/public/images/' || i.image_key, 'isPrimary', i.slot = 1,
                           'imageRole', CASE WHEN i.slot = 1 THEN 'primary' ELSE 'secondary' END, 'showDimension', false)
                        ORDER BY i.slot)
                        FROM catalog.oem_product_images i WHERE i.oem_product_id = p.id), '[]'::jsonb)
                FROM requested r
                -- 批量检索容错仅用于匹配，不改变 oem_key 的存储与唯一性。
                -- WHY 客户常从不同来源复制，SL5678 / SL 5678 / SL-5678 应定位到同一展示记录。
                JOIN catalog.oem_products p
                  ON regexp_replace(upper(p.oem_key), '[^[:alnum:]]', '', 'g') = r.oem_key
                LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id = p.id
                CROSS JOIN LATERAL (
                    SELECT p.spec_payload || jsonb_strip_nulls(jsonb_build_object(
                        'd1', o.override_values->'d1', 'd2', o.override_values->'d2',
                        'd3', o.override_values->'d3', 'd4', o.override_values->'d4',
                        'h1', o.override_values->'h1', 'h2', o.override_values->'h2',
                        'h3', o.override_values->'h3', 'h4', o.override_values->'h4',
                        'd7', o.override_values->'d7', 'd8', o.override_values->'d8',
                        'media', o.override_values->'media', 'media_model', o.override_values->'mediaModel')) AS effective_spec_payload
                ) e
                ORDER BY r.ordinality;
                """;
            await using var command = dataSource.CreateCommand(sql);
            command.Parameters.AddWithValue("oem_no_1", NpgsqlDbType.Array | NpgsqlDbType.Text, requested);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var items = new List<object>();
            while (await reader.ReadAsync(ct))
            {
                items.Add(new
                {
                    oemNo1 = reader.GetString(0), oemNo1Display = reader.GetString(1),
                    oemBrand = reader.IsDBNull(2) ? null : reader.GetString(2),
                    oemNo3 = reader.IsDBNull(3) ? null : reader.GetString(3),
                    productName1 = reader.IsDBNull(4) ? null : reader.GetString(4),
                    type = reader.IsDBNull(5) ? null : reader.GetString(5),
                    mr1 = reader.IsDBNull(20) ? null : reader.GetString(20),
                    oem2 = reader.IsDBNull(21) ? null : reader.GetString(21),
                    d1Mm = ReadDecimal(reader, 6), d2Mm = ReadDecimal(reader, 7), d3Mm = ReadDecimal(reader, 8), d4Mm = ReadDecimal(reader, 9),
                    h1Mm = ReadDecimal(reader, 10), h2Mm = ReadDecimal(reader, 11), h3Mm = ReadDecimal(reader, 12), h4Mm = ReadDecimal(reader, 13),
                    d7Thread = reader.IsDBNull(14) ? null : reader.GetString(14), d8Thread = reader.IsDBNull(15) ? null : reader.GetString(15),
                    media = reader.IsDBNull(16) ? null : reader.GetString(16), mediaModel = reader.IsDBNull(17) ? null : reader.GetString(17),
                    crossReferences = ReadJson(reader, 18), machineApplications = ReadJson(reader, 19),
                    images = ReadJson(reader, 22)
                });
            }
            return Results.Ok(new { count = items.Count, items });
        }).WithName("AdminOemCatalogBatchCompare").WithOpenApi();

        group.MapGet("/quality/conflicts", async (
            long? batchId,
            string? classification,
            int page,
            int pageSize,
            NpgsqlDataSource dataSource,
            CancellationToken ct) =>
        {
            var (normalizedPage, normalizedPageSize, offset) = NormalizePage(page, pageSize);
            var normalizedClassification = string.IsNullOrWhiteSpace(classification) ? null : classification.Trim().ToLowerInvariant();
            if (normalizedClassification is not null && normalizedClassification is not ("format_only" or "value_conflict"))
                return Results.BadRequest(new { code = "QUALITY_CLASSIFICATION_INVALID", detail = "classification 必须为 format_only 或 value_conflict" });

            const string countSql = """
                SELECT COUNT(*)
                FROM staging.product_spec_conflict_summary c
                WHERE (@batch_id IS NULL OR c.batch_id = @batch_id)
                  AND (@classification IS NULL OR c.conflict_classification = @classification);
                """;
            await using var countCommand = dataSource.CreateCommand(countSql);
            AddNullableBigint(countCommand, "batch_id", batchId);
            AddTextParameter(countCommand, "classification", normalizedClassification);
            var total = (long)(await countCommand.ExecuteScalarAsync(ct) ?? 0L);

            const string itemsSql = """
                SELECT id, batch_id, oem_no_1_normalized, field_name, candidate_values,
                       source_row_count, conflict_classification
                FROM staging.product_spec_conflict_summary
                WHERE (@batch_id IS NULL OR batch_id = @batch_id)
                  AND (@classification IS NULL OR conflict_classification = @classification)
                ORDER BY batch_id DESC, oem_no_1_normalized, field_name
                LIMIT @limit OFFSET @offset;
                """;
            await using var command = dataSource.CreateCommand(itemsSql);
            AddNullableBigint(command, "batch_id", batchId);
            AddTextParameter(command, "classification", normalizedClassification);
            command.Parameters.AddWithValue("limit", normalizedPageSize);
            command.Parameters.AddWithValue("offset", offset);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var items = new List<object>();
            while (await reader.ReadAsync(ct))
            {
                items.Add(new
                {
                    id = reader.GetInt64(0),
                    batchId = reader.GetInt64(1),
                    oemNo1 = reader.GetString(2),
                    fieldName = reader.GetString(3),
                    candidateValues = ReadJson(reader, 4),
                    sourceRowCount = reader.GetInt64(5),
                    classification = reader.GetString(6)
                });
            }

            return Results.Ok(new { page = normalizedPage, pageSize = normalizedPageSize, total, items });
        }).WithName("AdminOemCatalogQualityConflicts").WithOpenApi();

        group.MapGet("/quality/missing-oem", async (
            long? batchId,
            string? sourceKind,
            int page,
            int pageSize,
            NpgsqlDataSource dataSource,
            CancellationToken ct) =>
        {
            var (normalizedPage, normalizedPageSize, offset) = NormalizePage(page, pageSize);
            var normalizedSourceKind = string.IsNullOrWhiteSpace(sourceKind) ? null : sourceKind.Trim().ToLowerInvariant();
            const string countSql = """
                SELECT COUNT(*)
                FROM staging.validation_issues i
                WHERE i.issue_code = 'OEM_NO_1_EMPTY'
                  AND (@batch_id IS NULL OR i.batch_id = @batch_id)
                  AND (@source_kind IS NULL OR i.source_kind = @source_kind);
                """;
            await using var countCommand = dataSource.CreateCommand(countSql);
            AddNullableBigint(countCommand, "batch_id", batchId);
            AddTextParameter(countCommand, "source_kind", normalizedSourceKind);
            var total = (long)(await countCommand.ExecuteScalarAsync(ct) ?? 0L);

            const string itemsSql = """
                SELECT id, batch_id, source_kind, source_row_no, issue_code, issue_message, raw_payload, created_at
                FROM staging.validation_issues
                WHERE issue_code = 'OEM_NO_1_EMPTY'
                  AND (@batch_id IS NULL OR batch_id = @batch_id)
                  AND (@source_kind IS NULL OR source_kind = @source_kind)
                ORDER BY batch_id DESC, source_kind, source_row_no NULLS LAST, id
                LIMIT @limit OFFSET @offset;
                """;
            await using var command = dataSource.CreateCommand(itemsSql);
            AddNullableBigint(command, "batch_id", batchId);
            AddTextParameter(command, "source_kind", normalizedSourceKind);
            command.Parameters.AddWithValue("limit", normalizedPageSize);
            command.Parameters.AddWithValue("offset", offset);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var items = new List<object>();
            while (await reader.ReadAsync(ct))
            {
                items.Add(new
                {
                    id = reader.GetInt64(0),
                    batchId = reader.GetInt64(1),
                    sourceKind = reader.GetString(2),
                    sourceRowNo = reader.IsDBNull(3) ? (int?)null : reader.GetInt32(3),
                    issueCode = reader.GetString(4),
                    issueMessage = reader.GetString(5),
                    rawPayload = reader.IsDBNull(6) ? (JsonElement?)null : ReadJson(reader, 6),
                    createdAt = reader.GetDateTime(7)
                });
            }

            return Results.Ok(new { page = normalizedPage, pageSize = normalizedPageSize, total, items });
        }).WithName("AdminOemCatalogQualityMissingOem").WithOpenApi();

        group.MapGet("/products/{**oemNo1}", async (
            string oemNo1,
            NpgsqlDataSource dataSource,
            CancellationToken ct) =>
        {
            // catch-all 路由可能保留 %2F；先还原一次再沿用导入阶段的 OEM 规范化规则。
            var normalizedOem = StagingKeyNormalizer.NormalizeOemNo1(Uri.UnescapeDataString(oemNo1));
            if (normalizedOem is null)
                return Results.BadRequest(new { code = "OEM_NO_1_REQUIRED", detail = "OEM NO 1 不能为空" });

            const string exactKeySql = "SELECT oem_key FROM catalog.oem_products WHERE oem_key = catalog.normalize_oem_no1(@oem_no_1)";
            await using (var exactKeyCommand = dataSource.CreateCommand(exactKeySql))
            {
                exactKeyCommand.Parameters.AddWithValue("oem_no_1", normalizedOem);
                normalizedOem = (string?)await exactKeyCommand.ExecuteScalarAsync(ct)!;
            }

            if (normalizedOem is null)
            {
                var compactKey = NormalizeCatalogOemKey(oemNo1);
                if (compactKey is null)
                    return Results.BadRequest(new { code = "OEM_NO_1_REQUIRED", detail = "OEM NO 1 不能为空" });

                const string aliasSql = """
                    SELECT oem_key
                    FROM catalog.oem_products
                    WHERE regexp_replace(upper(oem_key), '[^[:alnum:]]', '', 'g') = @compact_key
                    ORDER BY oem_key
                    LIMIT 2;
                    """;
                await using var aliasCommand = dataSource.CreateCommand(aliasSql);
                aliasCommand.Parameters.AddWithValue("compact_key", compactKey);
                await using var aliasReader = await aliasCommand.ExecuteReaderAsync(ct);
                var aliases = new List<string>(2);
                while (await aliasReader.ReadAsync(ct))
                    aliases.Add(aliasReader.GetString(0));

                if (aliases.Count > 1)
                    return Results.Conflict(new
                    {
                        code = "OEM_CATALOG_OEM_ALIAS_AMBIGUOUS",
                        detail = "该编号忽略分隔符后对应多个目录记录，请使用目录中显示的完整 OEM NO 1"
                    });

                if (aliases.Count == 0)
                    return Results.NotFound(new { code = "OEM_CATALOG_PRODUCT_NOT_FOUND", detail = "未找到该 OEM NO 1 目录记录" });

                normalizedOem = aliases[0];
            }

            const string sql = """
                SELECT p.oem_no_1_normalized, p.oem_no_1_display,
                       CASE WHEN o.override_values->>'productName1' IS NOT NULL
                            THEN jsonb_build_array(o.override_values->>'productName1')
                            ELSE p.product_name_candidates END,
                       p.spec_payload || jsonb_strip_nulls(jsonb_build_object(
                           'd1', o.override_values->'d1', 'd2', o.override_values->'d2',
                           'd3', o.override_values->'d3', 'd4', o.override_values->'d4',
                           'h1', o.override_values->'h1', 'h2', o.override_values->'h2',
                           'h3', o.override_values->'h3', 'h4', o.override_values->'h4',
                           'd7', o.override_values->'d7', 'd8', o.override_values->'d8',
                           'media', o.override_values->'media', 'media_model', o.override_values->'mediaModel',
                           'seal_material', o.override_values->'sealingMaterial',
                           'efficiency_1', o.override_values->'efficiency1', 'efficiency_2', o.override_values->'efficiency2')),
                       p.spec_conflict_field_count, p.source_batch_id, p.created_at, p.updated_at,
                       -- WHY 与 apply_oem_product_override 的 v_actual 保持同一口径：无覆盖行时返回产品行 xmin，
                       --   否则首次编辑拿到 null rowVersion，两个管理员并发首改会双双成功、后写静默覆盖前写。
                       o.override_values, COALESCE(o.xmin, p.xmin)::text, o.updated_at,
                       (SELECT COUNT(*) FROM catalog.oem_cross_references x WHERE x.oem_product_id = p.id),
                       (SELECT COUNT(*) FROM catalog.oem_machine_applications a WHERE a.oem_product_id = p.id),
                       (SELECT m.mr1 FROM catalog.oem_mr1_mappings m
                        WHERE m.oem_product_id = p.id AND m.ended_at IS NULL LIMIT 1)
                FROM catalog.oem_products p
                LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id = p.id
                WHERE p.oem_key = @oem_no_1;
                """;
            await using var command = dataSource.CreateCommand(sql);
            command.Parameters.AddWithValue("oem_no_1", normalizedOem);
            await using var reader = await command.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
                return Results.NotFound(new { code = "OEM_CATALOG_PRODUCT_NOT_FOUND", detail = "未找到该 OEM NO 1 目录记录" });

            return Results.Ok(new
            {
                oemNo1 = reader.GetString(0),
                oemNo1Display = reader.GetString(1),
                productNameCandidates = ReadJson(reader, 2),
                specPayload = ReadJson(reader, 3),
                specConflictFieldCount = reader.GetInt32(4),
                sourceBatchId = reader.GetInt64(5),
                createdAt = reader.GetDateTime(6),
                updatedAt = reader.GetDateTime(7),
                overrideValues = reader.IsDBNull(8) ? (JsonElement?)null : ReadJson(reader, 8),
                overrideRowVersion = reader.IsDBNull(9) ? null : reader.GetString(9),
                overrideUpdatedAt = reader.IsDBNull(10) ? (DateTime?)null : reader.GetDateTime(10),
                crossReferenceCount = reader.GetInt64(11),
                machineApplicationCount = reader.GetInt64(12),
                activeMr1 = reader.IsDBNull(13) ? null : reader.GetString(13)
            });
        }).WithName("AdminOemCatalogProductDetail").WithOpenApi();

        group.MapGet("/products/xrefs/{**oemNo1}", async (
            string oemNo1, int page, int pageSize, NpgsqlDataSource dataSource, CancellationToken ct) =>
        {
            var normalizedOem = StagingKeyNormalizer.NormalizeOemNo1(Uri.UnescapeDataString(oemNo1));
            if (normalizedOem is null) return Results.BadRequest(new { code = "OEM_NO_1_REQUIRED", detail = "OEM NO 1 不能为空" });
            var (normalizedPage, normalizedPageSize, offset) = NormalizePage(page, pageSize);
            const string sql = """
                WITH target AS (SELECT id FROM catalog.oem_products WHERE oem_key = catalog.normalize_oem_no1(@oem_no_1)),
                rows AS (SELECT x.product_name_1, x.oem_brand, x.oem_no_3, x.source_row_nos, x.merged_source_row_count,
                                 COUNT(*) OVER() total FROM catalog.oem_cross_references x JOIN target t ON t.id=x.oem_product_id ORDER BY x.oem_brand_key, x.oem_no_3_key LIMIT @limit OFFSET @offset)
                SELECT product_name_1, oem_brand, oem_no_3, source_row_nos, merged_source_row_count, total FROM rows;
                """;
            await using var command = dataSource.CreateCommand(sql);
            command.Parameters.AddWithValue("oem_no_1", normalizedOem); command.Parameters.AddWithValue("limit", normalizedPageSize); command.Parameters.AddWithValue("offset", offset);
            await using var reader = await command.ExecuteReaderAsync(ct); var items = new List<object>(); long total = 0;
            while (await reader.ReadAsync(ct)) { total = reader.GetInt64(5); items.Add(new { productName1 = reader.IsDBNull(0) ? null : reader.GetString(0), oemBrand = reader.IsDBNull(1) ? null : reader.GetString(1), oemNo3 = reader.IsDBNull(2) ? null : reader.GetString(2), sourceRowNos = reader.GetFieldValue<int[]>(3), mergedSourceRowCount = reader.GetInt32(4) }); }
            if (items.Count == 0 && normalizedPage > 1)
            {
                // 越界空页没有窗口行可携带总数，补查以便分页器仍能显示真实总量。
                const string countSql = "SELECT COUNT(*) FROM catalog.oem_cross_references x JOIN catalog.oem_products p ON p.id = x.oem_product_id WHERE p.oem_key = catalog.normalize_oem_no1(@oem_no_1)";
                await using var countCommand = dataSource.CreateCommand(countSql);
                countCommand.Parameters.AddWithValue("oem_no_1", normalizedOem);
                total = (long)(await countCommand.ExecuteScalarAsync(ct) ?? 0L);
            }
            return Results.Ok(new { page = normalizedPage, pageSize = normalizedPageSize, total, items });
        }).WithName("AdminOemCatalogCrossReferences").WithOpenApi();

        group.MapGet("/products/applications/{**oemNo1}", async (
            string oemNo1, int page, int pageSize, NpgsqlDataSource dataSource, CancellationToken ct) =>
        {
            var normalizedOem = StagingKeyNormalizer.NormalizeOemNo1(Uri.UnescapeDataString(oemNo1));
            if (normalizedOem is null) return Results.BadRequest(new { code = "OEM_NO_1_REQUIRED", detail = "OEM NO 1 不能为空" });
            var (normalizedPage, normalizedPageSize, offset) = NormalizePage(page, pageSize);
            const string sql = """
                WITH target AS (SELECT id FROM catalog.oem_products WHERE oem_key = catalog.normalize_oem_no1(@oem_no_1)),
                rows AS (SELECT a.machine_brand, a.machine_model, a.model_name, a.engine_brand, a.engine_model, a.production_date, a.power, a.source_row_no, COUNT(*) OVER() total FROM catalog.oem_machine_applications a JOIN target t ON t.id=a.oem_product_id ORDER BY a.source_row_no LIMIT @limit OFFSET @offset)
                SELECT machine_brand, machine_model, model_name, engine_brand, engine_model, production_date, power, source_row_no, total FROM rows;
                """;
            await using var command = dataSource.CreateCommand(sql);
            command.Parameters.AddWithValue("oem_no_1", normalizedOem); command.Parameters.AddWithValue("limit", normalizedPageSize); command.Parameters.AddWithValue("offset", offset);
            await using var reader = await command.ExecuteReaderAsync(ct); var items = new List<object>(); long total = 0;
            while (await reader.ReadAsync(ct)) { total = reader.GetInt64(8); items.Add(new { machineBrand = reader.IsDBNull(0) ? null : reader.GetString(0), machineModel = reader.IsDBNull(1) ? null : reader.GetString(1), modelName = reader.IsDBNull(2) ? null : reader.GetString(2), engineBrand = reader.IsDBNull(3) ? null : reader.GetString(3), engineModel = reader.IsDBNull(4) ? null : reader.GetString(4), productionDate = reader.IsDBNull(5) ? null : reader.GetString(5), power = reader.IsDBNull(6) ? null : reader.GetString(6), sourceRowNo = reader.GetInt32(7) }); }
            if (items.Count == 0 && normalizedPage > 1)
            {
                // 越界空页没有窗口行可携带总数，补查以便分页器仍能显示真实总量。
                const string countSql = "SELECT COUNT(*) FROM catalog.oem_machine_applications a JOIN catalog.oem_products p ON p.id = a.oem_product_id WHERE p.oem_key = catalog.normalize_oem_no1(@oem_no_1)";
                await using var countCommand = dataSource.CreateCommand(countSql);
                countCommand.Parameters.AddWithValue("oem_no_1", normalizedOem);
                total = (long)(await countCommand.ExecuteScalarAsync(ct) ?? 0L);
            }
            return Results.Ok(new { page = normalizedPage, pageSize = normalizedPageSize, total, items });
        }).WithName("AdminOemCatalogApplications").WithOpenApi();

        group.MapPut("/products/mr1/{**oemNo1}", async (
            string oemNo1,
            OemMr1MappingRequest request,
            HttpContext context,
            NpgsqlDataSource dataSource,
            CancellationToken ct) =>
        {
            var normalizedOem = StagingKeyNormalizer.NormalizeOemNo1(Uri.UnescapeDataString(oemNo1));
            if (normalizedOem is null)
                return Results.BadRequest(new { code = "OEM_NO_1_REQUIRED", detail = "OEM NO 1 不能为空" });

            var normalizedMr1 = string.IsNullOrWhiteSpace(request.Mr1) ? null : request.Mr1.Trim().ToUpperInvariant();
            // WHY: 映射列 mr1 为 varchar(50) 且无格式约束；不校验时超长/非法输入会穿透到数据库触发 22001 → 500。
            //   与手工建档保持同一口径（1-10 位字母/数字/下划线/连字符），并给前端可识别的业务错误码。
            if (normalizedMr1 is not null && !Regex.IsMatch(normalizedMr1, "^[A-Za-z0-9_-]{1,10}$"))
                return Results.BadRequest(new { code = "MR1_FORMAT_INVALID", detail = "MR.1 格式必须为 1-10 位字母/数字/下划线/连字符" });
            var assignedBy = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? context.User.FindFirst("sub")?.Value
                ?? "admin";
            const string sql = "SELECT catalog.set_oem_mr1_mapping(@oem_no_1, @mr1, @assigned_by, @reason);";
            try
            {
                await using var command = dataSource.CreateCommand(sql);
                command.Parameters.AddWithValue("oem_no_1", normalizedOem);
                command.Parameters.AddWithValue("mr1", NpgsqlDbType.Text, (object?)normalizedMr1 ?? DBNull.Value);
                command.Parameters.AddWithValue("assigned_by", assignedBy);
                command.Parameters.AddWithValue("reason", NpgsqlDbType.Text, (object?)request.ChangeReason?.Trim() ?? DBNull.Value);
                await command.ExecuteNonQueryAsync(ct);
                return Results.NoContent();
            }
            catch (PostgresException ex) when (ex.SqlState == "P0002")
            {
                return Results.NotFound(new { code = "OEM_CATALOG_PRODUCT_NOT_FOUND", detail = ex.MessageText });
            }
            catch (PostgresException ex) when (ex.SqlState == "23505")
            {
                return Results.Conflict(new { code = "MR1_ALREADY_MAPPED", detail = ex.MessageText });
            }
        }).WithName("AdminSetOemCatalogMr1").WithOpenApi();

        group.MapPut("/products/override/{**oemNo1}", async (
            string oemNo1,
            CatalogProductOverrideRequest request,
            HttpContext context,
            NpgsqlDataSource dataSource,
            CancellationToken ct) =>
        {
            var normalizedOem = StagingKeyNormalizer.NormalizeOemNo1(Uri.UnescapeDataString(oemNo1));
            if (normalizedOem is null)
                return Results.BadRequest(new { code = "OEM_NO_1_REQUIRED", detail = "OEM NO 1 不能为空" });
            if (request.Values.ValueKind != JsonValueKind.Object)
                return Results.BadRequest(new { code = "CATALOG_OVERRIDE_VALUES_INVALID", detail = "覆盖值必须是 JSON 对象" });

            var changedBy = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
                ?? context.User.FindFirst("sub")?.Value
                ?? "admin";
            const string sql = """
                SELECT new_xmin, effective_values
                FROM catalog.apply_oem_product_override(
                    @oem_no_1, @values, @expected_xmin, @changed_by, @change_reason);
                """;
            try
            {
                await using var command = dataSource.CreateCommand(sql);
                command.Parameters.AddWithValue("oem_no_1", normalizedOem);
                command.Parameters.AddWithValue("values", NpgsqlDbType.Jsonb, request.Values.GetRawText());
                command.Parameters.AddWithValue("expected_xmin", NpgsqlDbType.Text, (object?)request.RowVersion ?? DBNull.Value);
                command.Parameters.AddWithValue("changed_by", changedBy);
                command.Parameters.AddWithValue("change_reason", NpgsqlDbType.Text, (object?)request.ChangeReason?.Trim() ?? DBNull.Value);
                await using var reader = await command.ExecuteReaderAsync(ct);
                if (!await reader.ReadAsync(ct))
                    return Results.Problem("覆盖保存未返回结果", statusCode: StatusCodes.Status500InternalServerError);
                return Results.Ok(new
                {
                    oemNo1 = normalizedOem,
                    rowVersion = reader.GetString(0),
                    values = ReadJson(reader, 1)
                });
            }
            catch (PostgresException ex) when (ex.SqlState == "P0002")
            {
                return Results.NotFound(new { code = "OEM_CATALOG_PRODUCT_NOT_FOUND", detail = ex.MessageText });
            }
            catch (PostgresException ex) when (ex.SqlState == "40001")
            {
                return Results.Conflict(new { code = "CATALOG_OVERRIDE_CONFLICT", detail = ex.MessageText });
            }
            catch (PostgresException ex) when (ex.SqlState == "22023")
            {
                return Results.BadRequest(new { code = "CATALOG_OVERRIDE_INVALID", detail = ex.MessageText });
            }
        }).WithName("AdminUpdateOemCatalogOverride").WithOpenApi();

        group.MapGet("/products/images/{**oemNo1}", async (string oemNo1, [FromServices] OemCatalogImageService service, CancellationToken ct) =>
        {
            try { return Results.Ok(await service.ListAsync(Uri.UnescapeDataString(oemNo1), ct)); }
            catch (KeyNotFoundException ex) { return Results.NotFound(new { code = "OEM_CATALOG_PRODUCT_NOT_FOUND", detail = ex.Message }); }
            catch (ArgumentException ex) { return Results.BadRequest(new { code = "OEM_NO_1_INVALID", detail = ex.Message }); }
        })
            .WithName("AdminListOemCatalogImages").RequireAuthorization("ReadOnly").WithOpenApi();

        group.MapPost("/products/images/{**oemNo1}", async (
            string oemNo1, int slot, HttpRequest request, [FromServices] OemCatalogImageService service, HttpContext context, CancellationToken ct) =>
        {
            if (slot is < 1 or > 6) return Results.BadRequest(new { code = "CATALOG_IMAGE_SLOT_INVALID", detail = "图片槽位必须在 1-6 之间" });
            if (!request.HasFormContentType) return Results.BadRequest(new { code = "CATALOG_IMAGE_FORM_REQUIRED", detail = "需 multipart/form-data" });
            var file = (await request.ReadFormAsync(ct)).Files.GetFile("file");
            if (file is null) return Results.BadRequest(new { code = "CATALOG_IMAGE_FILE_REQUIRED", detail = "缺 file 字段" });
            try
            {
                var user = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? context.User.FindFirst("sub")?.Value ?? "admin";
                await using var stream = file.OpenReadStream();
                return Results.Ok(await service.UploadAsync(Uri.UnescapeDataString(oemNo1), (short)slot, stream, file.ContentType ?? "image/jpeg", user, ct));
            }
            catch (KeyNotFoundException ex) { return Results.NotFound(new { code = "OEM_CATALOG_PRODUCT_NOT_FOUND", detail = ex.Message }); }
            catch (ArgumentException ex) { return Results.BadRequest(new { code = "OEM_NO_1_INVALID", detail = ex.Message }); }
            catch (InvalidOperationException ex) { return Results.BadRequest(new { code = "CATALOG_IMAGE_INVALID", detail = ex.Message }); }
        }).WithName("AdminUploadOemCatalogImage").RequireAuthorization("Admin").DisableAntiforgery().WithOpenApi();

        group.MapDelete("/products/images/{**oemNo1}", async (string oemNo1, int slot, [FromServices] OemCatalogImageService service, CancellationToken ct) =>
        {
            try { await service.DeleteAsync(Uri.UnescapeDataString(oemNo1), (short)slot, ct); return Results.NoContent(); }
            catch (KeyNotFoundException ex) { return Results.NotFound(new { code = "CATALOG_IMAGE_NOT_FOUND", detail = ex.Message }); }
            catch (ArgumentException ex) { return Results.BadRequest(new { code = "OEM_NO_1_INVALID", detail = ex.Message }); }
            catch (InvalidOperationException ex) { return Results.BadRequest(new { code = "CATALOG_IMAGE_INVALID", detail = ex.Message }); }
        }).WithName("AdminDeleteOemCatalogImage").RequireAuthorization("Admin").WithOpenApi();

        // ===== 产品管理「快捷添加」：写入正式目录 catalog =====
        // WHY: 产品管理主列表、批量查询与公开搜索均读取 catalog.oem_products；
        //   旧实现复用 legacy /api/admin/products 只写 public.products，保存成功后主列表搜不到、
        //   批量查询仍显示未命中，形成「提示已创建但业务不可见」的双存储割裂。
        group.MapPost("/products", async (ProductFormDto form, HttpContext context, NpgsqlDataSource dataSource, CancellationToken ct) =>
        {
            try
            {
                var created = await CreateManualCatalogProductAsync(form, context, dataSource, ct);
                return Results.Created($"/api/admin/oem-catalog/products/{Uri.EscapeDataString(created.OemNoDisplay)}", created);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { code = "CATALOG_PRODUCT_INVALID", title = "产品信息不合法", detail = ex.Message });
            }
            catch (CatalogProductConflictException ex)
            {
                return Results.Conflict(new { code = "OEM_CATALOG_PRODUCT_EXISTS", title = "产品已存在", detail = ex.Message });
            }
            catch (PostgresException ex) when (ex.SqlState == "23505")
            {
                // WHY: 双存储唯一索引兜底，避免并发下定稿落库时把唯一键冲突泄漏为 500
                return Results.Conflict(new { code = "OEM_CATALOG_PRODUCT_EXISTS", title = "产品已存在", detail = "编号或 MR.1 已存在，请核对后重试" });
            }
        }).WithName("AdminCreateOemCatalogProduct").WithOpenApi();

        return app;
    }

    private sealed class CatalogProductConflictException(string message) : Exception(message);

    private static void AddNullable(NpgsqlCommand command, string name, NpgsqlDbType type, object? value) =>
        command.Parameters.AddWithValue(name, type, value ?? DBNull.Value);

    private static void CheckMaxLength(string label, string? value, int max)
    {
        if (!string.IsNullOrEmpty(value) && value.Length > max)
            throw new ArgumentException($"{label} 不能超过 {max} 字符 (当前 {value.Length})");
    }

    // 原始输入值用于展示，只有单一数值（可附单位，如 "1.2 bar" / "10"）才派生检索数值；
    // WHY: 手工建档表单的单向阀数 / 旁通压力等 6 个字段绑定原始文本输入（XxxRaw），
    //   若不按此口径解析，form 上的数值字段恒为 null，客户录入内容会静默丢失（与旧产品表单口径一致）。
    private static readonly Regex ScalarWithOptionalUnit = new(
        @"^\s*([+-]?\d+(?:[\.,]\d+)?)\s*(?:[a-zA-Z°%]+)?\s*$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static (string? Raw, decimal? Value) NormalizeRawDecimal(string? rawInput, decimal? numericInput)
    {
        var raw = string.IsNullOrWhiteSpace(rawInput) ? null : rawInput.Trim();
        if (numericInput.HasValue || raw is null) return (raw, numericInput);

        var match = ScalarWithOptionalUnit.Match(raw);
        if (!match.Success) return (raw, null);
        var candidate = match.Groups[1].Value.Replace(',', '.');
        return decimal.TryParse(candidate, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? (raw, value)
            : (raw, null);
    }

    private static (string? Raw, int? Value) NormalizeRawInt(string? rawInput, int? numericInput)
    {
        var (raw, parsed) = NormalizeRawDecimal(rawInput, numericInput);
        if (numericInput.HasValue || parsed is null || parsed != decimal.Truncate(parsed.Value) ||
            parsed < int.MinValue || parsed > int.MaxValue)
            return (raw, numericInput);
        return (raw, decimal.ToInt32(parsed.Value));
    }

    private static string XrefKey(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "" : Regex.Replace(value.Trim().ToUpperInvariant(), @"\s+", " ");

    private static void PutDecimal(Dictionary<string, object?> target, string key, decimal? value)
    {
        if (value is not null) target[key] = value;
    }

    private static void PutText(Dictionary<string, object?> target, string key, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value)) target[key] = value.Trim();
    }

    private sealed record ManualCatalogProductCreated(
        long Id, string OemNoDisplay, string OemNo1, string? Oem2, string? ProductName1, string Type, string? Mr1);

    private static async Task<ManualCatalogProductCreated> CreateManualCatalogProductAsync(
        ProductFormDto form, HttpContext context, NpgsqlDataSource dataSource, CancellationToken ct)
    {
        var rawAnchor = ResolveManualCatalogAnchorRaw(form);
        var display = StagingKeyNormalizer.NormalizeOemNo1(rawAnchor)
            ?? throw new ArgumentException("请至少填写 OEM 2、MR.1 或一条交叉引用 OEM NO.3");
        // WHY: display 会折叠连续空白，但 legacy products.oem_no_display 保留原始大小写与内部空白（varchar(50)）；
        //   只校验 display 时，超长原始输入（如大量连续空格）会穿透校验并在写 legacy 时触发 22001 → 500。
        CheckMaxLength("OEM NO 1", rawAnchor, 50);
        CheckMaxLength("OEM NO 1", display, 50);
        // WHY: 落库键必须与数据库 catalog.normalize_oem_no1 同口径（仅去空白、保留 - / . 等符号），
        //   否则新建含符号锚点后，编辑抽屉保存覆盖、图片上传/删除、交叉/机型分页都按 display 查不到行。
        //   紧凑键只用于查重/重叠检测，防止仅分隔符不同的变体建出同号双产品。
        var catalogKey = CatalogKeyOf(display);
        var compactKey = CompactCatalogKey(display);
        if (compactKey.Length == 0)
            throw new ArgumentException("请至少填写 OEM 2、MR.1 或一条交叉引用 OEM NO.3（须包含字母或数字）");

        CheckMaxLength("产品名 1", form.ProductName1, 100);
        CheckMaxLength("产品名 2", form.ProductName2, 100);
        CheckMaxLength("类型", form.Type, 50);
        CheckMaxLength("Media", form.Media, 100);
        CheckMaxLength("MediaModel", form.MediaModel, 100);
        CheckMaxLength("D7", form.D7Thread, 100);
        CheckMaxLength("D8", form.D8Thread, 100);
        CheckMaxLength("Efficiency1", form.Efficiency1, 100);
        CheckMaxLength("Efficiency2", form.Efficiency2, 100);
        CheckMaxLength("SealingMaterial", form.SealingMaterial, 100);
        CheckMaxLength("TempRange", form.TempRange, 100);

        string? mr1 = null;
        if (!string.IsNullOrWhiteSpace(form.Mr1))
        {
            mr1 = form.Mr1.Trim().ToUpperInvariant();
            if (!Regex.IsMatch(mr1, "^[A-Za-z0-9_-]{1,10}$"))
                throw new ArgumentException("MR.1 格式必须为 1-10 位字母/数字/下划线/连字符");
        }

        // 交叉引用：仅保留品牌与号码都填写的有效行；按归一化键去重，避免撞 catalog 唯一约束。
        var xrefRows = new List<(string NameKey, string? Name, string BrandKey, string Brand, string No3Key, string No3)>();
        var seenXref = new HashSet<string>();
        foreach (var x in form.CrossReferences ?? new List<XrefInput>())
        {
            if (x is null) continue;
            var brand = x.OemBrand?.Trim();
            var no3 = x.OemNo3?.Trim();
            if (string.IsNullOrEmpty(brand) || string.IsNullOrEmpty(no3)) continue;
            CheckMaxLength("OEM Brand", brand, 100);
            CheckMaxLength("OEM NO.3", no3, 100);
            var name = x.ProductName1?.Trim();
            CheckMaxLength("交叉引用产品名", name, 100);
            var nameKey = XrefKey(name);
            var brandKey = XrefKey(brand);
            var no3Key = XrefKey(no3);
            if (!seenXref.Add($"{nameKey}\u0001{brandKey}\u0001{no3Key}")) continue;
            xrefRows.Add((nameKey, string.IsNullOrEmpty(name) ? null : name, brandKey, brand, no3Key, no3));
        }

        var appRows = (form.MachineApplications ?? new List<MachineAppInput>())
            .Where(a => a is not null && (!string.IsNullOrWhiteSpace(a.MachineBrand) || !string.IsNullOrWhiteSpace(a.MachineModel)))
            .ToList();

        // WHY: 表单这 6 个字段提交原始文本（XxxRaw），后端规格/legacy 列为数值；
        //   先按旧表单同一口径解析，再写入 spec_payload 与 legacy 投影，避免客户录入静默丢失。
        var noCheckValves = NormalizeRawInt(form.NoCheckValvesRaw, form.NoCheckValves);
        var noBypassValves = NormalizeRawInt(form.NoBypassValvesRaw, form.NoBypassValves);
        var bypassValveLr = NormalizeRawDecimal(form.BypassValveLrRaw, form.BypassValveLr);
        var bypassValveHr = NormalizeRawDecimal(form.BypassValveHrRaw, form.BypassValveHr);
        var bypassPressure = NormalizeRawDecimal(form.BypassPressureRaw, form.BypassPressure);
        var collapsePressureBar = NormalizeRawDecimal(form.CollapsePressureBarRaw, form.CollapsePressureBar);

        // 规格字段沿用 catalog 现有 spec_payload 键名，公开搜索/管理列表/编辑抽屉共用同一读取口径。
        var spec = new Dictionary<string, object?>();
        PutDecimal(spec, "d1", form.D1Mm); PutDecimal(spec, "d2", form.D2Mm);
        PutDecimal(spec, "d3", form.D3Mm); PutDecimal(spec, "d4", form.D4Mm);
        PutDecimal(spec, "h1", form.H1Mm); PutDecimal(spec, "h2", form.H2Mm);
        PutDecimal(spec, "h3", form.H3Mm); PutDecimal(spec, "h4", form.H4Mm);
        PutText(spec, "d7", form.D7Thread); PutText(spec, "d8", form.D8Thread);
        PutText(spec, "media", form.Media); PutText(spec, "media_model", form.MediaModel);
        PutText(spec, "seal_material", form.SealingMaterial);
        PutText(spec, "efficiency_1", form.Efficiency1); PutText(spec, "efficiency_2", form.Efficiency2);
        // 其余表单字段原样保存在 spec_payload，避免快捷添加录入的信息丢失。
        PutDecimal(spec, "no_check_valves", noCheckValves.Value);
        PutDecimal(spec, "no_bypass_valves", noBypassValves.Value);
        PutDecimal(spec, "bypass_valve_lr", bypassValveLr.Value);
        PutDecimal(spec, "bypass_valve_hr", bypassValveHr.Value);
        PutDecimal(spec, "bypass_pressure", bypassPressure.Value);
        PutDecimal(spec, "collapse_pressure_bar", collapsePressureBar.Value);
        PutText(spec, "temp_range", form.TempRange);
        PutDecimal(spec, "qty_per_carton", form.QtyPerCarton);
        PutDecimal(spec, "weight_kgs", form.WeightKgs);
        PutDecimal(spec, "carton_length_mm", form.CartonLengthMm);
        PutDecimal(spec, "carton_width_mm", form.CartonWidthMm);
        PutDecimal(spec, "carton_height_mm", form.CartonHeightMm);
        PutDecimal(spec, "master_box_qty", form.MasterBoxQty);
        PutDecimal(spec, "master_box_weight_kgs", form.MasterBoxWeightKgs);
        PutDecimal(spec, "master_box_length_mm", form.MasterBoxLengthMm);
        PutDecimal(spec, "master_box_width_mm", form.MasterBoxWidthMm);
        PutDecimal(spec, "master_box_height_mm", form.MasterBoxHeightMm);
        if (form.CartonLengthMm is not null && form.CartonWidthMm is not null && form.CartonHeightMm is not null)
            spec["volume_per_carton_m3"] = Math.Round(form.CartonLengthMm.Value * form.CartonWidthMm.Value * form.CartonHeightMm.Value / 1_000_000_000m, 6);

        var names = new List<string>();
        if (!string.IsNullOrWhiteSpace(form.ProductName1)) names.Add(form.ProductName1.Trim());

        // 手工录入的主信息字段写入 override，与目录编辑抽屉/覆盖审计保持同一存储。
        var overrideValues = new Dictionary<string, object?>();
        if (!string.IsNullOrWhiteSpace(form.ProductName2)) overrideValues["productName2"] = form.ProductName2.Trim();
        if (!string.IsNullOrWhiteSpace(form.Type)) overrideValues["type"] = form.Type.Trim();
        if (!string.IsNullOrWhiteSpace(form.Remark)) overrideValues["remark"] = form.Remark.Trim();
        // WHY: 目录层没有独立 oem_2 列，编辑抽屉与详情回填均读 override_values.oem2；
        //   建档时漏写会让新建表单填写的 OEM 2 在保存后从详情/编辑中消失。
        if (!string.IsNullOrWhiteSpace(form.Oem2)) overrideValues["oem2"] = form.Oem2.Trim();

        var changedBy = context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value
            ?? context.User.FindFirst("sub")?.Value
            ?? "admin";

        await using var conn = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        await using (var lockCmd = new NpgsqlCommand("SELECT pg_advisory_xact_lock(7740003)", conn, tx))
            await lockCmd.ExecuteNonQueryAsync(ct);

        await using (var existsCmd = new NpgsqlCommand("""
            SELECT 1 FROM catalog.oem_products
            WHERE regexp_replace(upper(oem_key), '[^A-Za-z0-9]', '', 'g') = @compact
            LIMIT 1
            """, conn, tx))
        {
            existsCmd.Parameters.AddWithValue("compact", compactKey);
            if (await existsCmd.ExecuteScalarAsync(ct) is not null)
                throw new CatalogProductConflictException($"产品已存在 (OEM NO 1={display})");
        }

        // WHY: legacy products 是公开 SSR 详情页与旧搜索的读取源，oem_no_normalized 同样有唯一约束；
        //   紧凑归一化预检避免 catalog 未冲突但 legacy 唯一键冲突时落入未捕获 500。
        await using (var legacyExistsCmd = new NpgsqlCommand("""
            SELECT 1 FROM public.products
            WHERE regexp_replace(upper(oem_no_normalized), '[^A-Za-z0-9]', '', 'g') = @compact
            LIMIT 1
            """, conn, tx))
        {
            legacyExistsCmd.Parameters.AddWithValue("compact", compactKey);
            if (await legacyExistsCmd.ExecuteScalarAsync(ct) is not null)
                throw new CatalogProductConflictException($"产品已存在 (OEM NO 1={display})");
        }

        // WHY: 若候选锚点已是其他产品的 OEM NO.3 交叉引用，再建一条同号产品会让批量查询/公开检索
        //   对同一编号命中两个产品，形成同号双产品歧义（实测可复现），必须在写库前拦截并返回 409。
        //   两侧均采用与 batch-lookup 完全一致的紧凑归一化，覆盖连字符/斜杠/空格变体。
        await using (var xrefOwnerCmd = new NpgsqlCommand("""
            SELECT p.oem_no_1_display
            FROM catalog.oem_cross_references x
            JOIN catalog.oem_products p ON p.id = x.oem_product_id
            WHERE regexp_replace(lower(x.oem_no_3), '[^a-z0-9]', '', 'g') = lower(@compact)
              AND regexp_replace(upper(p.oem_key), '[^A-Za-z0-9]', '', 'g') <> @compact
            LIMIT 1
            """, conn, tx))
        {
            xrefOwnerCmd.Parameters.AddWithValue("compact", compactKey);
            if (await xrefOwnerCmd.ExecuteScalarAsync(ct) is string owner)
                throw new CatalogProductConflictException($"编号 {display} 已被产品 {owner} 用作交叉引用 OEM NO.3，不能重复建档");
        }

        // WHY: catalog.set_oem_mr1_mapping 与 legacy products.mr_1 均要求生效 MR.1 全局唯一；
        //   写库前先检查，把 PostgreSQL 23505 转为可读的 409，避免未捕获异常返回 500。
        if (mr1 is not null)
        {
            await using var mr1OwnerCmd = new NpgsqlCommand("""
                SELECT 'catalog' FROM catalog.oem_mr1_mappings WHERE mr1 = @mr1 AND ended_at IS NULL LIMIT 1
                """, conn, tx);
            mr1OwnerCmd.Parameters.AddWithValue("mr1", mr1);
            if (await mr1OwnerCmd.ExecuteScalarAsync(ct) is not null)
                throw new CatalogProductConflictException($"MR.1 {mr1} 已关联到其他产品");
        }

        long batchId;
        await using (var batchCmd = new NpgsqlCommand(
            "SELECT id FROM staging.import_batches WHERE specs_file_name = '__manual_admin__' ORDER BY id LIMIT 1", conn, tx))
        {
            batchId = await batchCmd.ExecuteScalarAsync(ct) is long id
                ? id
                : throw new InvalidOperationException("手动录入批次未初始化，请先执行迁移 064_catalog_manual_products.sql");
        }

        long productId;
        string category;
        await using (var insertProduct = new NpgsqlCommand("""
            INSERT INTO catalog.oem_products
                (oem_no_1_normalized, oem_no_1_display, product_name_candidates, spec_payload,
                 spec_conflict_field_count, source_batch_id, product_category, updated_at)
            VALUES (@norm, @display, @names::jsonb, @spec::jsonb, 0, @batch,
                    COALESCE(NULLIF(@category, ''), catalog.product_family_of(COALESCE(@product_name, '')), 'others'),
                    now())
            RETURNING id, product_category;
            """, conn, tx))
        {
            insertProduct.Parameters.AddWithValue("norm", catalogKey);  // 与 catalog.normalize_oem_no1 同口径，保证读路径按 display 可定位
            insertProduct.Parameters.AddWithValue("display", display);
            insertProduct.Parameters.AddWithValue("names", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(names));
            insertProduct.Parameters.AddWithValue("spec", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(spec));
            insertProduct.Parameters.AddWithValue("batch", batchId);
            insertProduct.Parameters.AddWithValue("category", NpgsqlDbType.Text,
                string.IsNullOrWhiteSpace(form.Type) ? DBNull.Value : form.Type.Trim().ToLowerInvariant());
            insertProduct.Parameters.AddWithValue("product_name", NpgsqlDbType.Text,
                string.IsNullOrWhiteSpace(form.ProductName1) ? DBNull.Value : form.ProductName1.Trim());
            await using var reader = await insertProduct.ExecuteReaderAsync(ct);
            await reader.ReadAsync(ct);
            productId = reader.GetInt64(0);
            category = reader.GetString(1);
        }

        if (overrideValues.Count > 0)
        {
            await using var insertOverride = new NpgsqlCommand("""
                INSERT INTO catalog.oem_product_overrides (oem_product_id, override_values, updated_by, change_reason)
                VALUES (@pid, @values::jsonb, @by, 'manual_create');
                """, conn, tx);
            insertOverride.Parameters.AddWithValue("pid", productId);
            insertOverride.Parameters.AddWithValue("values", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(overrideValues));
            insertOverride.Parameters.AddWithValue("by", changedBy);
            await insertOverride.ExecuteNonQueryAsync(ct);
        }

        var rowNo = 0;
        foreach (var x in xrefRows)
        {
            rowNo++;
            await using var insertXref = new NpgsqlCommand("""
                INSERT INTO catalog.oem_cross_references
                    (oem_product_id, source_batch_id, product_name_key, product_name_1,
                     oem_brand_key, oem_brand, oem_no_3_key, oem_no_3, source_row_nos, merged_source_row_count)
                VALUES (@pid, @batch, @pk, @pn, @bk, @brand, @nk, @no3, ARRAY[@rowno]::integer[], 1);
                """, conn, tx);
            insertXref.Parameters.AddWithValue("pid", productId);
            insertXref.Parameters.AddWithValue("batch", batchId);
            insertXref.Parameters.AddWithValue("pk", x.NameKey);
            insertXref.Parameters.AddWithValue("pn", NpgsqlDbType.Text, (object?)x.Name ?? DBNull.Value);
            insertXref.Parameters.AddWithValue("bk", x.BrandKey);
            insertXref.Parameters.AddWithValue("brand", x.Brand);
            insertXref.Parameters.AddWithValue("nk", x.No3Key);
            insertXref.Parameters.AddWithValue("no3", x.No3);
            insertXref.Parameters.AddWithValue("rowno", rowNo);
            await insertXref.ExecuteNonQueryAsync(ct);
        }

        rowNo = 0;
        foreach (var a in appRows)
        {
            rowNo++;
            var rowHash = StagingKeyNormalizer.ComputeRowHash([
                a.MachineBrand, a.MachineModel, a.ModelName, a.EngineBrand, a.EngineType, a.EngineModel
            ]);
            await using var insertApp = new NpgsqlCommand("""
                INSERT INTO catalog.oem_machine_applications
                    (oem_product_id, source_batch_id, source_application_id, source_row_no,
                     machine_brand, machine_model, model_name, engine_brand, engine_type, engine_energy,
                     production_date, power, engine_model, row_hash, raw_payload)
                VALUES (@pid, @batch, nextval('catalog.manual_machine_application_seq'), @rowno,
                        @mb, @mm, @model, @eb, @et, @energy, @pdate, @power, @emodel, @hash, @raw::jsonb);
                """, conn, tx);
            insertApp.Parameters.AddWithValue("pid", productId);
            insertApp.Parameters.AddWithValue("batch", batchId);
            insertApp.Parameters.AddWithValue("rowno", rowNo);
            insertApp.Parameters.AddWithValue("mb", NpgsqlDbType.Text, (object?)a.MachineBrand?.Trim() ?? DBNull.Value);
            insertApp.Parameters.AddWithValue("mm", NpgsqlDbType.Text, (object?)a.MachineModel?.Trim() ?? DBNull.Value);
            insertApp.Parameters.AddWithValue("model", NpgsqlDbType.Text, (object?)a.ModelName?.Trim() ?? DBNull.Value);
            insertApp.Parameters.AddWithValue("eb", NpgsqlDbType.Text, (object?)a.EngineBrand?.Trim() ?? DBNull.Value);
            insertApp.Parameters.AddWithValue("et", NpgsqlDbType.Text, (object?)a.EngineType?.Trim() ?? DBNull.Value);
            insertApp.Parameters.AddWithValue("energy", NpgsqlDbType.Text, (object?)a.EngineEnergy?.Trim() ?? DBNull.Value);
            insertApp.Parameters.AddWithValue("pdate", NpgsqlDbType.Text,
                (object?)a.ProductionDateStart?.ToString("yyyy-MM-dd") ?? DBNull.Value);
            insertApp.Parameters.AddWithValue("power", NpgsqlDbType.Text, (object?)a.Power?.Trim() ?? DBNull.Value);
            insertApp.Parameters.AddWithValue("emodel", NpgsqlDbType.Text, (object?)a.EngineModel?.Trim() ?? DBNull.Value);
            insertApp.Parameters.AddWithValue("hash", rowHash);
            insertApp.Parameters.AddWithValue("raw", NpgsqlDbType.Jsonb, JsonSerializer.Serialize(a));
            await insertApp.ExecuteNonQueryAsync(ct);
        }

        if (mr1 is not null)
        {
            await using var mr1Cmd = new NpgsqlCommand(
                "SELECT catalog.set_oem_mr1_mapping(@norm, @mr1, @by, 'manual_create')", conn, tx);
            mr1Cmd.Parameters.AddWithValue("norm", catalogKey);
            mr1Cmd.Parameters.AddWithValue("mr1", mr1);
            mr1Cmd.Parameters.AddWithValue("by", changedBy);
            await mr1Cmd.ExecuteNonQueryAsync(ct);
        }

        // 同步写入 legacy products/xrefs/apps：公开旧搜索、SEO SSR 详情页与 sitemap 仍读取 legacy 表，
        // 只写 catalog 会导致新加产品在直接打开详情 URL 时 404。同一事务保证两套存储一致。
        var legacyDisplay = rawAnchor!;
        // WHY: 与 migration 067 的 catalog→public 投影一致（oem_no_normalized = oem_key），且公共关系/检索
        //   按 display 归一化（仅去空白）查 legacy 行，写紧凑键会让含符号锚点在 legacy 侧查不到。
        var legacyNormalized = catalogKey;
        string? legacyMr1 = null;
        long legacyProductId;
        await using (var insertLegacy = new NpgsqlCommand("""
            INSERT INTO products
                (oem_no_normalized, oem_no_display, remark, product_name_1, product_name_2, type, mr_1, oem_2, is_published,
                 d1_mm, d2_mm, d3_mm, d4_mm, h1_mm, h2_mm, h3_mm, h4_mm, d7_thread, d8_thread,
                 media, no_check_valves, no_bypass_valves, media_model, sealing_material, efficiency_1, efficiency_2,
                 bypass_valve_lr, bypass_valve_hr, bypass_pressure, collapse_pressure_bar, temp_range,
                 qty_per_carton, weight_kgs, carton_length_mm, carton_width_mm, carton_height_mm,
                 master_box_qty, master_box_weight_kgs, master_box_length_mm, master_box_width_mm, master_box_height_mm,
                 volume_per_carton_m3, catalog_product_id, created_at, updated_at,
                 no_check_valves_raw, no_bypass_valves_raw, bypass_valve_lr_raw, bypass_valve_hr_raw,
                 bypass_pressure_raw, collapse_pressure_bar_raw)
            VALUES
                (@norm, @display, @remark, @pn1, @pn2, @type, @mr1, @oem2, @published,
                 @d1, @d2, @d3, @d4, @h1, @h2, @h3, @h4, @d7, @d8,
                 @media, @ncv, @nbv, @mm, @seal, @eff1, @eff2,
                 @bvlr, @bvhr, @bp, @cp, @temp,
                 @qpc, @weight, @cl, @cw, @ch,
                 @mbq, @mbw, @mbl, @mbw2, @mbh,
                 @vol, @catalogPid, (now() AT TIME ZONE 'UTC'), (now() AT TIME ZONE 'UTC'),
                 @ncvr, @nbvr, @bvlrr, @bvhrr, @bpr, @cpr)
            RETURNING id;
            """, conn, tx))
        {
            AddNullable(insertLegacy, "catalogPid", NpgsqlDbType.Bigint, productId);
            AddNullable(insertLegacy, "norm", NpgsqlDbType.Varchar, legacyNormalized);
            AddNullable(insertLegacy, "display", NpgsqlDbType.Varchar, legacyDisplay);
            AddNullable(insertLegacy, "remark", NpgsqlDbType.Text, form.Remark?.Trim());
            AddNullable(insertLegacy, "pn1", NpgsqlDbType.Text, form.ProductName1?.Trim());
            AddNullable(insertLegacy, "pn2", NpgsqlDbType.Text, form.ProductName2?.Trim());
            AddNullable(insertLegacy, "type", NpgsqlDbType.Varchar, category);
            AddNullable(insertLegacy, "mr1", NpgsqlDbType.Varchar, legacyMr1);
            // WHY: OEM 2 留空时必须落 NULL 而非空串，避免 legacy 视图/检索把空串当成有效编号
            AddNullable(insertLegacy, "oem2", NpgsqlDbType.Text,
                string.IsNullOrWhiteSpace(form.Oem2) ? DBNull.Value : form.Oem2.Trim());
            AddNullable(insertLegacy, "published", NpgsqlDbType.Boolean, form.IsPublished);
            AddNullable(insertLegacy, "d1", NpgsqlDbType.Numeric, form.D1Mm);
            AddNullable(insertLegacy, "d2", NpgsqlDbType.Numeric, form.D2Mm);
            AddNullable(insertLegacy, "d3", NpgsqlDbType.Numeric, form.D3Mm);
            AddNullable(insertLegacy, "d4", NpgsqlDbType.Numeric, form.D4Mm);
            AddNullable(insertLegacy, "h1", NpgsqlDbType.Numeric, form.H1Mm);
            AddNullable(insertLegacy, "h2", NpgsqlDbType.Numeric, form.H2Mm);
            AddNullable(insertLegacy, "h3", NpgsqlDbType.Numeric, form.H3Mm);
            AddNullable(insertLegacy, "h4", NpgsqlDbType.Numeric, form.H4Mm);
            AddNullable(insertLegacy, "d7", NpgsqlDbType.Text, form.D7Thread?.Trim());
            AddNullable(insertLegacy, "d8", NpgsqlDbType.Text, form.D8Thread?.Trim());
            AddNullable(insertLegacy, "media", NpgsqlDbType.Text, form.Media?.Trim());
            AddNullable(insertLegacy, "ncv", NpgsqlDbType.Integer, noCheckValves.Value);
            AddNullable(insertLegacy, "nbv", NpgsqlDbType.Integer, noBypassValves.Value);
            AddNullable(insertLegacy, "mm", NpgsqlDbType.Text, form.MediaModel?.Trim());
            AddNullable(insertLegacy, "seal", NpgsqlDbType.Text, form.SealingMaterial?.Trim());
            AddNullable(insertLegacy, "eff1", NpgsqlDbType.Text, form.Efficiency1?.Trim());
            AddNullable(insertLegacy, "eff2", NpgsqlDbType.Text, form.Efficiency2?.Trim());
            AddNullable(insertLegacy, "bvlr", NpgsqlDbType.Numeric, bypassValveLr.Value);
            AddNullable(insertLegacy, "bvhr", NpgsqlDbType.Numeric, bypassValveHr.Value);
            AddNullable(insertLegacy, "bp", NpgsqlDbType.Numeric, bypassPressure.Value);
            AddNullable(insertLegacy, "cp", NpgsqlDbType.Numeric, collapsePressureBar.Value);
            AddNullable(insertLegacy, "temp", NpgsqlDbType.Text, form.TempRange?.Trim());
            AddNullable(insertLegacy, "ncvr", NpgsqlDbType.Text, noCheckValves.Raw);
            AddNullable(insertLegacy, "nbvr", NpgsqlDbType.Text, noBypassValves.Raw);
            AddNullable(insertLegacy, "bvlrr", NpgsqlDbType.Text, bypassValveLr.Raw);
            AddNullable(insertLegacy, "bvhrr", NpgsqlDbType.Text, bypassValveHr.Raw);
            AddNullable(insertLegacy, "bpr", NpgsqlDbType.Text, bypassPressure.Raw);
            AddNullable(insertLegacy, "cpr", NpgsqlDbType.Text, collapsePressureBar.Raw);
            AddNullable(insertLegacy, "qpc", NpgsqlDbType.Integer, form.QtyPerCarton);
            AddNullable(insertLegacy, "weight", NpgsqlDbType.Numeric, form.WeightKgs);
            AddNullable(insertLegacy, "cl", NpgsqlDbType.Numeric, form.CartonLengthMm);
            AddNullable(insertLegacy, "cw", NpgsqlDbType.Numeric, form.CartonWidthMm);
            AddNullable(insertLegacy, "ch", NpgsqlDbType.Numeric, form.CartonHeightMm);
            AddNullable(insertLegacy, "mbq", NpgsqlDbType.Integer, form.MasterBoxQty);
            AddNullable(insertLegacy, "mbw", NpgsqlDbType.Numeric, form.MasterBoxWeightKgs);
            AddNullable(insertLegacy, "mbl", NpgsqlDbType.Numeric, form.MasterBoxLengthMm);
            AddNullable(insertLegacy, "mbw2", NpgsqlDbType.Numeric, form.MasterBoxWidthMm);
            AddNullable(insertLegacy, "mbh", NpgsqlDbType.Numeric, form.MasterBoxHeightMm);
            AddNullable(insertLegacy, "vol", NpgsqlDbType.Numeric, spec.TryGetValue("volume_per_carton_m3", out var vol) ? vol : null);
            legacyProductId = (long)(await insertLegacy.ExecuteScalarAsync(ct))!;
        }

        rowNo = 0;
        foreach (var x in xrefRows)
        {
            rowNo++;
            await using var insertLegacyXref = new NpgsqlCommand("""
                INSERT INTO cross_references
                    (product_id, product_name_1, oem_brand, oem_no_3, is_discontinued, created_at, is_published, machine_type, sort_order)
                VALUES (@pid, @pn, @brand, @no3, false, (now() AT TIME ZONE 'UTC'), true, 'others', @sort);
                """, conn, tx);
            insertLegacyXref.Parameters.AddWithValue("pid", legacyProductId);
            AddNullable(insertLegacyXref, "pn", NpgsqlDbType.Varchar, x.Name);
            insertLegacyXref.Parameters.AddWithValue("brand", x.Brand);
            insertLegacyXref.Parameters.AddWithValue("no3", x.No3);
            insertLegacyXref.Parameters.AddWithValue("sort", rowNo);
            await insertLegacyXref.ExecuteNonQueryAsync(ct);
        }

        rowNo = 0;
        foreach (var a in appRows)
        {
            rowNo++;
            await using var insertLegacyApp = new NpgsqlCommand("""
                INSERT INTO machine_applications
                    (product_id, machine_brand, machine_model, model_name, engine_brand, engine_type, engine_energy,
                     production_date_start, production_date_end, power, engine_model, is_ongoing, is_discontinued, created_at)
                VALUES (@pid, @mb, @mm, @model, @eb, @et, @energy, @pds, @pde, @power, @emodel, true, false, (now() AT TIME ZONE 'UTC'));
                """, conn, tx);
            insertLegacyApp.Parameters.AddWithValue("pid", legacyProductId);
            AddNullable(insertLegacyApp, "mb", NpgsqlDbType.Varchar, a.MachineBrand?.Trim());
            AddNullable(insertLegacyApp, "mm", NpgsqlDbType.Varchar, a.MachineModel?.Trim());
            AddNullable(insertLegacyApp, "model", NpgsqlDbType.Varchar, a.ModelName?.Trim());
            AddNullable(insertLegacyApp, "eb", NpgsqlDbType.Text, a.EngineBrand?.Trim());
            AddNullable(insertLegacyApp, "et", NpgsqlDbType.Text, a.EngineType?.Trim());
            AddNullable(insertLegacyApp, "energy", NpgsqlDbType.Text, a.EngineEnergy?.Trim());
            AddNullable(insertLegacyApp, "pds", NpgsqlDbType.Timestamp, a.ProductionDateStart);
            AddNullable(insertLegacyApp, "pde", NpgsqlDbType.Timestamp, a.ProductionDateEnd);
            AddNullable(insertLegacyApp, "power", NpgsqlDbType.Text, a.Power?.Trim());
            AddNullable(insertLegacyApp, "emodel", NpgsqlDbType.Text, a.EngineModel?.Trim());
            await insertLegacyApp.ExecuteNonQueryAsync(ct);
        }

        // 与旧版产品创建流程一致：写轻量索引重建信号，由 IndexReplayWorker 同步 Meili。
        // 缺少此信号会导致旧聚合搜索（Meili 主链路）无法检索到新快捷添加的产品。
        await using var insertPending = new NpgsqlCommand("""
            INSERT INTO search_index_pending (operation, payload, retry_count, created_at, next_retry_at)
            VALUES ('index', @payload::jsonb, 0, (now() AT TIME ZONE 'UTC'), (now() AT TIME ZONE 'UTC'));
            """, conn, tx);
        insertPending.Parameters.AddWithValue("payload",
            JsonSerializer.Serialize(new { product_id = legacyProductId, trigger = "catalog_manual_create" }));
        await insertPending.ExecuteNonQueryAsync(ct);

        await tx.CommitAsync(ct);
        return new ManualCatalogProductCreated(productId, display, catalogKey, form.Oem2?.Trim(), names.FirstOrDefault(), category, mr1);
    }

    private static JsonElement ReadJson(NpgsqlDataReader reader, int ordinal) =>
        JsonSerializer.Deserialize<JsonElement>(reader.GetString(ordinal));

    private static string BuildProductManagementItemsSql(string fromSql) => $"""
        WITH page AS MATERIALIZED (
            SELECT p.id, p.oem_no_1_display, p.oem_no_1_normalized, p.product_category, p.updated_at,
                   e.effective_product_names, e.effective_spec_payload
            {fromSql}
            ORDER BY p.oem_no_1_normalized
            LIMIT @limit OFFSET @offset
        )
        SELECT page.id, page.oem_no_1_display,
               (SELECT string_agg(DISTINCT x.oem_brand, ', ' ORDER BY x.oem_brand)
                FROM catalog.oem_cross_references x WHERE x.oem_product_id = page.id AND x.oem_brand IS NOT NULL
                 AND (@query IS NULL OR regexp_replace(lower(x.oem_no_3), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%')),
               (SELECT string_agg(DISTINCT x.oem_no_3, ', ' ORDER BY x.oem_no_3)
                FROM catalog.oem_cross_references x WHERE x.oem_product_id = page.id AND x.oem_no_3 IS NOT NULL
                 AND (@query IS NULL OR regexp_replace(lower(x.oem_no_3), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%')),
               page.effective_product_names->>0 AS product_name_1,
               page.product_category,
               catalog.spec_number(page.effective_spec_payload, 'd1'), catalog.spec_number(page.effective_spec_payload, 'd2'),
               catalog.spec_number(page.effective_spec_payload, 'd3'), catalog.spec_number(page.effective_spec_payload, 'd4'),
               catalog.spec_number(page.effective_spec_payload, 'h1'), catalog.spec_number(page.effective_spec_payload, 'h2'),
               catalog.spec_number(page.effective_spec_payload, 'h3'), catalog.spec_number(page.effective_spec_payload, 'h4'),
               page.effective_spec_payload->>'d7', page.effective_spec_payload->>'d8',
               page.effective_spec_payload->>'media', page.effective_spec_payload->>'media_model',
               page.updated_at,
               (SELECT COALESCE(jsonb_agg(jsonb_build_object('oemBrand', x.oem_brand, 'oemNo3', x.oem_no_3)
                                          ORDER BY x.oem_brand, x.oem_no_3), '[]'::jsonb)::text
                FROM catalog.oem_cross_references x
                WHERE x.oem_product_id = page.id
                  AND (@query IS NULL
                       OR regexp_replace(lower(x.oem_no_3), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'
                       OR NOT EXISTS (
                           SELECT 1 FROM catalog.oem_cross_references qm
                           WHERE qm.oem_product_id = page.id
                             AND regexp_replace(lower(qm.oem_no_3), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'))),
               (SELECT m.mr1 FROM catalog.oem_mr1_mappings m
                 WHERE m.oem_product_id = page.id AND m.ended_at IS NULL LIMIT 1),
               (SELECT o.override_values->>'oem2' FROM catalog.oem_product_overrides o
                 WHERE o.oem_product_id = page.id)
        FROM page
        ORDER BY page.oem_no_1_normalized;
        """;

    private static string BuildProductManagementItemsSqlFastPath() => """
        WITH page AS MATERIALIZED (
            SELECT p.id, p.oem_no_1_display, p.oem_no_1_normalized, p.product_category, p.updated_at,
                   e.effective_product_names, e.effective_spec_payload
            FROM (
                SELECT id, oem_no_1_display, oem_no_1_normalized, product_category, updated_at, spec_payload, product_name_candidates
                FROM catalog.oem_products
                ORDER BY oem_no_1_normalized
                LIMIT @limit OFFSET @offset
            ) p
            LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id = p.id
            CROSS JOIN LATERAL (
                SELECT p.spec_payload || jsonb_strip_nulls(jsonb_build_object(
                    'd1', o.override_values->'d1', 'd2', o.override_values->'d2',
                    'd3', o.override_values->'d3', 'd4', o.override_values->'d4',
                    'h1', o.override_values->'h1', 'h2', o.override_values->'h2',
                    'h3', o.override_values->'h3', 'h4', o.override_values->'h4',
                    'd7', o.override_values->'d7', 'd8', o.override_values->'d8',
                    'media', o.override_values->'media', 'media_model', o.override_values->'mediaModel',
                    'seal_material', o.override_values->'sealingMaterial',
                    'efficiency_1', o.override_values->'efficiency1', 'efficiency_2', o.override_values->'efficiency2'
                )) AS effective_spec_payload,
                CASE WHEN o.override_values->>'productName1' IS NOT NULL
                     THEN jsonb_build_array(o.override_values->>'productName1')
                     ELSE p.product_name_candidates END AS effective_product_names
            ) e
        )
        SELECT page.id, page.oem_no_1_display,
               (SELECT string_agg(DISTINCT x.oem_brand, ', ' ORDER BY x.oem_brand)
                FROM catalog.oem_cross_references x WHERE x.oem_product_id = page.id AND x.oem_brand IS NOT NULL),
               (SELECT string_agg(DISTINCT x.oem_no_3, ', ' ORDER BY x.oem_no_3)
                FROM catalog.oem_cross_references x WHERE x.oem_product_id = page.id AND x.oem_no_3 IS NOT NULL),
               page.effective_product_names->>0 AS product_name_1,
               page.product_category,
               catalog.spec_number(page.effective_spec_payload, 'd1'), catalog.spec_number(page.effective_spec_payload, 'd2'),
               catalog.spec_number(page.effective_spec_payload, 'd3'), catalog.spec_number(page.effective_spec_payload, 'd4'),
               catalog.spec_number(page.effective_spec_payload, 'h1'), catalog.spec_number(page.effective_spec_payload, 'h2'),
               catalog.spec_number(page.effective_spec_payload, 'h3'), catalog.spec_number(page.effective_spec_payload, 'h4'),
               page.effective_spec_payload->>'d7', page.effective_spec_payload->>'d8',
               page.effective_spec_payload->>'media', page.effective_spec_payload->>'media_model',
               page.updated_at,
               (SELECT COALESCE(jsonb_agg(jsonb_build_object('oemBrand', x.oem_brand, 'oemNo3', x.oem_no_3)
                                          ORDER BY x.oem_brand, x.oem_no_3), '[]'::jsonb)::text
                FROM catalog.oem_cross_references x
                WHERE x.oem_product_id = page.id),
               (SELECT m.mr1 FROM catalog.oem_mr1_mappings m
                 WHERE m.oem_product_id = page.id AND m.ended_at IS NULL LIMIT 1),
               (SELECT o.override_values->>'oem2' FROM catalog.oem_product_overrides o
                 WHERE o.oem_product_id = page.id)
        FROM page
        ORDER BY page.oem_no_1_normalized;
        """;

    private static void AddSearchParameter(NpgsqlCommand command, string? query) =>
        command.Parameters.AddWithValue("query", NpgsqlDbType.Text, (object?)query ?? DBNull.Value);

    private static void AddTextParameter(NpgsqlCommand command, string name, string? value) =>
        command.Parameters.AddWithValue(name, NpgsqlDbType.Text, (object?)value ?? DBNull.Value);

    private static decimal? ReadDecimal(NpgsqlDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetDecimal(ordinal);

    private static string ManagementTypeaheadSql(string column) => $"""
        SELECT DISTINCT {column},
               CASE WHEN regexp_replace(lower({column}), '[^[:alnum:]]', '', 'g') LIKE @query || '%' THEN 0 ELSE 1 END AS prefix_rank
        FROM catalog.oem_machine_applications
        WHERE {column} IS NOT NULL
          AND regexp_replace(lower({column}), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'
        ORDER BY prefix_rank, {column}
        LIMIT 20;
        """;

    private static string ManagementSpecTypeaheadSql(string key, string overrideKey) => $"""
        SELECT DISTINCT spec_value,
               CASE WHEN regexp_replace(lower(spec_value), '[^[:alnum:]]', '', 'g') LIKE @query || '%' THEN 0 ELSE 1 END AS prefix_rank
        FROM catalog.oem_products p
        LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id = p.id
        CROSS JOIN LATERAL (VALUES (COALESCE(o.override_values->>'{overrideKey}', p.spec_payload->>'{key}'))) AS valueset(spec_value)
        WHERE spec_value IS NOT NULL
          AND regexp_replace(lower(spec_value), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'
        ORDER BY prefix_rank, spec_value
        LIMIT 20;
        """;

    /// <summary>
    /// 仅当两端都给出且最小值大于最大值时才视为无效范围；单边范围是合法查询条件。
    /// 公开供契约测试直接验证。
    /// </summary>
    // 公开供契约测试直接验证：特殊字符必须在进入 LIKE 模式前被剥离。
    public static string? NormalizeManagementSearch(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = new string(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        return normalized.Length == 0 ? null : normalized;
    }

    /// <summary>
    /// 解析手工新建产品的 catalog 锚点。
    /// WHY: catalog.oem_products.oem_key 与 legacy products.oem_no_normalized 均为 NOT NULL UNIQUE，
    ///   无任何编号时无法为产品建立身份；但客户三张源 Excel 均无 MR.1/OEM 2 列，故 OEM 2 与 MR.1
    ///   都不是必填字段。锚点依次取 OEM NO 1 → OEM 2 → MR.1 → 首条有效交叉引用 OEM NO.3
    ///   （客户 Excel 的 Oem NO.3 列），四者皆空才拒绝，避免伪造内部编号污染目录。
    /// </summary>
    public static string ResolveManualCatalogAnchor(ProductFormDto form)
    {
        return StagingKeyNormalizer.NormalizeOemNo1(ResolveManualCatalogAnchorRaw(form))
            ?? throw new ArgumentException("请至少填写 OEM 2、MR.1 或一条交叉引用 OEM NO.3");
    }

    /// <summary>
    /// 解析手工新建产品的原始锚点（仅 trim，保留管理员输入大小写）。
    /// WHY: 集成契约要求 legacy products.oem_no_display 保留原始输入大小写，而 catalog 展示号统一大写；
    ///   二者分离可避免旧详情 URL/历史查询按原始大小写匹配失败。
    /// </summary>
    public static string? ResolveManualCatalogAnchorRaw(ProductFormDto form)
    {
        if (!string.IsNullOrWhiteSpace(form.OemNo1)) return form.OemNo1.Trim();
        if (!string.IsNullOrWhiteSpace(form.Oem2)) return form.Oem2.Trim();
        if (!string.IsNullOrWhiteSpace(form.Mr1)) return form.Mr1.Trim();
        return (form.CrossReferences ?? new List<XrefInput>())
            .Select(x => x is not null && !string.IsNullOrWhiteSpace(x.OemBrand) && !string.IsNullOrWhiteSpace(x.OemNo3)
                ? x.OemNo3.Trim()
                : null)
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
    }

    /// <summary>
    /// 将 OEM 编号压缩为与批量检索、目录详情别名回退及唯一键一致的紧凑键。
    /// WHY: 手工建档若只去空格而保留连字符/斜杠，PT 23276 MPG 与 PT23276MPG 可同时落库，
    ///   批量检索按紧凑键匹配时会同时命中两条，形成同号双产品歧义。
    /// </summary>
    public static string CompactCatalogKey(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "" : Regex.Replace(value.Trim().ToUpperInvariant(), @"[^A-Za-z0-9]", "");

    /// <summary>
    /// 目录存储键，必须与数据库函数 catalog.normalize_oem_no1 完全同口径：去除全部空白并转大写，
    /// 保留连字符/斜杠/点等业务符号，确保按展示号查询的所有读路径（详情、覆盖、图片、分页）能命中。
    /// </summary>
    public static string CatalogKeyOf(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "" : Regex.Replace(value.Trim().ToUpperInvariant(), @"\s+", "");

    /// <summary>
    /// 批量检索键仅保留字母和数字并统一大写。
    /// WHY 用户输入中的空格、连字符等分隔符不应影响定位；原始编号展示和数据库唯一键保持不变。
    /// 若多个原始记录仅分隔符不同，查询会分别返回，绝不在读取路径合并数据。
    /// </summary>
    private static string? NormalizeCatalogOemKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var chars = value.Where(char.IsLetterOrDigit).ToArray();
        return chars.Length == 0 ? null : new string(chars).ToUpperInvariant();
    }

    private static void AddManagementFilters(
        NpgsqlCommand command, string? query, string? productName, string? productName2, string? brand, string? no3,
        string? machineBrand, string? machineModel, string? modelName, string? engineBrand, string? engineType,
        string? media, string? mediaModel, string? sealingMaterial, string? efficiency1, string? d7, string? d8,
        string? category, int tolerance,
        decimal? d1, decimal? d2, decimal? d3, decimal? d4,
        decimal? h1, decimal? h2, decimal? h3, decimal? h4)
    {
        AddTextParameter(command, "query", query);
        AddTextParameter(command, "product_name", productName);
        AddTextParameter(command, "product_name_2", productName2);
        AddTextParameter(command, "brand", brand);
        AddTextParameter(command, "no3", no3);
        AddTextParameter(command, "machine_brand", machineBrand);
        AddTextParameter(command, "machine_model", machineModel);
        AddTextParameter(command, "model_name", modelName);
        AddTextParameter(command, "engine_brand", engineBrand);
        AddTextParameter(command, "engine_type", engineType);
        AddTextParameter(command, "media", media);
        AddTextParameter(command, "media_model", mediaModel);
        AddTextParameter(command, "sealing_material", sealingMaterial);
        AddTextParameter(command, "efficiency_1", efficiency1);
        AddTextParameter(command, "d7", d7);
        AddTextParameter(command, "d8", d8);
        AddTextParameter(command, "category", category);
        command.Parameters.AddWithValue("tolerance", tolerance);
        decimal?[] values = [d1, d2, d3, d4, h1, h2, h3, h4];
        string[] names = ["d1", "d2", "d3", "d4", "h1", "h2", "h3", "h4"];
        for (var i = 0; i < names.Length; i++)
            command.Parameters.AddWithValue(names[i], NpgsqlDbType.Numeric, (object?)values[i] ?? DBNull.Value);
    }

    private static void AddNullableBigint(NpgsqlCommand command, string name, long? value) =>
        command.Parameters.AddWithValue(name, NpgsqlDbType.Bigint, (object?)value ?? DBNull.Value);

    private static (int Page, int PageSize, int Offset) NormalizePage(int page, int pageSize)
    {
        var normalizedPage = Math.Clamp(page, 1, 100_000);
        var normalizedPageSize = Math.Clamp(pageSize == 0 ? 50 : pageSize, 1, 100);
        return (normalizedPage, normalizedPageSize, (normalizedPage - 1) * normalizedPageSize);
    }

    private sealed record OemMr1MappingRequest(string? Mr1, string? ChangeReason);
}

public sealed record CatalogProductOverrideRequest(
    JsonElement Values,
    string? RowVersion,
    string? ChangeReason);

public sealed record CatalogCompareRequest(IReadOnlyList<string> OemNo1);

/// <summary>产品管理批量粘贴/搜索逐行明细请求。</summary>
public sealed record BatchLookupRequest(List<string> Oems);

/// <summary>
/// 逐行明细结果：按粘贴顺序，一个 OEM 命中多条「品牌↔号码」配对时展开为多行。
/// FirstOfOrder=true 表示该顺序号首行（前端显示序号/OEM，续行显示 ↳）。
/// </summary>
public sealed record BatchLookupRow(
    int Order,
    bool FirstOfOrder,
    string InputOem,
    bool Fuzzy,
    bool Hit,
    string? OemNo1 = null,
    string? OemBrand = null,
    string? Mr1 = null,
    string? OemNo3 = null,
    string? ProductName1 = null,
    string? Type = null,
    DateTime? UpdatedAt = null,
    decimal? D1Mm = null, decimal? D2Mm = null, decimal? D3Mm = null, decimal? D4Mm = null,
    decimal? H1Mm = null, decimal? H2Mm = null, decimal? H3Mm = null, decimal? H4Mm = null,
    string? D7Thread = null, string? D8Thread = null,
    string? Media = null, string? MediaModel = null,
    bool IsCatalog = false,
    bool Duplicate = false,
    // 该 OEM 命中配对总数；表格仅展示前 30 行时用于提示被截断的数量。
    int TotalPairs = 0,
    // OEM 2 读目录覆盖值（目录层无独立列）；与产品管理列表/对比列保持一致。
    string? Oem2 = null);
