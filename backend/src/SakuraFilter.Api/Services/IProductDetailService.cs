using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SakuraFilter.Api.Extensions;
using SakuraFilter.Core.Extensions;
using SakuraFilter.Core.DTOs;
using SakuraFilter.Infrastructure.Data;

namespace SakuraFilter.Api.Services;

/// <summary>
/// V2 Task 4.7: 产品详情公共服务 (修复 F19 — Razor Pages 与 Controller 查询逻辑重复)
/// 设计目标:
///   - Detail.cshtml.cs PageModel 和 PublicProductController 共用同一查询入口, 避免逻辑分叉
///   - 统一 BuildSlug / BuildProductUrl 规则, SEO URL 生成前后端一致
///   - 统一 OEM 3 三级 fallback 查询 (OemNoDisplay → Oem2 → Mr1)
/// </summary>
public interface IProductDetailService
{
    /// <summary>
    /// 按 OEM 3 / OEM 2 / MR.1 三级 fallback 查询产品详情 (排除已下架)
    /// 查询优先级: OemNoDisplay > Oem2 > Mr1
    /// </summary>
    /// <param name="oem">用户输入的 OEM 字符串 (URL 末段)</param>
    /// <param name="ct">取消令牌</param>
    /// <returns>产品详情 DTO; 找不到返回 null</returns>
    Task<ProductDetailDto?> GetByOemAsync(string oem, CancellationToken ct = default);

    /// <summary>按公开 OEM 定位产品并读取指定机型适配页。</summary>
    Task<PublicMachineApplicationsPageDto?> GetMachineApplicationsPageAsync(
        string oem, int page, int pageSize, CancellationToken ct = default);

    /// <summary>
    /// 按 SEO URL 路径段查询产品 (Task 4.1 PageModel 入口)
    /// 路径: /products/{pn1}/{pn2}/{brand}/{oem3}
    /// 兼容: 老格式 /product/{oem} 通过 oem3 段反查
    /// </summary>
    Task<ProductDetailDto?> GetBySlugSegmentsAsync(
        string? pn1, string? pn2, string? brand, string oem3,
        CancellationToken ct = default);

    /// <summary>
    /// V2 Task 4.5.12: 单一逻辑 BuildSlug
    ///   - 字符串转 URL-safe slug (kebab-case)
    ///   - 中文/特殊字符: Uri.EscapeDataString 兜底 (UTF-8 %XX 编码, 大写)
    ///   - 连续 -/空格 → 单个 -
    ///   - 首尾 - 截断
    ///   - 空输入返回 "untitled" (避免空段破坏 URL 结构)
    /// </summary>
    string BuildSlug(string? input);

    /// <summary>
    /// 公开 SEO URL。
    /// 格式: /products/{pn1Slug}/{pn2Slug}/{brandSlug}/{oem3Slug}
    /// OEM3 是公开详情页的定位键；MR1 只用于服务端内部聚合，绝不进入客户 URL。
    /// </summary>
    string BuildProductUrl(ProductDetailDto p);
}

/// <summary>
/// V2 Task 4.7: ProductDetailService 默认实现
/// </summary>
public class ProductDetailService : IProductDetailService
{
    public const int DefaultMachineApplicationsPageSize = 50;
    private readonly ProductDbContext _db;
    private readonly AdminProductService _adminService;
    private readonly ILogger<ProductDetailService> _logger;
    private readonly IMemoryCache _cache;

    public ProductDetailService(
        ProductDbContext db,
        AdminProductService adminService,
        ILogger<ProductDetailService> logger,
        IMemoryCache cache)
    {
        _db = db;
        _adminService = adminService;
        _logger = logger;
        _cache = cache;
    }

    public async Task<ProductDetailDto?> GetByOemAsync(string oem, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(oem)) return null;
        // 长度防御: 列长 50, 拒绝超长输入避免无效 DB 查询
        if (oem.Length > 200) return null;

        // 🔧 fix(2026-08-23 走查实测): 公开详情 IMemoryCache 30 秒 — 详情 API 从 ~1000ms → 缓存命中 <10ms
        //   WHY: GetByOemAsync → GetByIdAsync 4 串行查询 (产品+xrefs+apps+images) ≈ 1000ms (用户实测 966ms),
        //   单 DbContext 无法真正并发 (EF Core DbContext 非线程安全, 共享锁保护),
        //   最稳妥方案是缓存整个 DTO — 重复点击/列表预取都秒进, ETL 间变更容忍 30 秒延迟。
        //   仅公开入口缓存, 管理端点仍实时 (管理员写后立即看到新数据)。
        ct.ThrowIfCancellationRequested();
        var cacheKey = $"product-detail:oem:v{OemCatalogCacheKeys.VisibilityGeneration}:{oem}";
        if (_cache.TryGetValue<ProductDetailDto?>(cacheKey, out var cached))
        {
            _logger.LogDebug("GetByOemAsync: 缓存命中 oem={Oem}", oem);
            return cached;
        }

        // 🔧 fix(2026-08-23 走查实测): 匹配查询拆两段走索引 — 详情 API 冷查询 450ms → <20ms
        //   WHY: 原单条查询 (EXISTS cross_references + OR oem_no_display/oem_2/mr_1) 在百万行
        //   products 上触发 Seq Scan (EXPLAIN: cost=9858729, actual 450ms) — 优化器无法把
        //   correlated EXISTS + OR 组合成索引 BitmapOr。拆开查询每段都走索引:
        //   - 第 1 段: xrefs.oem_no_3 (ix_xrefs_oem_no_3_trgm, ~16ms) → 优先级 1
        //   - 第 2 段: products OR (BitmapOr 3 单列索引, ~2ms) → 优先级 2/3/4
        //   往返 2 次但每段 <20ms, 总远优于单条 Seq Scan 450ms。
        long? matchedId = null;
        int priority = 0;

        // OEM NO 1 是产品锚点，精确命中必须优先于其他产品的 OEM3 别名。
        var primaryOemMatch = await _db.Products.AsNoTracking()
            .Where(p => p.IsPublished && !p.IsDiscontinued && p.OemNoDisplay == oem)
            .Select(p => (long?)p.Id)
            .FirstOrDefaultAsync(ct);
        if (primaryOemMatch.HasValue)
        {
            matchedId = primaryOemMatch;
            priority = 1;
        }
        else
        {
            // 先按同一规则归一化主 OEM，再查询 OEM3，避免分隔符差异让别名抢先命中。
            var normalizedPrimaryOem = OemSearchNormalizer.Normalize(oem);
            if (normalizedPrimaryOem.Length > 0)
            {
                var primaryCandidates = await _db.Database.SqlQuery<long>($"""
                    SELECT p.id AS "Value"
                    FROM products p
                    WHERE p.is_published = true AND p.is_discontinued = false
                      AND upper(regexp_replace(p.oem_no_display, '[^A-Za-z0-9]', '', 'g')) = {normalizedPrimaryOem}
                    LIMIT 2
                    """).ToListAsync(ct);

                if (primaryCandidates.Count == 1)
                {
                    matchedId = primaryCandidates[0];
                    priority = 1;
                }
                else if (primaryCandidates.Count > 1)
                {
                    _logger.LogWarning("GetByOemAsync: 规范化 OEM NO 1 匹配存在歧义 oem={Oem}", oem);
                    return null;
                }
            }

            if (matchedId == null)
            {
                // 次选已上架的 OEM3；主 OEM 精确及规范化命中都优先于交叉引用。
                var xrefMatch = await _db.CrossReferences.AsNoTracking()
                    .Where(x => x.OemNo3 == oem && x.IsPublished && !x.IsDiscontinued &&
                                !_db.XrefOemBrands.Any(b => b.Brand == x.OemBrand && b.DeletedAt != null))
                    .Select(x => (long?)x.ProductId)
                    .FirstOrDefaultAsync(ct);
                if (xrefMatch.HasValue)
                {
                    matchedId = xrefMatch;
                    priority = 2;
                }
            }
        }

        if (matchedId == null)
        {
            // 后续兼容 OEM2 / 历史 MR1，保持其低于 OEM NO 1 和 OEM3 的优先级。
            var pMatch = await _db.Products.AsNoTracking()
                .Where(p => p.IsPublished && !p.IsDiscontinued &&
                            (p.Oem2 == oem || p.Mr1 == oem))
                .Select(p => new { Id = (long?)p.Id, Priority = p.Oem2 == oem ? 3 : 4 })
                .OrderBy(x => x.Priority)
                .FirstOrDefaultAsync(ct);
            if (pMatch != null)
            {
                matchedId = pMatch.Id;
                priority = pMatch.Priority;
            }
        }

        if (matchedId == null || matchedId == 0)
        {
            // OEM 录入习惯可能不同（空格、连字符等）；精确匹配失败后按搜索侧同一规则回退。
            // 必须先收集所有候选并拒绝歧义，不能因输入格式差异误打开另一产品。
            var normalizedOem = OemSearchNormalizer.Normalize(oem);
            if (normalizedOem.Length > 0)
            {
                var primaryCandidates = await _db.Database.SqlQuery<long>($"""
                    SELECT p.id AS "Value"
                    FROM products p
                    WHERE p.is_published = true AND p.is_discontinued = false
                      AND upper(regexp_replace(p.oem_no_display, '[^A-Za-z0-9]', '', 'g')) = {normalizedOem}
                    LIMIT 2
                    """).ToListAsync(ct);

                if (primaryCandidates.Count == 1)
                {
                    matchedId = primaryCandidates[0];
                }
                else if (primaryCandidates.Count > 1)
                {
                    _logger.LogWarning("GetByOemAsync: 规范化 OEM NO 1 匹配存在歧义 oem={Oem}", oem);
                    return null;
                }
            }

            if (matchedId == null && normalizedOem.Length > 0)
            {
                var aliasCandidates = await _db.Database.SqlQuery<long>($"""
                    SELECT DISTINCT candidate.product_id AS "Value"
                    FROM (
                        SELECT x.product_id
                        FROM cross_references x
                        JOIN products p ON p.id = x.product_id
                        WHERE x.is_published = true AND x.is_discontinued = false
                          AND NOT EXISTS (SELECT 1 FROM xref_oem_brand xb WHERE xb.brand = x.oem_brand AND xb.deleted_at IS NOT NULL)
                          AND p.is_published = true AND p.is_discontinued = false
                          AND upper(regexp_replace(x.oem_no_3, '[^A-Za-z0-9]', '', 'g')) = {normalizedOem}
                        UNION
                        SELECT p.id AS product_id
                        FROM products p
                        WHERE p.is_published = true AND p.is_discontinued = false
                          AND (
                            upper(regexp_replace(p.oem_2, '[^A-Za-z0-9]', '', 'g')) = {normalizedOem}
                            OR upper(regexp_replace(p.mr_1, '[^A-Za-z0-9]', '', 'g')) = {normalizedOem}
                          )
                    ) candidate
                    LIMIT 2
                    """).ToListAsync(ct);

                if (aliasCandidates.Count == 1)
                {
                    matchedId = aliasCandidates[0];
                }
                else if (aliasCandidates.Count > 1)
                {
                    _logger.LogWarning("GetByOemAsync: 规范化 OEM 匹配存在歧义 oem={Oem}", oem);
                    return null;
                }
            }
        }

        if (matchedId == null || matchedId == 0)
        {
            _logger.LogInformation("GetByOemAsync: 404 oem={Oem}", oem);
            return null;
        }
        _ = priority;  // 优先级仅用于匹配顺序, 已按顺序分段查询; 保留变量便于扩展
        // 复用 AdminProductService.GetByIdAsync: 投影逻辑统一, 避免重复字段映射
        var detail = await _adminService.GetByIdAsync(matchedId.Value, ct, DefaultMachineApplicationsPageSize);
        var detailBrands = detail.CrossReferences.Select(x => x.OemBrand).Where(x => x != null).Distinct().ToArray();
        if (detailBrands.Length > 0)
        {
            var disabledBrands = await _db.XrefOemBrands.AsNoTracking()
                .Where(b => b.DeletedAt != null && detailBrands.Contains(b.Brand))
                .Select(b => b.Brand)
                .ToListAsync(ct);
            if (disabledBrands.Count > 0)
                detail = detail with
                {
                    CrossReferences = detail.CrossReferences
                        .Where(x => x.OemBrand == null || !disabledBrands.Contains(x.OemBrand))
                        .ToList()
                };
        }
        // 缓存命中点: 30 秒, 产品数据 ETL 间变更可容忍 (管理员写入路径不读此缓存)
        _cache.SetWithSize(cacheKey, detail, TimeSpan.FromSeconds(30));
        return detail;
    }

    public async Task<PublicMachineApplicationsPageDto?> GetMachineApplicationsPageAsync(
        string oem, int page, int pageSize, CancellationToken ct = default)
    {
        var detail = await GetByOemAsync(oem, ct);
        if (detail is null) return null;
        return await _adminService.GetMachineApplicationsPageAsync(detail.Id, page, pageSize, ct);
    }

    public async Task<ProductDetailDto?> GetBySlugSegmentsAsync(
        string? pn1, string? pn2, string? brand, string oem3,
        CancellationToken ct = default)
    {
        // V2 Task 4.1: SEO URL 路径段查询
        //   - oem3 段必填 (核心匹配键)
        //   - pn1/pn2/brand 段可选 (用于二次校验, 防止误匹配其他产品)
        if (string.IsNullOrWhiteSpace(oem3)) return null;

        // 主查询: oem3 段直接调 GetByOemAsync (三级 fallback)
        //   WHY 不用 4 字段 AND: pn1/pn2/brand 段可能因 slug 化转义后字符变化, 严格匹配会漏
        //   oem3 已是唯一标识 (V2 主键), 单字段匹配足够; pn1/pn2/brand 段仅用于 URL 美观
        var detail = await GetByOemAsync(oem3, ct);
        if (detail == null) return null;

        // 二次校验: 若提供了 pn1/brand, 与查询结果比对, 不匹配则返回 null (避免 SEO URL 误导)
        //   WHY: SEO URL 应反映真实产品属性, 否则搜索引擎会索引错误关联
        if (!string.IsNullOrEmpty(pn1) && !string.IsNullOrEmpty(detail.ProductName1)
            && !string.Equals(BuildSlug(detail.ProductName1), pn1, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning("GetBySlugSegmentsAsync: pn1 段不匹配 url={Pn1} actual={Actual}",
                pn1, detail.ProductName1);
            return null;
        }
        if (!string.IsNullOrEmpty(brand))
        {
            // brand 段与 crossReferences 中任意 OemBrand 匹配即可
            var brandMatch = detail.CrossReferences?
                .Any(x => string.Equals(BuildSlug(x.OemBrand), brand, StringComparison.OrdinalIgnoreCase)) ?? false;
            if (!brandMatch)
            {
                _logger.LogWarning("GetBySlugSegmentsAsync: brand 段不匹配 url={Brand}", brand);
                return null;
            }
        }
        return detail;
    }

    public string BuildSlug(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "untitled";

        // V2 Task 4.5.12: 单一 slug 化逻辑
        //   步骤 1: 小写化 (与 BuildProductUrl 末尾 ToLowerInvariant 呼应)
        //   步骤 2: 空白/下划线/连续 - → 单个 -
        //   步骤 3: 非 ASCII (含中文) 用 Uri.EscapeDataString 转 UTF-8 %XX (大写)
        //   步骤 4: TrimIncompletePercentEncoding (避免末尾残留 % 或 %X 被视为不完整转义)
        //   步骤 5: 首尾 - 截断
        var s = input.Trim().ToLowerInvariant();
        // 空白/下划线/连续 - → 单 -
        var replaced = new System.Text.StringBuilder();
        bool lastWasDash = false;
        foreach (var ch in s)
        {
            if (ch == ' ' || ch == '_' || ch == '-')
            {
                if (!lastWasDash) { replaced.Append('-'); lastWasDash = true; }
            }
            else
            {
                replaced.Append(ch);
                lastWasDash = false;
            }
        }
        var collapsed = replaced.ToString();

        // 非 ASCII (含中文) 转 %XX 编码 (Uri.EscapeDataString 默认输出大写)
        //   WHY 不用 HttpClientFormUrlEncoder: 该编码器会把 - 当保留字符不转义, 但我们把 - 作为分隔符
        //   这里只对 collapsed 整体 escape, 然后 %XX 自然成为 slug 一部分 (浏览器/搜索引擎均可处理)
        var encoded = Uri.EscapeDataString(collapsed);

        // TrimIncompletePercentEncoding: 末尾若残留 % 或 %X (单字符转义), 截断到完整 %XX
        encoded = TrimIncompletePercentEncoding(encoded);

        // 首尾 - 截断
        return encoded.Trim('-');
    }

    /// <summary>
    /// 截断末尾不完整的 % 编码 (V2 Task 4.1.22 修复 F4-5)
    ///   场景: BuildSlug("A%") → "a%25" 完整, 但 BuildSlug("A%2") → "a%252" 也完整
    ///         真正风险在 Uri.EscapeDataString 输入含已转义序列时, 此处防御性截断
    /// </summary>
    private static string TrimIncompletePercentEncoding(string s)
    {
        if (string.IsNullOrEmpty(s)) return s;
        // 末尾是 % 或 %X (X 非十六进制): 截断
        if (s.EndsWith('%')) return s[..^1];
        if (s.Length >= 2 && s[^2] == '%')
        {
            // 末尾是 %X, 检查 X 是否十六进制
            var x = s[^1];
            if (!((x >= '0' && x <= '9') || (x >= 'A' && x <= 'F') || (x >= 'a' && x <= 'f')))
                return s[..^2];
        }
        return s;
    }

    public string BuildProductUrl(ProductDetailDto p)
    {
        // pn1/pn2/brand 段走 BuildSlug 小写化 (SEO 友好, 不参与 DB 反查)。
        var pn1Slug = BuildSlug(p.ProductName1);
        var pn2Slug = BuildSlug(p.ProductName2);
        // 公开 URL 必须与详情页展示的主 OEM3 保持一致，不能优先使用主表内部展示编号。
        var primaryXref = p.CrossReferences.FirstOrDefault(x => x.IsPublished && !string.IsNullOrWhiteSpace(x.OemNo3))
            ?? p.CrossReferences.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.OemNo3));
        var brand = primaryXref?.OemBrand;
        var brandSlug = BuildSlug(brand);
        // 无 OEM3 数据时才兼容回退主表编号。
        var oem3 = primaryXref?.OemNo3 ?? p.OemNoDisplay;
        // V24-F42 (spec F5-1): oem3 段保留大小写, 不走 BuildSlug
        //   WHY: 后端 GetByOemAsync 用 == 大小写敏感查询 (p.OemNoDisplay == oem),
        //        BuildSlug 会 ToLowerInvariant 小写化, 若 DB 中 OEM 含大写字母 (如 "F0001"),
        //        URL 输出 "f0001", 反查 p.OemNoDisplay == "f0001" 失败 → 404
        //   修复: oem3 段仅 URL 编码 (Uri.EscapeDataString), 保留原值大小写,
        //        后端 GetByOemAsync 用 Uri.UnescapeDataString 解码后精确匹配
        //   注: oem3 是 OEM 编号 (数字+字母), 通常不含空格/下划线, 无需 BuildSlug 折叠
        var oem3Slug = string.IsNullOrEmpty(oem3) ? "untitled" : Uri.EscapeDataString(oem3);
        // 不再整体 ToLowerInvariant：oem3Slug 保留原值大小写以便精确反查。
        return $"/products/{pn1Slug}/{pn2Slug}/{brandSlug}/{oem3Slug}";
    }
}
