using System.Text.Json;
using Npgsql;
using NpgsqlTypes;
using SakuraFilter.Core.DTOs;

namespace SakuraFilter.Api.Services;

/// <summary>
/// 公开目录显示数据 (catalog 口径) — SSR 详情页与公开 SPA 共享同一数据源 (ADR #99)。
/// 字段语义与 GET /api/public/oem-catalog/products/{oemNo1} 完全一致:
///   oem2 仅来自 override；productName2 优先 override、回退启用机型应用；规格读 spec_payload 与 override 合并。
/// </summary>
public sealed record CatalogDisplayData(
    long CatalogId,
    string OemNo1Display,
    string? Oem2,
    string? ProductName1,
    string? ProductName2,
    string Type,
    string? Remark,
    JsonElement Specs,
    List<XrefInfo> CrossReferences,
    List<MachineAppInfo> MachineApplications,
    int MachineApplicationCount);

/// <summary>
/// SSR 推荐块条目 (catalog 口径, ADR #101)。
///   ProductName1/ProductName2 与公开 SPA 详情端点同语义, 供 BuildSiblingUrl 拼 SEO URL。
/// </summary>
public sealed record CatalogSiblingItem(
    string? OemBrand,
    string? OemNo3,
    string? Oem2,
    int SortOrder,
    string? ProductName1,
    string? ProductName2);

/// <summary>
/// SSR 详情页 catalog 口径取数服务 (ADR #99)。
///
/// WHY: 此前 SSR 详情页 (Pages/Products/Detail.cshtml) 读 legacy products 表 (oem_2 全量复制 OEM 编号、
///   product_name_2/规格大多为空)，而公开 SPA 读 catalog — 同一产品两个页面显示不一致
///   （实测 SSR「OEM 2 = SO 3335 / 无规格行」，SPA「OEM 2 = — / 规格完整」）。
/// 本服务按 catalog.normalize_oem_no1(oem_no_display) 直连匹配 catalog（生产实测 48734/48735 全匹配，
///   唯一未匹配为 2026-09 历史手工行），slug 解析仍由 IProductDetailService 负责，查询失败时调用方回退 legacy 显示。
/// </summary>
public sealed class PublicCatalogDisplayService
{
    private readonly NpgsqlDataSource _dataSource;
    private readonly ILogger<PublicCatalogDisplayService> _logger;

    public PublicCatalogDisplayService(NpgsqlDataSource dataSource, ILogger<PublicCatalogDisplayService> logger)
    {
        _dataSource = dataSource;
        _logger = logger;
    }

    /// <summary>按 legacy 显示 OEM 编号取 catalog 显示数据；无匹配目录行时返回 null（调用方回退 legacy 值）。</summary>
    public async Task<CatalogDisplayData?> GetByOemDisplayAsync(string oemNoDisplay, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(oemNoDisplay)) return null;

        // 与公开目录详情端点同口径 (override 合并进 spec_payload 的键映射一致)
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
                   o.override_values->>'oem2',
                   COALESCE(o.override_values->>'remark', p.spec_payload->>'remark'),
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
                     AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d WHERE d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled))
            FROM catalog.oem_products p
            LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id=p.id
            WHERE p.oem_key = catalog.normalize_oem_no1(@display)
            LIMIT 1;
            """;

        await using var command = _dataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("display", oemNoDisplay);
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct)) return null;

        var specs = CatalogSpecJson.ReadJson(reader, 5);
        var xrefJson = CatalogSpecJson.ReadJson(reader, 8);
        var appJson = CatalogSpecJson.ReadJson(reader, 9);

        var crossReferences = new List<XrefInfo>();
        foreach (var x in xrefJson.EnumerateArray())
            crossReferences.Add(new XrefInfo(
                Id: x.GetProperty("id").GetInt64(),
                ProductName1: x.TryGetProperty("productName1", out var pn1) && pn1.ValueKind == JsonValueKind.String ? pn1.GetString() : null,
                OemBrand: x.TryGetProperty("oemBrand", out var ob) && ob.ValueKind == JsonValueKind.String ? ob.GetString() : null,
                OemNo3: x.TryGetProperty("oemNo3", out var on3) && on3.ValueKind == JsonValueKind.String ? on3.GetString() : null,
                Oem2: null, SortOrder: 0, MachineType: null, IsPublished: true, RowVersion: 0u));

        var applications = new List<MachineAppInfo>();
        foreach (var a in appJson.EnumerateArray())
        {
            static string? S(JsonElement e, string k) =>
                e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            applications.Add(new MachineAppInfo(
                Id: a.GetProperty("id").GetInt64(),
                MachineBrand: S(a, "machineBrand"), MachineModel: S(a, "machineModel"), ModelName: S(a, "modelName"),
                EngineBrand: S(a, "engineBrand"), EngineType: S(a, "engineType"), EngineEnergy: S(a, "engineEnergy"),
                ProductionDateStart: a.TryGetProperty("productionDateStart", out var pd) && pd.ValueKind == JsonValueKind.String && DateTime.TryParse(pd.GetString(), out var pdv) ? pdv : null,
                ProductionDateEnd: null,
                Power: S(a, "power"),
                SerialNumberFrom: null, SerialNumberTo: null, CarBodyType: null, Series: null,
                Co2EmissionStandard: null, TransmissionType: null, EngineDisplacement: null, NumberOfCylinders: null,
                Gvwr: null, Tonnage: null, GeographicArea: null, ChassisType: null, EngineModel: S(a, "engineModel"),
                CabinType: null, Capacity: null, EngineSerialNumber: null));
        }

        return new CatalogDisplayData(
            CatalogId: reader.GetInt64(0),
            OemNo1Display: reader.GetString(1),
            Oem2: reader.IsDBNull(6) ? null : reader.GetString(6),
            ProductName1: reader.IsDBNull(2) ? null : reader.GetString(2),
            ProductName2: reader.IsDBNull(3) ? null : reader.GetString(3),
            Type: reader.GetString(4),
            Remark: reader.IsDBNull(7) ? null : reader.GetString(7),
            Specs: specs,
            CrossReferences: crossReferences,
            MachineApplications: applications,
            MachineApplicationCount: (int)reader.GetInt64(10));
    }

    /// <summary>
    /// ADR #100: 批量取 OEM 编号 → catalog 机型摘要 (第一条启用机型应用的 brand + model)。
    ///   - 匹配键与公开 SPA 详情端点 (GET /api/public/oem-catalog/products/{oem}) 完全同语义:
    ///     优先 oem_key = normalize_oem_no1(oem) 直连; 无直连时按 oem_cross_references.oem_no_3
    ///     紧凑回退匹配 (剔除软删品牌, 走 idx_oem_catalog_xrefs_no3_norm_btree 索引)。
    ///   - 返回字典键为输入原串; 未匹配目录行/无启用机型应用的输入不在字典中 (调用方回退 legacy)。
    ///   - SSR 推荐块用: 单条 SQL 批量查询, 避免 N+1。
    /// </summary>
    public async Task<Dictionary<string, string>> GetMachineTypeSummariesAsync(
        IReadOnlyCollection<string> oemNos, CancellationToken ct)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (oemNos.Count == 0) return result;

        const string sql = """
            WITH wanted AS (
                SELECT t.oem,
                       regexp_replace(upper(t.oem), '[^[:alnum:]]', '', 'g') AS compact
                FROM unnest(@oems::text[]) AS t(oem)
            ),
            -- WHY 拆 direct/xref 两个分支再 UNION: OR 条件 join 会让 planner 逐行 probe
            --   52 万 xref 全表 (生产实测 292s); 拆分后 xref 分支走
            --   idx_oem_catalog_xrefs_no3_norm_btree 索引 (10 值 632ms, 2027-01-01 EXPLAIN)。
            direct AS (
                SELECT w.oem, p.id, 0 AS prio
                FROM wanted w
                JOIN catalog.oem_products p ON p.oem_key = catalog.normalize_oem_no1(w.oem)
            ),
            xref AS (
                SELECT w.oem, x2.oem_product_id AS id, 1 AS prio
                FROM wanted w
                JOIN catalog.oem_cross_references x2
                  ON regexp_replace(lower(x2.oem_no_3), '[^[:alnum:]]', '', 'g') = lower(w.compact)
                WHERE NOT EXISTS (SELECT 1 FROM public.xref_oem_brand b
                                  WHERE b.brand = x2.oem_brand AND b.deleted_at IS NOT NULL)
            ),
            top AS (
                SELECT oem, id FROM (
                    SELECT oem, id, ROW_NUMBER() OVER (PARTITION BY oem ORDER BY prio, id) AS rn
                    FROM (SELECT oem, id, prio FROM direct UNION ALL SELECT oem, id, prio FROM xref) u
                ) r WHERE rn = 1
            )
            SELECT t.oem, a.machine_brand, a.machine_model
            FROM top t
            JOIN catalog.oem_products p ON p.id = t.id
            JOIN LATERAL (
                SELECT a2.machine_brand, a2.machine_model
                FROM catalog.oem_machine_applications a2
                WHERE a2.oem_product_id = p.id
                  AND a2.machine_brand IS NOT NULL
                  AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d
                              WHERE d.machine_brand = a2.machine_brand AND d.machine_model = a2.machine_model AND d.is_enabled)
                ORDER BY a2.id LIMIT 1
            ) a ON true
            """;

        await using var command = _dataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("oems", oemNos.ToArray());
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var oem = reader.GetString(0);
            var brand = reader.IsDBNull(1) ? null : reader.GetString(1);
            var model = reader.IsDBNull(2) ? null : reader.GetString(2);
            var summary = string.Join(" ", new[] { brand, model }.Where(s => !string.IsNullOrWhiteSpace(s)));
            if (!string.IsNullOrWhiteSpace(summary) && !result.ContainsKey(oem))
            {
                result[oem] = summary;
            }
        }
        return result;
    }

    /// <summary>
    /// ADR #101: SSR「同 MR.1 其他 OEM 3」推荐块改以 catalog 为唯一分组锚点与数据源。
    ///   - 锚点优先级: ① catalog.oem_mr1_mappings 中当前目录产品的有效 mr1 → 同 mr1 的所有目录产品;
    ///     ② 无显式映射时以当前 catalog.oem_products.id 自身为锚
    ///     (生产实测 legacy products.mr_1 与 OEM NO.1 严格 1:1, 48733/48733 唯一,
    ///      故 "同 MR.1 其他 OEM 3" 的 catalog 等价就是同一目录产品的交叉引用全集)。
    ///   - 显示与可见性: catalog.oem_cross_references + catalog.oem_cross_reference_admin +
    ///     catalog.oem_product_overrides; 品牌排序与软删过滤使用全站唯一品牌字典 public.xref_oem_brand。
    ///   - 生产 EXPLAIN ANALYZE: 281 条 xref / 50 条输出 = 20.7ms, 全索引扫描。
    /// </summary>
    public async Task<List<CatalogSiblingItem>> GetSiblingRecommendationsAsync(
        long catalogProductId, string? currentOemDisplay, int limit, CancellationToken ct)
    {
        var result = new List<CatalogSiblingItem>();
        if (catalogProductId <= 0 || limit <= 0) return result;

        const string sql = """
            WITH anchor AS (
                SELECT m.mr1 FROM catalog.oem_mr1_mappings m
                 WHERE m.oem_product_id = @catalog_id AND m.ended_at IS NULL
                 ORDER BY m.id DESC LIMIT 1
            ),
            group_ids AS (
                SELECT m2.oem_product_id AS id
                  FROM anchor a JOIN catalog.oem_mr1_mappings m2
                    ON m2.ended_at IS NULL AND m2.mr1 = a.mr1
                 WHERE a.mr1 IS NOT NULL
                UNION
                SELECT p.id FROM catalog.oem_products p
                 WHERE p.id = @catalog_id
                   AND NOT EXISTS (SELECT 1 FROM anchor a WHERE a.mr1 IS NOT NULL)
            ),
            ranked AS (
                SELECT x.oem_brand, x.oem_no_3,
                       COALESCE(a.sort_order, 0) AS sort_order,
                       COALESCE(b.sort_order, 2147483647) AS brand_sort_order,
                       COALESCE(o.override_values->>'productName1', p.product_name_candidates->>0) AS product_name_1,
                       COALESCE(o.override_values->>'productName2',
                                (SELECT a2.product_name_2 FROM catalog.oem_machine_applications a2
                                  WHERE a2.oem_product_id = p.id AND a2.product_name_2 IS NOT NULL
                                    AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d
                                                WHERE d.machine_brand=a2.machine_brand AND d.machine_model=a2.machine_model AND d.is_enabled)
                                  ORDER BY a2.id LIMIT 1)) AS product_name_2,
                       NULLIF(btrim(o.override_values->>'oem2'), '') AS oem_2
                FROM group_ids g
                JOIN catalog.oem_cross_references x ON x.oem_product_id = g.id
                JOIN catalog.oem_products p ON p.id = g.id
                LEFT JOIN catalog.oem_cross_reference_admin a ON a.catalog_xref_id = x.id
                LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id = p.id
                LEFT JOIN public.xref_oem_brand b ON b.brand = x.oem_brand AND b.deleted_at IS NULL
                WHERE COALESCE(a.is_published, true)
                  AND NOT COALESCE(a.is_discontinued, false)
                  AND NOT EXISTS (SELECT 1 FROM public.xref_oem_brand bd
                                   WHERE bd.brand = x.oem_brand AND bd.deleted_at IS NOT NULL)
                  AND (@current_oem IS NULL OR x.oem_no_3 <> @current_oem)
            )
            SELECT oem_brand, oem_no_3, oem_2, sort_order, product_name_1, product_name_2
            FROM ranked
            ORDER BY brand_sort_order, sort_order, oem_no_3
            LIMIT @limit
            """;

        await using var command = _dataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("catalog_id", catalogProductId);
        command.Parameters.AddWithValue("current_oem", NpgsqlDbType.Text, (object?)currentOemDisplay ?? DBNull.Value);
        command.Parameters.AddWithValue("limit", limit);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            result.Add(new CatalogSiblingItem(
                OemBrand: reader.IsDBNull(0) ? null : reader.GetString(0),
                OemNo3: reader.IsDBNull(1) ? null : reader.GetString(1),
                Oem2: reader.IsDBNull(2) ? null : reader.GetString(2),
                SortOrder: reader.GetInt32(3),
                ProductName1: reader.IsDBNull(4) ? null : reader.GetString(4),
                ProductName2: reader.IsDBNull(5) ? null : reader.GetString(5)));
        }
        return result;
    }
}
