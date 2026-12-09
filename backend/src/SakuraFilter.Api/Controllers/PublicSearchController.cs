using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Meilisearch;
using Npgsql;
using NpgsqlTypes;
using SakuraFilter.Api.Extensions;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.DTOs;
using SakuraFilter.Core.Extensions;
using SakuraFilter.Core.Entities;
using SakuraFilter.Infrastructure.Data;
using SakuraFilter.Search;

namespace SakuraFilter.Api.Controllers;

/// <summary>
/// P3.2 (Task 10): 公开搜索端点 (无需 token, 走 "search" 限流分区)
/// 用途: 前台搜索页面的批量粘贴查询
/// 设计: 与 AdminProductService 共享 ProductDbContext, 走 AsNoTracking 性能最优
/// V2 Task 1.2: 新增 POST /aggregate 聚合搜索端点 (Meili 主 + PG 兜底)
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/public/search")]
public class PublicSearchController : ControllerBase
{
    private readonly ProductDbContext _db;
    private readonly ILogger<PublicSearchController> _logger;
    // V2 Task 1.2: 聚合搜索直接注入两个 provider (不走 Resilient 包装,需区分 provider 标识)
    private readonly MeiliSearchProvider _meili;
    private readonly PostgresSearchProvider _pg;
    // 改进 1.2: max_page_depth 配置缓存 (5 分钟, 避免每次请求查 DB)
    private readonly IMemoryCache _cache;
    // 2026-12-08: 最终响应字节缓存 + 目录可见性代数 (失效口径与 provider 侧缓存一致)
    private readonly PublicAggregateResponseCache _publicCache;
    private readonly EnrichmentCache _enrichCache;

    /// <summary>
    /// 公开聚合响应的序列化选项。
    ///   WHY 不直接用 Ok(payload): 需要把序列化结果缓存起来并按 Content-Length 一次写出
    ///   (chunked 尾块在本机 Docker/WSL2 网关上会多等一个 40ms 延迟 ACK 窗口)。
    ///   选项与 MVC 默认 (AddControllers() 未定制 JsonOptions) 逐字节对齐:
    ///     - JsonSerializerDefaults.Web = camelCase 命名 + 数字允许字符串 + 字典键原样保留;
    ///     - Encoder = UnsafeRelaxedJsonEscaping —— MVC 默认也是它 (JsonOptions 内部如此设置),
    ///       用默认编码器会把 &lt;mark&gt; 之类的高亮标签转成 &lt;mark&gt;,
    ///       虽然 JSON 解析后等价, 但会让响应体变大且与既有契约文本不一致。
    /// </summary>
    private static readonly System.Text.Json.JsonSerializerOptions PublicJsonOptions =
        new(System.Text.Json.JsonSerializerDefaults.Web)
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

    /// <summary>
    /// 公开聚合响应的 Content-Type。
    ///   与 SystemTextJsonOutputFormatter 的默认值保持一致 (application/json; charset=utf-8),
    ///   用 FileContentResult 直写字节时必须自己带上 charset, 否则与原响应头不一致。
    /// </summary>
    private const string PublicJsonContentType = "application/json; charset=utf-8";

    public PublicSearchController(
        ProductDbContext db,
        ILogger<PublicSearchController> logger,
        MeiliSearchProvider meili,
        PostgresSearchProvider pg,
        IMemoryCache cache,
        PublicAggregateResponseCache publicCache,
        EnrichmentCache enrichCache)
    {
        _db = db;
        _logger = logger;
        _meili = meili;
        _pg = pg;
        _cache = cache;
        _publicCache = publicCache;
        _enrichCache = enrichCache;
    }

    /// <summary>
    /// 批量 OEM 查询 (Excel 多行粘贴)
    /// 入参: oems (1-500 个字符串, 自动 trim + 去重)
    /// 返: 每个 OEM 一条结果
    ///   命中: {oem, hit=true, productId, oemBrand, productName1, oem2}
    ///   未命中: {oem, hit=false}
    /// 匹配字段: oem_2 (与前台搜索一致)
    /// </summary>
    /// <remarks>
    /// 示例请求:
    ///
    ///     POST /api/public/search/batch-oem
    ///     { "oems": ["P00050000", "11427622448", "C-204"] }
    ///
    /// 成功响应 (200):
    ///
    ///     {
    ///       "total": 3,
    ///       "hits": 2,
    ///       "miss": 1,
    ///       "results": [
    ///         { "oem": "P00050000", "hit": true, "productId": 12345, "oemBrand": "Mann", "productName1": "OIL FILTER", "oem2": "P00050000" },
    ///         { "oem": "11427622448", "hit": true, "productId": 67890, "oemBrand": "Bosch", "productName1": "AIR FILTER", "oem2": "11427622448" },
    ///         { "oem": "C-204", "hit": false }
    ///       ]
    ///     }
    /// </remarks>
    [HttpPost("batch-oem")]
    [ProducesResponseType(typeof(BatchOemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> BatchOem(
        [FromBody] BatchOemRequest? req,
        CancellationToken ct)
    {
        if (req?.Oems is null || req.Oems.Count == 0)
            return BadRequest(new { error = "oems 不能为空" });
        if (req.Oems.Count > 500)
            return BadRequest(new { error = "oems 最多 500 个", given = req.Oems.Count });

        // 保留去重后的 OEM 列表 (trim + 过滤空白, 不破坏中英文/斜杠/引号)
        var distinctOems = req.Oems
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s.Trim())
            .Distinct()
            .ToList();
        if (distinctOems.Count == 0)
            return Ok(new BatchOemResponse(0, 0, 0, new List<BatchOemResult>()));

        var normalizedOems = distinctOems
            .Select(OemSearchNormalizer.Normalize)
            .Where(value => value.Length > 0)
            .Distinct()
            .ToArray();

        // 🔧 fix(2026-08-23 走查实测): 批量 API 仅查 products.Oem2 一个字段 (旧实现),
        //   走查 U0000014 等真实 OEM 在 xrefs.oem_no_3 命中但批量 miss。
        //   对齐单条 GetByOemAsync (V2-251aaa5 拆段索引查询), 分 3 段走索引,
        //   优先级: xrefs.OemNo3 → products.OemNoDisplay → products.Oem2 (BitmapOr 走单列索引)。
        //   每段 ANY(oems) 走单列索引, 总耗时约 3× 段查询 + 1 详情查询, 500 OEM 实测 < 100ms。
        // 第 1 段: xrefs.oem_no_3 (用户最常贴的 OEM 主表, ix_xrefs_oem_no_3_trgm 索引)
        var xrefHits = normalizedOems.Length == 0
            ? new List<CrossReference>()
            : await _db.CrossReferences.FromSqlRaw(@"
                SELECT x.*, x.xmin FROM cross_references x
                WHERE upper(regexp_replace(oem_no_3, '[^A-Za-z0-9]', '', 'g')) = ANY (@normalizedOems)",
                    new NpgsqlParameter("@normalizedOems", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = normalizedOems })
            .AsNoTracking()
            .ToListAsync(ct);
        var xrefByOem = xrefHits
            .GroupBy(x => OemSearchNormalizer.Normalize(x.OemNo3))
            .ToDictionary(g => g.Key, g => g.OrderBy(x => x.ProductId).First());
        var remaining = distinctOems
            .Where(o => !xrefByOem.ContainsKey(OemSearchNormalizer.Normalize(o)))
            .ToList();

        // 第 2 段: products.oem_no_display (主 OEM, 走单列索引)
        var productHits2 = new List<(string Oem, long Id, string? OemNoDisplay, string? Oem2, string? ProductName1)>();
        var remaining2 = new List<string>();
        if (remaining.Count > 0)
        {
            var pByDisplay = normalizedOems.Length == 0
                ? new List<Product>()
                : await _db.Products.FromSqlRaw(@"
                    SELECT p.*, p.xmin FROM products p
                    WHERE upper(regexp_replace(oem_no_display, '[^A-Za-z0-9]', '', 'g')) = ANY (@normalizedOems)",
                        new NpgsqlParameter("@normalizedOems", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = normalizedOems })
                .AsNoTracking()
                .Where(p => p.IsPublished && !p.IsDiscontinued
                    && p.OemNoDisplay != null)
                .ToListAsync(ct);
            var pDisplayMap = pByDisplay
                .GroupBy(x => OemSearchNormalizer.Normalize(x.OemNoDisplay))
                .ToDictionary(g => g.Key, g => g.OrderBy(x => x.Id).First());
            foreach (var oem in remaining)
            {
                if (pDisplayMap.TryGetValue(OemSearchNormalizer.Normalize(oem), out var hit))
                {
                    productHits2.Add((oem, hit.Id, hit.OemNoDisplay, hit.Oem2, hit.ProductName1));
                }
                else
                {
                    remaining2.Add(oem);
                }
            }
        }

        // 第 3 段: products.oem_2 (BitmapOr 索引, 兜底)
        var productHits3 = new List<(string Oem, long Id, string? OemNoDisplay, string? Oem2, string? ProductName1)>();
        if (remaining2.Count > 0)
        {
            var pByOem2 = normalizedOems.Length == 0
                ? new List<Product>()
                : await _db.Products.FromSqlRaw(@"
                    SELECT p.*, p.xmin FROM products p
                    WHERE upper(regexp_replace(oem_2, '[^A-Za-z0-9]', '', 'g')) = ANY (@normalizedOems)",
                        new NpgsqlParameter("@normalizedOems", NpgsqlDbType.Array | NpgsqlDbType.Text) { Value = normalizedOems })
                .AsNoTracking()
                .Where(p => p.IsPublished && !p.IsDiscontinued
                    && p.Oem2 != null)
                .ToListAsync(ct);
            var pOem2Map = pByOem2
                .GroupBy(x => OemSearchNormalizer.Normalize(x.Oem2))
                .ToDictionary(g => g.Key, g => g.OrderBy(x => x.Id).First());
            foreach (var oem in remaining2)
            {
                if (pOem2Map.TryGetValue(OemSearchNormalizer.Normalize(oem), out var hit))
                {
                    productHits3.Add((oem, hit.Id, hit.OemNoDisplay, hit.Oem2, hit.ProductName1));
                }
            }
        }

        // 合并所有命中: xrefs 优先 (有 oem_brand), products 段无 brand (BrandMap 查)
        var allProductIds = xrefHits.Select(x => x.ProductId)
            .Concat(productHits2.Select(x => x.Id))
            .Concat(productHits3.Select(x => x.Id))
            .Distinct()
            .ToList();
        object? brandGroupsObj;
        if (allProductIds.Count == 0)
        {
            brandGroupsObj = null;
        }
        else
        {
            brandGroupsObj = await _db.CrossReferences.AsNoTracking()
                .Where(x => allProductIds.Contains(x.ProductId) && x.OemBrand != null)
                .GroupBy(x => x.ProductId)
                .Select(g => new
                {
                    ProductId = g.Key,
                    Brands = g.Select(x => x.OemBrand!).Distinct().ToList()
                })
                .ToListAsync(ct);
        }
        var brandGroups = (brandGroupsObj as IEnumerable<dynamic>)?.ToList() ?? new List<dynamic>();
        var brandMap = brandGroups.ToDictionary(
            b => (long)b.ProductId,
            b => b.Brands.Count == 1 ? b.Brands[0] : string.Join(", ", b.Brands));

        // 按请求顺序产出 (3 段结果优先级合并: xrefs > oem_no_display > oem_2)
        var product2Map = productHits2.ToDictionary(x => x.Oem, x => x);
        var product3Map = productHits3.ToDictionary(x => x.Oem, x => x);
        var results = distinctOems.Select(oem =>
        {
            if (xrefByOem.TryGetValue(OemSearchNormalizer.Normalize(oem), out var x))
            {
                return new BatchOemResult(
                    Oem: oem,
                    Hit: true,
                    ProductId: x.ProductId,
                    OemBrand: x.OemBrand,
                    ProductName1: x.ProductName1,
                    Oem2: x.Oem2
                );
            }
            if (product2Map.TryGetValue(oem, out var p2))
            {
                return new BatchOemResult(
                    Oem: oem,
                    Hit: true,
                    ProductId: p2.Id,
                    OemBrand: brandMap.GetValueOrDefault(p2.Id),
                    ProductName1: p2.ProductName1,
                    Oem2: p2.Oem2 ?? oem
                );
            }
            if (product3Map.TryGetValue(oem, out var p3))
            {
                return new BatchOemResult(
                    Oem: oem,
                    Hit: true,
                    ProductId: p3.Id,
                    OemBrand: brandMap.GetValueOrDefault(p3.Id),
                    ProductName1: p3.ProductName1,
                    Oem2: p3.Oem2
                );
            }
            return new BatchOemResult(oem, Hit: false);
        }).ToList();

        var hitCount = results.Count(r => r.Hit);
        _logger.LogInformation("batch-oem: distinct={Total} hit={Hit} miss={Miss} (xref+display+oem2 三段)",
            distinctOems.Count, hitCount, distinctOems.Count - hitCount);

        return Ok(new BatchOemResponse(
            Total: distinctOems.Count,
            Hits: hitCount,
            Miss: distinctOems.Count - hitCount,
            Results: results
        ));
    }

    /// <summary>
    /// P3.4 (Task 11.5): 公开搜索页 8 字段多框模糊搜索
    /// URL: GET /api/public/search?oemBrand=...&amp;oemNo2=...&amp;oemNo3=...&amp;machineBrand=...&amp;machineModel=...&amp;modelName=...&amp;engineBrand=...&amp;engineType=...
    /// 规格 (新思路.xlsx R2/R8): 8 字段同时支持模糊搜索,任一字段命中即返回
    ///  - 8 字段全部 optional, 全部空 → 400
    ///  - 多字段 = AND 关系 (收窄范围)
    ///  - 全部走 P0.1 ILIKE ESCAPE (防止下划线/百分号被 PG 当通配符)
    ///  - xref 2 字段 (oemBrand + oemNo3) → 1 个 EXISTS 合并
    ///  - machine 5 字段 → 1 个 EXISTS 合并 (避免 5 次 EXISTS 嵌套扫描)
    ///  - 排除 is_discontinued=true
    ///  - 性能: 1M 数据 + 5M xref + 1M apps 预计 50-300ms
    /// </summary>
    [HttpGet("")]
    [ProducesResponseType(typeof(PublicEightResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> EightField(
        [FromQuery(Name = "oemBrand")]    string? oemBrand,
        [FromQuery(Name = "oemNo2")]      string? oemNo2,
        [FromQuery(Name = "oemNo3")]      string? oemNo3,
        [FromQuery(Name = "machineBrand")] string? machineBrand,
        [FromQuery(Name = "machineModel")] string? machineModel,
        [FromQuery(Name = "modelName")]    string? modelName,
        [FromQuery(Name = "engineBrand")]  string? engineBrand,
        [FromQuery(Name = "engineType")]   string? engineType,
        [FromQuery(Name = "fuzzy")]        string? fuzzy,
        [FromQuery(Name = "page")]         int page = 1,
        [FromQuery(Name = "pageSize")]     int pageSize = 20,
        CancellationToken ct = default)
    {
        // 全部 trim + null 化 (空字符串也当作未填)
        oemBrand    = oemBrand?.Trim();
        oemNo2      = oemNo2?.Trim();
        oemNo3      = oemNo3?.Trim();
        machineBrand = machineBrand?.Trim();
        machineModel = machineModel?.Trim();
        modelName    = modelName?.Trim();
        engineBrand  = engineBrand?.Trim();
        engineType   = engineType?.Trim();
        fuzzy        = fuzzy?.Trim();

        // 🔧 fix(2026-08-23 走查): 融合搜索 fuzzy — 不区分 8 字段, 在全部字段 OR 匹配
        //   (用户"随便输入啥都自动查"), 任一命中即返回。与 8 字段 AND 互补。
        //   fuzzy 与 8 字段可同时使用 (fuzzy OR + 8 字段 AND 收窄), 全部空才 400。
        var hasField = !string.IsNullOrEmpty(oemBrand) || !string.IsNullOrEmpty(oemNo2)
            || !string.IsNullOrEmpty(oemNo3) || !string.IsNullOrEmpty(machineBrand)
            || !string.IsNullOrEmpty(machineModel) || !string.IsNullOrEmpty(modelName)
            || !string.IsNullOrEmpty(engineBrand) || !string.IsNullOrEmpty(engineType)
            || !string.IsNullOrEmpty(fuzzy);
        if (!hasField)
        {
            return BadRequest(new { error = "至少需要输入 1 个搜索字段" });
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var sw = System.Diagnostics.Stopwatch.StartNew();

        // 起手: active products
        var query = _db.Products.AsNoTracking().Where(p => p.IsPublished && !p.IsDiscontinued);

        // ===== fuzzy 融合搜索 (全部字段 OR, 任一命中即返回) =====
        //   WHY 放最前: 与 8 字段 AND 合并时先收集"宽匹配"候选再收窄
        //   覆盖字段: products 主表 (oem_no_display/oem_2/product_name_1/product_name_2/type)
        //     + xrefs (oem_brand/oem_no_3/oem_2) + machine_applications (machine_brand/machine_model/...)
        //   🔧 fix(2026-08-23 走查): 拆段查询 — 原单条 OR+2 个 EXISTS 在 1M 行 Seq Scan (实测 10s+ 超时)。
        //     拆成 3 段独立查询 (products/xrefs/machine), 每段走 trgm GIN 索引 (025 迁移),
        //     合并 product_id 集合再 IN 过滤 (走主键索引)。每段 LIMIT 5000 防超宽结果。
        //   🔧 fix(2026-08-24 审核): 截断可见化 — 合并前每段与合并结果各限 5000, 原实现无 OrderBy
        //     且不告知截断 → 常见关键词每次取哪 5000 不确定 (随机漏结果)、前端无从感知。
        //     现加 OrderBy 保证确定性, 并置 fuzzyTruncated 让响应 CountMode=truncated 显式告知。
        var fuzzyTruncated = false;
        if (!string.IsNullOrEmpty(fuzzy))
        {
            var f = fuzzy.EscapeLikePattern();
            var normalizedFuzzy = OemSearchNormalizer.Normalize(fuzzy);
            var normalizedPattern = "%" + normalizedFuzzy + "%";
            var normalizedProductIds = normalizedFuzzy.Length == 0
                ? new List<long>()
                : await _db.Products.FromSqlRaw(@"
                    SELECT p.*, p.xmin FROM products p
                    WHERE upper(regexp_replace(oem_no_display, '[^A-Za-z0-9]', '', 'g')) LIKE @pattern
                       OR upper(regexp_replace(oem_2, '[^A-Za-z0-9]', '', 'g')) LIKE @pattern",
                        new NpgsqlParameter("@pattern", NpgsqlDbType.Text) { Value = normalizedPattern })
                    .AsNoTracking()
                    .Where(p => p.IsPublished && !p.IsDiscontinued)
                    .Select(p => p.Id)
                    .Take(5000)
                    .ToListAsync(ct);
            var normalizedXrefIds = normalizedFuzzy.Length == 0
                ? new List<long>()
                : await _db.CrossReferences.FromSqlRaw(@"
                    SELECT x.*, x.xmin FROM cross_references x
                    WHERE upper(regexp_replace(oem_no_3, '[^A-Za-z0-9]', '', 'g')) LIKE @pattern
                       OR upper(regexp_replace(oem_2, '[^A-Za-z0-9]', '', 'g')) LIKE @pattern",
                        new NpgsqlParameter("@pattern", NpgsqlDbType.Text) { Value = normalizedPattern })
                    .AsNoTracking()
                    .Select(x => x.ProductId)
                    .Take(5000)
                    .ToListAsync(ct);
            // 段1: products 主表 (oem_2 已有 trgm; 025 补 oem_no_display/name1/name2/type)
            var ids1 = await _db.Products.AsNoTracking()
                .Where(p => p.IsPublished && !p.IsDiscontinued
                    && ((p.OemNoDisplay != null && EF.Functions.ILike(p.OemNoDisplay, $"%{f}%", "\\"))
                        || (p.Oem2 != null && EF.Functions.ILike(p.Oem2, $"%{f}%", "\\"))
                        || (p.ProductName1 != null && EF.Functions.ILike(p.ProductName1, $"%{f}%", "\\"))
                        || (p.ProductName2 != null && EF.Functions.ILike(p.ProductName2, $"%{f}%", "\\"))
                        || (p.Type != null && EF.Functions.ILike(p.Type, $"%{f}%", "\\"))))
                .Select(p => p.Id)
                .Take(5000)
                .ToListAsync(ct);
            // 段2: xrefs (oem_no_3 已有 trgm, 补齐 brand/oem_2 可后续)
            var ids2 = await _db.CrossReferences.AsNoTracking()
                .Where(x => (x.OemNo3 != null && EF.Functions.ILike(x.OemNo3, $"%{f}%", "\\"))
                    || (x.OemBrand != null && EF.Functions.ILike(x.OemBrand, $"%{f}%", "\\"))
                    || (x.Oem2 != null && EF.Functions.ILike(x.Oem2, $"%{f}%", "\\")))
                .Select(x => x.ProductId)
                .Take(5000)
                .ToListAsync(ct);
            // 段3: machine_applications
            var ids3 = await _db.MachineApplications.AsNoTracking()
                .Where(m => (m.MachineBrand != null && EF.Functions.ILike(m.MachineBrand, $"%{f}%", "\\"))
                    || (m.MachineModel != null && EF.Functions.ILike(m.MachineModel, $"%{f}%", "\\"))
                    || (m.EngineBrand != null && EF.Functions.ILike(m.EngineBrand, $"%{f}%", "\\"))
                    || (m.EngineType != null && EF.Functions.ILike(m.EngineType, $"%{f}%", "\\"))
                    || (m.ModelName != null && EF.Functions.ILike(m.ModelName, $"%{f}%", "\\")))
                .Select(m => m.ProductId)
                .Take(5000)
                .ToListAsync(ct);
            var fuzzyIds = ids1.Concat(normalizedProductIds).Concat(ids2).Concat(normalizedXrefIds)
                // 🔧 fix(2026-12-09 CS8629): HasValue 过滤不改变 Select(p => p.Value) 的可空推断。
                //   GetValueOrDefault() 语义等价 (已过滤 HasValue) 且类型非空。
                .Concat(ids3.Where(p => p.HasValue).Select(p => p.GetValueOrDefault())).Distinct().OrderBy(x => x).Take(5000).ToList();
            // 任一来源达到上限即视为可能截断 (Take 结果最大 5000, ==5000 即命中边界; 保守标记语义 = "可能超限")
            fuzzyTruncated = ids1.Count >= 5000 || normalizedProductIds.Count >= 5000
                || ids2.Count >= 5000 || normalizedXrefIds.Count >= 5000
                || ids3.Count >= 5000 || fuzzyIds.Count >= 5000;
            if (fuzzyIds.Count == 0)
            {
                // 无任何命中 — 提前返回空结果 (不继续 AND 收窄到空)
                sw.Stop();
                return Ok(new PublicEightResponse(
                    Total: 0, Page: page, PageSize: pageSize, TotalPages: 0,
                    ElapsedMs: (int)sw.ElapsedMilliseconds, CountMode: "exact",
                    Items: new List<PublicSearchHit>()));
            }
            // 用 id 集合过滤 (主键索引 IN, 快) — 后续 8 字段 AND 在此子集上收窄
            query = query.Where(p => fuzzyIds.Contains(p.Id));
        }

        // 文本字段: 单值 ILIKE (走 P0.1 EscapeLikePattern + 3 参重载)
        //   1) oem_no_2: 产品自身 OEM 2 字段
        if (!string.IsNullOrEmpty(oemNo2))
        {
            var normalized = OemSearchNormalizer.Normalize(oemNo2);
            if (normalized.Length == 0)
            {
                query = query.Where(_ => false);
            }
            else
            {
                var normalizedPattern = "%" + normalized + "%";
                var oem2ProductMatches = _db.Products.FromSqlRaw(@"
                        SELECT p.*, p.xmin FROM products p
                        WHERE upper(regexp_replace(oem_2, '[^A-Za-z0-9]', '', 'g')) LIKE @pattern",
                        new NpgsqlParameter("@pattern", NpgsqlDbType.Text) { Value = normalizedPattern })
                    .AsNoTracking();
                var oem2XrefMatches = _db.CrossReferences.FromSqlRaw(@"
                        SELECT x.*, x.xmin FROM cross_references x
                        WHERE upper(regexp_replace(oem_2, '[^A-Za-z0-9]', '', 'g')) LIKE @pattern",
                        new NpgsqlParameter("@pattern", NpgsqlDbType.Text) { Value = normalizedPattern })
                    .AsNoTracking();
                query = query.Where(p => oem2ProductMatches.Any(match => match.Id == p.Id)
                    || oem2XrefMatches.Any(match => match.ProductId == p.Id));
            }
        }
        //   2) oem_brand + oem_no_3: 走 1 个合并 EXISTS (xref 5.27M, 索引覆盖)
        //      与 AdminProductService 638-655 行同样模式, 避免 2 次嵌套扫描
        var brandKw = oemBrand;
        var oem3Kw  = oemNo3;
        if (!string.IsNullOrEmpty(brandKw) || !string.IsNullOrEmpty(oem3Kw))
        {
            var brandEsc = brandKw?.EscapeLikePattern();
            // 局部变量提升闭包捕获, EF 翻译成 p.id = ANY (SELECT product_id FROM cross_references WHERE ...)
            var bKw = brandEsc;
            var o3Normalized = oemNo3 is null ? null : OemSearchNormalizer.Normalize(oemNo3);
            if (o3Normalized is { Length: 0 })
            {
                query = query.Where(_ => false);
            }
            else
            {
                var xrefQuery = _db.CrossReferences.AsNoTracking();
                if (o3Normalized is not null)
                {
                    xrefQuery = _db.CrossReferences.FromSqlRaw(@"
                        SELECT x.*, x.xmin FROM cross_references x
                        WHERE upper(regexp_replace(oem_no_3, '[^A-Za-z0-9]', '', 'g')) LIKE @pattern",
                        new NpgsqlParameter("@pattern", NpgsqlDbType.Text) { Value = "%" + o3Normalized + "%" })
                    .AsNoTracking();
                }
                query = query.Where(p => xrefQuery.Any(x =>
                    x.ProductId == p.Id
                    && (bKw == null || (x.OemBrand != null && EF.Functions.ILike(x.OemBrand, $"%{bKw}%", "\\")))
                ));
            }
        }
        //   3) machine 5 字段: 1 个合并 EXISTS
        //      任一字段空 → 跳过该判断; 全部空 → 整个 EXISTS 不加入 (但已被前面 400 拦掉)
        if (!string.IsNullOrEmpty(machineBrand) || !string.IsNullOrEmpty(machineModel)
            || !string.IsNullOrEmpty(modelName) || !string.IsNullOrEmpty(engineBrand)
            || !string.IsNullOrEmpty(engineType))
        {
            var mbEsc = machineBrand?.EscapeLikePattern();
            var mmEsc = machineModel?.EscapeLikePattern();
            var mnEsc = modelName?.EscapeLikePattern();
            var ebEsc = engineBrand?.EscapeLikePattern();
            var etEsc = engineType?.EscapeLikePattern();
            var mb = mbEsc; var mm = mmEsc; var mn = mnEsc; var eb = ebEsc; var et = etEsc;
            query = query.Where(p => _db.MachineApplications.Any(m =>
                m.ProductId == p.Id
                && (mb == null || (m.MachineBrand != null && EF.Functions.ILike(m.MachineBrand, $"%{mb}%", "\\")))
                && (mm == null || (m.MachineModel != null && EF.Functions.ILike(m.MachineModel, $"%{mm}%", "\\")))
                && (mn == null || (m.ModelName    != null && EF.Functions.ILike(m.ModelName,    $"%{mn}%", "\\")))
                && (eb == null || (m.EngineBrand  != null && EF.Functions.ILike(m.EngineBrand,  $"%{eb}%", "\\")))
                && (et == null || (m.EngineType   != null && EF.Functions.ILike(m.EngineType,   $"%{et}%", "\\")))
            ));
        }

        // 分页 (offset, 不走 cursor — 公开搜索结果无需书签翻页)
        //   WHY Skip 必须先于 Take: 顺序错会 page>1 时丢数据 (见 AdminProductService 754-757)
        //   P3.4 count 超时降级: 8 字段 EXISTS + 大表 (1M products + 5M xref + 1M apps) 时
        //     count 可能 5-10s (e.g. oem_brand='Mann' 命中 20% 数据, ILIKE '%Mann%' 走全表扫描).
        //     用 5s 超时降级到 estimated count
        //   注: SqlQueryRaw<long>(reltuples) 在 EF Core 8 + 含 ILike/EXISTS 的查询上下文下
        //     会生成 `t.Value` 不存在的列引用 (PG 42703 字段不存在) — EF 把 raw SQL 套进
        //     SELECT t.c1 AS "Value" 子查询, 而我们的 raw SQL 没有 Value 别名 → 报 42703
        //   兜底: 走 _db.Products.LongCountAsync() (无过滤, 但远快于 EXISTS+ILike), 误差大,
        //     仅作 "约 N 条" 提示用 — 显式 flag countMode='estimated' 让前端文案区分
        long total;
        bool countTimedOut = false;
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(5000);  // 5s 超时 — 1M+5M EXISTS 通常 < 2s, 5s 留 2x 缓冲
            total = await query.LongCountAsync(cts.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // 走无过滤 COUNT(*) 兜底 — 1M 数据下 50ms, 远小于 5s, 给前端 "约 N 条" 提示用
            //   实际与精确值的偏差会很大 (e.g. 1M 总数 vs 200k 精确), 但用户体验上 "加载快" 比 "数字准" 重要
            total = await _db.Products.LongCountAsync(ct);
            countTimedOut = true;
        }
        string countModeUsed = countTimedOut ? "estimated" : "exact";
        // 🔧 fix(2026-08-24 审核): fuzzy 候选被 5000 上限截断时用 truncated 显式告知 —
        //   Total 是截断后子集上的计数, 前端应提示 "结果可能超过 5000 条, 仅展示部分"。
        if (fuzzyTruncated) countModeUsed = "truncated";
        // 🔧 fix(2026-08-23 走查): 先查主表投影, 再批量取回 xrefs/machine 关联字段 (避免 N+1)
        var rows = await query
            .OrderByDescending(p => p.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(p => new
            {
                p.Id,
                // WHY: 与公开详情和聚合搜索统一展示首个已发布 OEM3，主表字段仅作兼容回退。
                Oem3 = _db.CrossReferences
                    .Where(x => x.ProductId == p.Id && x.IsPublished && !x.IsDiscontinued
                        && x.OemNo3 != null && x.OemNo3 != "")
                    .OrderBy(x => _db.XrefOemBrands
                        .Where(b => b.Brand == x.OemBrand && b.DeletedAt == null)
                        .Select(b => (int?)b.SortOrder)
                        .FirstOrDefault() ?? int.MaxValue)
                    .ThenBy(x => x.SortOrder)
                    .ThenBy(x => x.OemNo3)
                    .Select(x => x.OemNo3!)
                    .FirstOrDefault() ?? p.OemNoDisplay,
                p.Oem2,
                p.ProductName1,
                p.Type,
                p.D1Mm,
                p.H1Mm
            })
            .ToListAsync(ct);

        // 批量取回关联字段 (每页 ≤100 行, 2 次批量查询, 无 N+1)
        var rowIds = rows.Select(r => r.Id).ToList();
        // 🔧 fix(对比/字段展示): machine 关联字段补齐 5 字段 (MachineModel/ModelName/EngineType 新增)
        //   WHY: 用户反馈结果表格要展示全部 8 个搜索字段, 原只取 MachineBrand/EngineBrand 2 个,
        //        MachineModel/ModelName/EngineType 空白 → 前端无法确认机型/发动机信息
        Dictionary<long, string?> brandMap = new();
        Dictionary<long, (string? Mb, string? Mm, string? Mn, string? Eb, string? Et)> machineMap = new();
        if (rowIds.Count > 0)
        {
            var brandRows = await _db.CrossReferences.AsNoTracking()
                .Where(x => rowIds.Contains(x.ProductId) && x.OemBrand != null && x.OemBrand != "")
                .GroupBy(x => x.ProductId)
                .Select(g => new { Id = g.Key, Brand = g.Select(x => x.OemBrand!).FirstOrDefault() })
                .ToListAsync(ct);
            brandMap = brandRows.ToDictionary(x => x.Id, x => x.Brand);
            var machineRows = await _db.MachineApplications.AsNoTracking()
                .Where(m => m.ProductId.HasValue && rowIds.Contains(m.ProductId.Value))
                .GroupBy(m => m.ProductId!.Value)
                .Select(g => new
                {
                    Id = g.Key,
                    Mb = g.Select(x => x.MachineBrand).FirstOrDefault(),
                    Mm = g.Select(x => x.MachineModel).FirstOrDefault(),
                    Mn = g.Select(x => x.ModelName).FirstOrDefault(),
                    Eb = g.Select(x => x.EngineBrand).FirstOrDefault(),
                    Et = g.Select(x => x.EngineType).FirstOrDefault()
                })
                .ToListAsync(ct);
            machineMap = machineRows.ToDictionary(x => x.Id, x => (x.Mb, x.Mm, x.Mn, x.Eb, x.Et));
        }
        var items = rows.Select(r => new PublicSearchHit(
            r.Id,
            r.Oem3 ?? "",
            r.Oem2,
            r.ProductName1,
            r.Type,
            r.D1Mm?.ToString(),
            r.H1Mm?.ToString(),
            brandMap.GetValueOrDefault(r.Id),
            machineMap.GetValueOrDefault(r.Id).Mb,
            machineMap.GetValueOrDefault(r.Id).Mm,
            machineMap.GetValueOrDefault(r.Id).Mn,
            machineMap.GetValueOrDefault(r.Id).Eb,
            machineMap.GetValueOrDefault(r.Id).Et
        )).ToList();

        sw.Stop();
        var totalPages = (int)Math.Ceiling(total / (double)pageSize);

        _logger.LogInformation($"eight-field search: oemBrand={oemBrand} oemNo2={oemNo2} oemNo3={oemNo3} "
            + $"mb={machineBrand} mm={machineModel} mn={modelName} eb={engineBrand} et={engineType} "
            + $"fuzzy={fuzzy} → total={total}({countModeUsed}) items={items.Count} elapsed={sw.ElapsedMilliseconds}ms");

        return Ok(new PublicEightResponse(
            Total: total,
            Page: page,
            PageSize: pageSize,
            TotalPages: totalPages,
            ElapsedMs: (int)sw.ElapsedMilliseconds,
            CountMode: countModeUsed,
            Items: items
        ));
    }

    /// <summary>
    /// V2 Task 1.2: 聚合搜索 (需求 5,修复漏洞 1/2/4/12)
    /// POST /api/public/search/aggregate
    /// - 文档级返回: mr1 + oemList 嵌套数组 (修复漏洞 1: 之前返回扁平 OEM 列表丢失 MR.1 关联)
    /// - _formatted 高亮字段 + XSS 防御 (修复漏洞 4: MeiliSearchProvider.SanitizeFormatted 递归处理)
    /// - 分页深度校验 (修复漏洞 12: page > max_page_depth 抛 SEARCH_PAGE_TOO_DEEP)
    /// - PG 兜底 (修复漏洞 2: Meili 离线时降级,返回结构一致)
    /// </summary>
    /// <remarks>
    /// 示例请求:
    ///
    ///     POST /api/public/search/aggregate
    ///     {
    ///       "q": "CAT 320D",
    ///       "page": 1,
    ///       "pageSize": 20,
    ///       "tolerance": 5,
    ///       "machineCategory": "construction"
    ///     }
    ///
    /// 成功响应 (200):
    ///
    ///     {
    ///       "total": 42,
    ///       "page": 1,
    ///       "pageSize": 20,
    ///       "totalPages": 3,
    ///       "processingTimeMs": 12,
    ///       "provider": "meilisearch",
    ///       "hits": [
    ///         {
    ///           "mr1": "ABC1234567",
    ///           "productName1": "Oil Filter",
    ///           "oemList": [{"oemBrand":"BOSCH","oemNo3":"F000000001","sortOrder":1}],
    ///           "formatted": {"productName1":"Oil <mark>Filter</mark>"},
    ///           "rankingScore": 0.95
    ///         }
    ///       ]
    ///     }
    ///
    /// 400 (分页过深):
    ///
    ///     {
    ///       "type": "https://sakurafilter.com/errors/search-page-too-deep",
    ///       "title": "Search Page Too Deep",
    ///       "status": 400,
    ///       "errorCode": "SEARCH_PAGE_TOO_DEEP",
    ///       "detail": "分页深度超过限制(最大 100 页)"
    ///     }
    /// </remarks>
    [HttpPost("aggregate")]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Aggregate(
        [FromBody] AggregateSearchRequest? req,
        CancellationToken ct)
    {
        // 入参兜底
        req ??= new AggregateSearchRequest(Q: null);
        var page = Math.Max(1, req.Page);
        var pageSize = Math.Clamp(req.PageSize, 1, 100);

        // V2 Task 1.2.4: 分页深度校验 (修复漏洞 12)
        //   WHY: 深度分页 (如 page=10000) 会让 Meili/PG OFFSET 跳过大量行,性能急剧下降
        //   max_page_depth 从 system_settings 读取,默认 100 (可配)
        var maxPageDepth = await GetMaxPageDepthAsync(ct);
        if (page > maxPageDepth)
        {
            throw new ArgumentException(
                $"SEARCH_PAGE_TOO_DEEP: 分页深度超过限制 (最大 {maxPageDepth} 页, 当前 page={page})");
        }

        // 2026-12-08: 最终响应字节缓存命中 → 直接 Content-Length 直写。
        //   省掉: DTO 投影 + 约 90KB JSON 序列化 + 2 次 primaryImage 回填 PG 查询;
        //   并用 Content-Length 取代 chunked, 消除尾块单独成段写出带来的 40ms 延迟 ACK 停顿。
        var publicCacheKey = BuildPublicCacheKey(req, page, pageSize, _enrichCache.Generation);
        if (_publicCache.TryGet(publicCacheKey, out var cachedBytes) && cachedBytes is { Length: > 0 })
        {
            return new FileContentResult(cachedBytes, PublicJsonContentType);
        }

        // V2 Task 1.2.5/1.2.6: Meili 主搜索 (含高亮 + XSS 防御)
        //   1s 超时: 与 ResilientSearchProvider 一致,避免公开搜索长耗时
        //   失败降级 PG (修复漏洞 2)
        // W4 (2026-10-01 走查): 8 字段多框条件不在 Meili filterableAttributes 中 (零索引变更原则),
        //   任一字段非空时直接走 PG 精确过滤; 此时 Q 仍传给 PG 做 ILIKE (融合框与其他字段可叠加)。
        AggregateSearchResponse response;
        var hasEightField = !string.IsNullOrWhiteSpace(req.OemBrand)
            || !string.IsNullOrWhiteSpace(req.OemNo2)
            || !string.IsNullOrWhiteSpace(req.OemNo3)
            || !string.IsNullOrWhiteSpace(req.MachineBrand)
            || !string.IsNullOrWhiteSpace(req.MachineModel)
            || !string.IsNullOrWhiteSpace(req.ModelName)
            || !string.IsNullOrWhiteSpace(req.EngineBrand)
            || !string.IsNullOrWhiteSpace(req.EngineType);
        if (hasEightField)
        {
            response = await _pg.AggregateSearchAsync(req with { Page = page, PageSize = pageSize }, ct);
        }
        else
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(1000);
                response = await _meili.AggregateSearchAsync(req with { Page = page, PageSize = pageSize }, cts.Token);
            }
            catch (MeilisearchCommunicationError) when (ct.IsCancellationRequested)
            {
                ct.ThrowIfCancellationRequested();
                throw;
            }
            catch (Exception ex) when (!ct.IsCancellationRequested
                && ex is (OperationCanceledException or TimeoutException or HttpRequestException or MeilisearchCommunicationError))
            {
                _logger.LogWarning(ex, "聚合搜索 Meili 失败,降级 PG 兜底 (q={Q})", req.Q);
                response = await _pg.AggregateSearchAsync(req with { Page = page, PageSize = pageSize }, ct);
            }
        }

        _logger.LogInformation("aggregate search: q={Q} page={Page} pageSize={PageSize} → total={Total} provider={Provider} elapsed={Elapsed}ms",
            req.Q, page, pageSize, response.Total, response.Provider, response.ProcessingTimeMs);

        // 聚合查询内部以 MR1 分组，但公开响应只能交付客户字段。
        // key 用于前端展开状态，优先取公开 OEM3，不得回退或序列化 MR1。
        // 🔧 fix(2026-08-24): 搜索卡片缩略图 — 原前端硬编码 /oem2/{oem3}.jpg 静态路径, 与 R2 存储
        //   (后端 /api/public/images/... 代理) 完全不通 → 卡片永远占位图。这里按 mr1 批量查 product_images
        //   主图回填 primaryImageKey / primaryImageUrl, 前端优先读它, /oem2 降级为 fallback。
        //   注意: 只回填 imageKey/imageUrl, 不把 MR1 序列化进公开响应 (保持"不交付 MR1"原则)。
        string? PrimaryImageUrlFor(string? mr1, Dictionary<string, string?> map)
            => map.TryGetValue(mr1 ?? "", out var key) && !string.IsNullOrEmpty(key)
                ? $"/api/public/images/{key}"
                : null;
        var primaryImageMap = new Dictionary<string, string?>();
        var hitMr1s = response.Hits
            .Select(h => h.Mr1)
            .Where(m => !string.IsNullOrWhiteSpace(m))
            .Distinct()
            .ToList();
        if (hitMr1s.Count > 0)
        {
            var pidByMr1 = await _db.Products.AsNoTracking()
                .Where(p => hitMr1s.Contains(p.Mr1!))
                .Select(p => new { p.Id, p.Mr1 })
                .ToListAsync(ct);
            var pids = pidByMr1.Select(p => p.Id).ToList();
            var primaryImages = await _db.ProductImages.AsNoTracking()
                .Where(i => i.ImageRole == "primary" && pids.Contains(i.ProductId))
                .Select(i => new { i.ProductId, i.ImageKey })
                .ToListAsync(ct);
            primaryImageMap = pidByMr1.ToDictionary(
                p => p.Mr1 ?? "",
                p => primaryImages.FirstOrDefault(i => i.ProductId == p.Id)?.ImageKey);
        }

        var publicHits = response.Hits.Select((hit, index) => new
        {
            key = hit.OemList.FirstOrDefault(x => x.IsPublished && !string.IsNullOrWhiteSpace(x.OemNo3))?.OemNo3
                  ?? hit.OemList.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.OemNo3))?.OemNo3
                  ?? hit.Oem2
                  ?? $"result-{index}",
            hit.ProductName1,
            hit.ProductName2,
            hit.Oem2,
            hit.Type,
            hit.Remark,
            hit.Media,
            PrimaryImageKey = primaryImageMap.GetValueOrDefault(hit.Mr1 ?? ""),
            PrimaryImageUrl = PrimaryImageUrlFor(hit.Mr1, primaryImageMap),
            OemList = hit.OemList
                .Where(x => x.IsPublished)
                .Select(x => new { x.OemBrand, x.OemNo3, x.Oem2, x.MachineType })
                .ToList(),
            hit.MachineList,
            Formatted = hit.Formatted?.Where(x => x.Key == "product_name_1")
                .ToDictionary(x => x.Key, x => x.Value),
            hit.RankingScore
        });

        // 2026-12-08: 序列化 + 缓存 + 单次写出 (见 PublicAggregateResponseCache 注释)
        var payloadBytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
        {
            response.Total,
            response.Page,
            response.PageSize,
            response.TotalPages,
            Hits = publicHits
        }, PublicJsonOptions);
        _publicCache.Set(publicCacheKey, payloadBytes);

        return new FileContentResult(payloadBytes, PublicJsonContentType);
    }

    /// <summary>
    /// 公开聚合响应的缓存键 = 完整请求签名 + 目录可见性代数。
    ///   WHY 要含全部筛选字段: 8 字段(多框)查询走 PG 精确过滤, 其余走 Meili,
    ///   两条路径的入参不同 → 键必须覆盖全量入参, 否则会串响应。
    ///   WHY 要含 visibility generation: 品牌/OEM 可见性变化会 bump 代数, 旧响应立即失效
    ///   (与 provider 侧 SearchResponseCache / EnrichmentCache 的失效口径一致)。
    /// </summary>
    private static string BuildPublicCacheKey(
        AggregateSearchRequest req, int page, int pageSize, int visibilityGeneration)
        => string.Join('|',
            visibilityGeneration,
            req.Q?.Trim() ?? "", req.Type ?? "", req.MachineCategory ?? "",
            req.OemBrand ?? "", req.OemNo2 ?? "", req.OemNo3 ?? "",
            req.MachineBrand ?? "", req.MachineModel ?? "", req.ModelName ?? "",
            req.EngineBrand ?? "", req.EngineType ?? "",
            req.D1, req.D2, req.D3, req.H1, req.H2, req.H3,
            req.Tolerance, req.IncludeDiscontinued, page, pageSize,
            req.D7Thread ?? "", req.D8Thread ?? "");

    /// <summary>
    /// 从 system_settings 读取 search.max_page_depth (默认 100)
    /// 改进 1.2: IMemoryCache 5 分钟缓存 (配置变更频率极低, 避免每次请求查 DB)
    /// </summary>
    private async Task<int> GetMaxPageDepthAsync(CancellationToken ct)
    {
        // 改进 1.2: 缓存命中直接返回 (5 分钟 TTL, 配置变更后最多 5 分钟生效)
        const string cacheKey = "search.max_page_depth";
        if (_cache.TryGetValue(cacheKey, out int cached) && cached > 0)
            return cached;

        var value = await _db.SystemSettings
            .AsNoTracking()
            .Where(s => s.Key == "search.max_page_depth")
            .Select(s => s.Value)
            .FirstOrDefaultAsync(ct);
        var depth = (string.IsNullOrEmpty(value) || !int.TryParse(value, out var d) || d < 1) ? 100 : d;
        // V24-F85: 用 SetWithSize 替代手写 MemoryCacheEntryOptions (避免再次遗漏 Size 声明)
        _cache.SetWithSize(cacheKey, depth, TimeSpan.FromMinutes(5));
        return depth;
    }
}

/// <summary>批量查询入参</summary>
public record BatchOemRequest(List<string> Oems);

/// <summary>单条 OEM 结果</summary>
public record BatchOemResult(
    string Oem,
    bool Hit,
    long? ProductId = null,
    string? OemBrand = null,
    string? ProductName1 = null,
    string? Oem2 = null
);

/// <summary>批量查询响应</summary>
public record BatchOemResponse(
    int Total,
    int Hits,
    int Miss,
    List<BatchOemResult> Results
);

/// <summary>P3.4 (Task 11.5): 公开搜索单条结果</summary>
/// <remarks>
/// 🔧 fix(对比/字段展示): 新增 MachineModel/ModelName/EngineType — 结果表格要展示用户填的全部 8 个
/// 搜索字段 (OEM Brand / OEM 2 / OEM 3 / Machine Brand / Machine Model / Model Name / Engine Brand / Engine Type),
/// 以便用户确认自己搜的是哪个字段、命中在哪。
/// 字段与 8 搜索字段对应: OemNoDisplay=OEM 3, Oem2=OEM 2, OemBrand=OEM Brand, MachineBrand/EngineBrand 同理。
/// </remarks>
public record PublicSearchHit(
    long Id,
    string OemNoDisplay,
    string? Oem2,
    string? ProductName1,
    string? Type,
    string? D1Mm,
    string? H1Mm,
    string? OemBrand,
    string? MachineBrand,
    string? MachineModel,
    string? ModelName,
    string? EngineBrand,
    string? EngineType
);

/// <summary>P3.4 (Task 11.5): 8 字段响应</summary>
public record PublicEightResponse(
    long Total,
    int Page,
    int PageSize,
    int TotalPages,
    int ElapsedMs,
    string CountMode,
    List<PublicSearchHit> Items
);
