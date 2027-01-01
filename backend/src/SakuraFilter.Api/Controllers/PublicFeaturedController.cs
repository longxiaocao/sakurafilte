using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Npgsql;

namespace SakuraFilter.Api.Controllers;

/// <summary>
/// 公开 featured 端点 (无需 token, 走 "search" 限流分区)
/// 用途: 公开搜索页进入时, 展示"最新 20 条产品"明细表, 供用户直接浏览/对比/查看详情
///
/// ADR #100: 数据口径统一到正式 OEM 目录 (catalog) — 修复 SSR/SPA「两套路径」残留。
///   此前本端点读 legacy products 表 (oem_2 全量复制 OEM 编号、规格/机型来自 legacy 列),
///   而同页搜索结果走 /api/public/oem-catalog/search (catalog) — 同一页面两张表
///   对同一产品显示不同 OEM 2/规格/机型, 且「加入对比」走 legacy 数字 id 路径。
///   现改为 catalog.oem_products 最新 N 条 (id 降序), 字段语义与公开目录详情/对比端点一致:
///     - oemNoDisplay = oem_no_1_display (详情页 slug 精确匹配, 与搜索结果 hit.oemNo1Display 同源)
///     - oem2 仅来自 override (无则 null, 前端显示「—」)
///     - productName1 = override → product_name_candidates[0]
///     - d1/h1 = spec_payload 与 override 合并后 catalog.spec_number (与搜索/详情同口径)
///     - OEM/机型品牌来自 catalog.oem_cross_references / oem_machine_applications
///       (brand 软删剔除 + 机型字典启用过滤, 与 PublicCatalogDisplayService 相同口径)
///   排序: id 降序 (最新导入/建档优先, 与 legacy featured 行为一致)。
///   limit: 1-50, 默认 20; 主键降序扫描 + Take(N), 1M 数据下 &lt; 20ms。
/// </summary>
[ApiController]
[AllowAnonymous]
[EnableRateLimiting("search")]
[Route("api/public/featured")]
public class PublicFeaturedController : ControllerBase
{
    private readonly NpgsqlDataSource _dataSource;
    private readonly ILogger<PublicFeaturedController> _logger;

    public PublicFeaturedController(NpgsqlDataSource dataSource, ILogger<PublicFeaturedController> logger)
    {
        _dataSource = dataSource;
        _logger = logger;
    }

    /// <summary>
    /// 获取最新 N 条目录产品 (catalog 口径)
    /// URL: GET /api/public/featured?limit=20
    /// </summary>
    [HttpGet("")]
    [ProducesResponseType(typeof(PublicFeaturedResponse), StatusCodes.Status200OK)]
    public async Task<IActionResult> Featured(
        [FromQuery] int limit = 20,
        CancellationToken ct = default)
    {
        // 限流: limit 1-50, 防止滥用
        limit = Math.Clamp(limit, 1, 50);

        // ADR #100: 与公开目录搜索端点 (PublicOemCatalogEndpoints) 完全同口径的 catalog 投影。
        //   LATERAL e.specs: spec_payload 与 override 合并 (jsonb_strip_nulls), d1/h1 用 catalog.spec_number
        //   读取 — 历史导入数值与手工 override 均可命中, 与搜索/详情页显示一致。
        //   OEM/机型摘要子查询: 只取第一条有效记录 (brand 软删剔除 / 机型字典启用过滤)。
        const string sql = """
            SELECT p.id,
                   p.oem_no_1_display,
                   o.override_values->>'oem2',
                   COALESCE(o.override_values->>'productName1', p.product_name_candidates->>0),
                   COALESCE(p.product_category, ''),
                   catalog.spec_number(e.specs, 'd1'),
                   catalog.spec_number(e.specs, 'h1'),
                   (SELECT x.oem_brand FROM catalog.oem_cross_references x
                     WHERE x.oem_product_id = p.id AND x.oem_brand IS NOT NULL AND x.oem_brand <> ''
                       AND NOT EXISTS (SELECT 1 FROM public.xref_oem_brand b
                                       WHERE b.brand = x.oem_brand AND b.deleted_at IS NOT NULL)
                     ORDER BY x.id LIMIT 1),
                   (SELECT a.machine_brand FROM catalog.oem_machine_applications a
                     WHERE a.oem_product_id = p.id AND a.machine_brand IS NOT NULL
                       AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d
                                   WHERE d.machine_brand = a.machine_brand AND d.machine_model = a.machine_model AND d.is_enabled)
                     ORDER BY a.id LIMIT 1),
                   (SELECT a.machine_model FROM catalog.oem_machine_applications a
                     WHERE a.oem_product_id = p.id AND a.machine_model IS NOT NULL
                       AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d
                                   WHERE d.machine_brand = a.machine_brand AND d.machine_model = a.machine_model AND d.is_enabled)
                     ORDER BY a.id LIMIT 1),
                   (SELECT a.model_name FROM catalog.oem_machine_applications a
                     WHERE a.oem_product_id = p.id AND a.model_name IS NOT NULL
                       AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d
                                   WHERE d.machine_brand = a.machine_brand AND d.machine_model = a.machine_model AND d.is_enabled)
                     ORDER BY a.id LIMIT 1),
                   (SELECT a.engine_brand FROM catalog.oem_machine_applications a
                     WHERE a.oem_product_id = p.id AND a.engine_brand IS NOT NULL
                       AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d
                                   WHERE d.machine_brand = a.machine_brand AND d.machine_model = a.machine_model AND d.is_enabled)
                     ORDER BY a.id LIMIT 1),
                   (SELECT a.engine_type FROM catalog.oem_machine_applications a
                     WHERE a.oem_product_id = p.id AND a.engine_type IS NOT NULL
                       AND EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d
                                   WHERE d.machine_brand = a.machine_brand AND d.machine_model = a.machine_model AND d.is_enabled)
                     ORDER BY a.id LIMIT 1)
            FROM catalog.oem_products p
            LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id = p.id
            CROSS JOIN LATERAL (SELECT p.spec_payload || jsonb_strip_nulls(jsonb_build_object(
                'd1', o.override_values->'d1', 'h1', o.override_values->'h1')) AS specs) e
            ORDER BY p.id DESC
            LIMIT @limit
            """;

        var items = new List<PublicSearchHit>(limit);
        await using var command = _dataSource.CreateCommand(sql);
        command.Parameters.AddWithValue("limit", limit);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            static string? S(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
            items.Add(new PublicSearchHit(
                Id: reader.GetInt64(0),
                OemNoDisplay: reader.GetString(1),
                Oem2: S(reader, 2),
                ProductName1: S(reader, 3),
                Type: S(reader, 4),
                D1Mm: reader.IsDBNull(5) ? null : reader.GetDecimal(5).ToString(System.Globalization.CultureInfo.InvariantCulture),
                H1Mm: reader.IsDBNull(6) ? null : reader.GetDecimal(6).ToString(System.Globalization.CultureInfo.InvariantCulture),
                OemBrand: S(reader, 7),
                MachineBrand: S(reader, 8),
                MachineModel: S(reader, 9),
                ModelName: S(reader, 10),
                EngineBrand: S(reader, 11),
                EngineType: S(reader, 12)));
        }

        _logger.LogDebug("featured: limit={Limit} returned={Count} (catalog)", limit, items.Count);

        return Ok(new PublicFeaturedResponse(items.Count, items));
    }
}

/// <summary>公开 featured 响应 (复用 PublicSearchHit 形状, 方便前端统一处理)</summary>
public record PublicFeaturedResponse(
    int Total,
    List<PublicSearchHit> Items
);
