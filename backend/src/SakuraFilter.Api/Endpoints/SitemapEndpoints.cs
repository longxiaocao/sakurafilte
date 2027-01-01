using System.Text;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SakuraFilter.Api.Extensions;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.Entities;
using SakuraFilter.Infrastructure.Data;

namespace SakuraFilter.Api.Endpoints;

/// <summary>
/// V2 Task 4.3: sitemap.xml 端点
///
/// 设计目标:
///   - GET /sitemap.xml: 返回 sitemap index (列出所有分片)
///   - GET /sitemaps/products-{shard}.xml: 返回分片 urlset (每分片 ≤ shardSize URL, 默认 50000)
///   - 分片策略(ADR #103): 按 products.id 排序 OFFSET/LIMIT, 保证分片稳定; 仅含 catalog_product_id 非空的目录产品
///   - 过滤: cross_references.is_published=true AND is_discontinued=false, 关联 products (前台展示的产品)
///   - 缓存: IMemoryCache, key=sitemap:index / sitemap:shard:{shard}, TTL 由 seo.sitemap_cache_ttl_seconds 配置 (默认 3600s)
///
/// 性能考虑:
///   - 1M 产品 × 平均 5 OEM 3 = 5M URL, 单分片 50000 → 100 分片
///   - 分片查询按主键 id 排序 + OFFSET, PG 主键索引命中
///   - 索引页查询只算 COUNT, 不拉数据, ~50ms (PG 缓存命中)
///   - 分片页查询 OFFSET 较大时性能下降, 生产可改 keyset (WHERE id > last_id)
///
/// 失效策略:
///   - 当前实现: 仅按 TTL 自然过期 (1 小时), 不主动失效
///   - 预留: InvalidateCache() 方法已实现, 供后续 OEM 3 变更时由业务层调用 (2026-07-31 审查确认当前无调用方,
///     sitemap 变更最长滞后 1 小时; 如需即时反映, 接线到 AdminXrefReorder/AdminProduct 变更路径)
/// </summary>
public static class SitemapEndpoints
{
    private const string SitemapNamespace = "http://www.sitemaps.org/schemas/sitemap/0.9";
    private const int DefaultShardSize = 50000;
    private const int DefaultCacheTtlSeconds = 3600;
    private const int MaxShardSize = 50000;  // sitemaps.org 协议规定单文件 ≤ 50000 URL
    private const int MaxShardCount = 1000;   // 防御性上限 (1M 产品 / 50000 = 20 分片)

    public static IEndpointRouteBuilder MapSitemapEndpoints(this IEndpointRouteBuilder app)
    {
        // GET /sitemap.xml — 索引页
        app.MapGet("/sitemap.xml", MapSitemapIndexAsync)
            .WithSummary("sitemap 索引 (列出所有分片, 供搜索引擎发现)")
            .WithName("SitemapIndex")
            .WithOpenApi()
            .RequireRateLimiting("sitemap");

        // GET /robots.txt — 爬虫指引 (nginx 已反代到 api)
        // 🔧 fix(部署演练): 补充缺失的 robots 端点 — nginx.conf 配了 = /robots.txt 反代但 api 无实现 (404)
        app.MapGet("/robots.txt", (HttpContext ctx) =>
        {
            var scheme = ctx.Request.Headers["X-Forwarded-Proto"].FirstOrDefault() ?? ctx.Request.Scheme;
            var host = ctx.Request.Headers["X-Forwarded-Host"].FirstOrDefault() ?? ctx.Request.Host.Value;
            var baseUrl = $"{scheme}://{host}";
            return Results.Text(
                $"User-agent: *\nAllow: /\n\nSitemap: {baseUrl}/sitemap.xml\n",
                "text/plain");
        })
            .WithSummary("robots.txt (允许全站 + sitemap 指引)")
            .WithName("RobotsTxt")
            .WithOpenApi()
            .RequireRateLimiting("sitemap");

        // GET /sitemaps/products-{shard}.xml — 单分片 urlset
        app.MapGet("/sitemaps/products-{shard:int}.xml", MapSitemapShardAsync)
            .WithSummary("sitemap 分片 urlset (每分片 ≤ 50000 URL)")
            .WithName("SitemapShard")
            .WithOpenApi()
            .RequireRateLimiting("sitemap");

        return app;
    }

    // ============================================================================
    // GET /sitemap.xml — 索引页
    // ============================================================================

    private static async Task<IResult> MapSitemapIndexAsync(
        ProductDbContext db,
        IProductDetailService detailService,
        IMemoryCache cache,
        IConfiguration config,
        HttpContext ctx,
        CancellationToken ct)
    {
        var cacheKey = "sitemap:index";
        var ttl = GetCacheTtl(config);

        // V2 Task 4.3: 索引页缓存 (TTL 1 小时, Size=8KB 估算)
        if (cache.TryGetValue(cacheKey, out (string Xml, DateTime Generated) cached)
            && cached.Generated > DateTime.UtcNow.AddSeconds(-ttl))
        {
            return Results.Text(cached.Xml, "application/xml", Encoding.UTF8);
        }

        // ADR #103: 客户 MR.1 尚未定义，legacy products.mr_1 恒 NULL；
        //   sitemap 仅覆盖有 catalog 回指（catalog_product_id）的正式目录产品，按主键稳定排序，
        //   URL 内容与已收录 48,733 条逐字一致，不依赖 mr_1。
        var shardSize = GetShardSize(config);
        var totalProducts = await PublishedCatalogProducts(db).CountAsync(ct);
        var shardCount = Math.Min(MaxShardCount, (int)Math.Ceiling((double)totalProducts / shardSize));

        // 生成索引 XML
        var baseUrl = GetBaseUrl(ctx);
        var sb = new StringBuilder(8 * 1024);
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.Append($"<sitemapindex xmlns=\"{SitemapNamespace}\">");
        for (var i = 1; i <= shardCount; i++)
        {
            sb.Append("<sitemap>");
            sb.Append($"<loc>{baseUrl}/sitemaps/products-{i}.xml</loc>");
            sb.Append($"<lastmod>{DateTime.UtcNow:yyyy-MM-dd}</lastmod>");
            sb.Append("</sitemap>");
        }
        sb.Append("</sitemapindex>");

        var xml = sb.ToString();
        // Size 估算: 8KB / 100 = 80 bytes per entry; 上限 1000 分片 ≈ 80KB, 取 100 安全
        cache.Set(cacheKey, (xml, DateTime.UtcNow), new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(ttl),
            Size = 100
        });

        return Results.Text(xml, "application/xml", Encoding.UTF8);
    }

    // ============================================================================
    // GET /sitemaps/products-{shard}.xml — 单分片 urlset
    // ============================================================================

    private static async Task<IResult> MapSitemapShardAsync(
        int shard,
        ProductDbContext db,
        IProductDetailService detailService,
        IMemoryCache cache,
        IConfiguration config,
        HttpContext ctx,
        CancellationToken ct)
    {
        if (shard < 1)
            return Results.BadRequest(new { error = "shard 必须 >= 1" });

        var cacheKey = $"sitemap:shard:{shard}";
        var ttl = GetCacheTtl(config);

        if (cache.TryGetValue(cacheKey, out (string Xml, DateTime Generated) cached)
            && cached.Generated > DateTime.UtcNow.AddSeconds(-ttl))
        {
            return Results.Text(cached.Xml, "application/xml", Encoding.UTF8);
        }

        var shardSize = GetShardSize(config);
        var offset = (shard - 1) * shardSize;

        // ADR #103: 按 Product.Id 稳定分片（替代已清空的 mr_1），只列有 catalog 回指的正式目录产品。
        //   WHY 取第一个 xref: BuildProductUrl 需要 pn1/pn2/brand/oem3, 取 SortOrder 最小的 xref (主图口径一致)
        var rows = await (
            from p in PublishedCatalogProducts(db)
            orderby p.Id
            select new
            {
                p.Id,
                p.ProductName1,
                p.ProductName2,
                p.OemNoDisplay,
                p.UpdatedAt,
                FirstXref = (
                    from x in db.CrossReferences.AsNoTracking()
                    where x.ProductId == p.Id
                          && !x.IsDiscontinued
                          && x.IsPublished
                    orderby (db.XrefOemBrands
                                .Where(b => b.Brand == x.OemBrand && b.DeletedAt == null)
                                .Select(b => (int?)b.SortOrder)
                                .FirstOrDefault() ?? int.MaxValue),
                            x.SortOrder,
                            x.OemNo3
                    select new { x.OemBrand, x.OemNo3, x.ProductName1 }
                ).FirstOrDefault()
            }
        ).Skip(offset).Take(shardSize).ToListAsync(ct);

        // 生成 urlset XML
        var baseUrl = GetBaseUrl(ctx);
        var sb = new StringBuilder(shardSize * 200);  // 每条 URL 约 200 字节估算
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.Append($"<urlset xmlns=\"{SitemapNamespace}\">");

        foreach (var r in rows)
        {
            // V2 Task 4.3: 用 IProductDetailService.BuildSlug 拼新 SEO URL
            //   WHY 复用 BuildSlug: 保证与详情页 canonical URL 一致 (避免 SEO 重复内容)
            //
            // 🔧 fix(2026-12-09 SEO 实测): 原实现与 BuildProductUrl 不一致, 导致全站产品页 404
            //   ① 多拼了 "-{mr1末6位}" 后缀 → 详情页二次校验用 BuildSlug(ProductName1) 严格比较,
            //      "air-filter-000001" ≠ "air-filter" → GetBySlugSegmentsAsync 返回 null → 404
            //   ② 整体 ToLowerInvariant → oem3 段被小写化, 而 DB 反查大小写敏感 (V24-F42 已明确要求保留)
            //   ③ pn1 取 xref.ProductName1 优先, 但详情页校验的是 products.ProductName1, 口径不同
            //   实测: sitemap 输出的 URL 全部 404, 而 canonical 形态才是可访问的。
            //   现改为与 BuildProductUrl 逐字对齐: 无后缀、pn1 用 products 口径、oem3 仅 URL 编码。
            var pn1Slug = detailService.BuildSlug(r.ProductName1);
            var pn2Slug = detailService.BuildSlug(r.ProductName2);
            var brandSlug = detailService.BuildSlug(r.FirstXref?.OemBrand);
            var oem3Raw = r.FirstXref?.OemNo3 ?? r.OemNoDisplay;
            var oem3Slug = string.IsNullOrEmpty(oem3Raw) ? "untitled" : Uri.EscapeDataString(oem3Raw);

            var loc = $"{baseUrl}/products/{pn1Slug}/{pn2Slug}/{brandSlug}/{oem3Slug}";

            sb.Append("<url>");
            sb.Append($"<loc>{System.Security.SecurityElement.Escape(loc)}</loc>");
            sb.Append($"<lastmod>{r.UpdatedAt:yyyy-MM-dd}</lastmod>");
            sb.Append("<changefreq>weekly</changefreq>");
            sb.Append("<priority>0.8</priority>");
            sb.Append("</url>");
        }
        sb.Append("</urlset>");

        var xml = sb.ToString();
        // Size 估算: 50000 URL × 200 bytes = 10MB; 但 IMemoryCache SizeLimit=10000, 单条 10MB 会撑爆
        //   折中: 单分片缓存 Size=2000 (占容量 20%), 实际缓存命中显著降低 PG 查询压力
        // V24-F85: 用 SetWithSize 替代手写 MemoryCacheEntryOptions (size=2000 显式传参)
        cache.SetWithSize(cacheKey, (xml, DateTime.UtcNow), TimeSpan.FromSeconds(ttl), size: 2000);

        return Results.Text(xml, "application/xml", Encoding.UTF8);
    }

    // ============================================================================
    // 辅助方法
    // ============================================================================

    /// <summary>
    /// ADR #103: 仅返回由 catalog 派生的正式目录产品（catalog_product_id 非空），
    /// 不再依赖已清空的 legacy products.mr_1 做过滤或分片。
    /// </summary>
    private static IQueryable<Product> PublishedCatalogProducts(ProductDbContext db) =>
        db.Products
            .FromSqlInterpolated<Product>($"SELECT * FROM public.products WHERE catalog_product_id IS NOT NULL")
            .AsNoTracking()
            .Where(p => !p.IsDiscontinued && p.IsPublished);

    private static int GetShardSize(IConfiguration config)
    {
        var size = config.GetValue<int?>("Seo:SitemapShardSize") ?? DefaultShardSize;
        return Math.Min(Math.Max(size, 1000), MaxShardSize);  // 范围 [1000, 50000]
    }

    private static int GetCacheTtl(IConfiguration config)
    {
        var ttl = config.GetValue<int?>("Seo:SitemapCacheTtlSeconds") ?? DefaultCacheTtlSeconds;
        return Math.Min(Math.Max(ttl, 60), 86400);  // 范围 [60s, 86400s]
    }

    private static string GetBaseUrl(HttpContext ctx)
    {
        // V2 Task 4.3: 优先用 ForwardedHeaders 中的 X-Forwarded-Proto/Host (nginx 反代场景)
        var scheme = ctx.Request.Headers["X-Forwarded-Proto"].FirstOrDefault() ?? ctx.Request.Scheme;
        var host = ctx.Request.Headers["X-Forwarded-Host"].FirstOrDefault() ?? ctx.Request.Host.Value;
        return $"{scheme}://{host}".TrimEnd('/');
    }

    // V2 Task 4.3: 主动失效缓存 (预留接口, 当前无调用方 — 2026-07-31 审查确认)
    //   当前 sitemap 仅靠 TTL (3600s) 自然过期; 若需 OEM 3 变更即时反映, 在 AdminXrefReorder/AdminProduct 变更后调用
    public static void InvalidateCache(IMemoryCache cache, int? shard = null)
    {
        if (shard.HasValue)
        {
            cache.Remove($"sitemap:shard:{shard.Value}");
        }
        else
        {
            // 全量失效 (供"清空缓存"按钮用)
            cache.Remove("sitemap:index");
            // shards 无法精确枚举 (依赖运行时状态), 简化为清除索引缓存 + 等 TTL 自然过期
        }
    }
}
