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

        // 🔧 fix(2026-12-09 SEO 实测): 路径段中的 %2F/%20 等编码不会被框架自动还原
        //   (ASP.NET Core 出于路径穿越防护, 故意不解码 %2F)。
        //   OEM 号本身可能含斜杠 (如 "05.9600/3VG10EP4"), sitemap 输出 %2F 后若不还原,
        //   反查用 "05.9600%2F3VG10EP4" 匹配 DB 的 "05.9600/3VG10EP4" 必然失败 → 404。
        //   此处仅用于参数化 DB 查询, 不参与任何路径拼接, 无穿越风险。
        try
        {
            oem3 = Uri.UnescapeDataString(oem3);
        }
        catch (UriFormatException)
        {
            // 非法转义序列: 保留原值, 交给后续归一化匹配兜底
        }

        // 归一化基准: 路径段经路由绑定后可能仍是编码形态, 统一还原为「仅字母数字+小写」再比
        var pn1Normalized = NormalizeSlugForCompare(pn1);
        var brandNormalized = NormalizeSlugForCompare(brand);
        // "untitled" 是 BuildSlug 对空值的哨兵输出, 不代表真实值, 不能参与比较
        //   (sitemap 在 product_name_2/brand 为空时输出 /untitled/, 拿它当真值必不匹配 → 404)
        var pn1IsSentinel = pn1Normalized == "untitled";
        var brandIsSentinel = brandNormalized == "untitled";

        // 主查询: oem3 段走 GetByOemAsync (多级 fallback)
        var detail = await GetByOemAsync(oem3, ct);

        if (detail != null
            && SlugSegmentsMatch(detail, pn1Normalized, pn1IsSentinel, brandNormalized, brandIsSentinel))
        {
            return detail;
        }

        // 🔧 fix(2026-12-09 SEO 全量实测): OEM 号在不同品牌下重复是数据常态
        //   (各厂编号体系相互独立, 例如 "1030" 在 LEKANG 是 Air Filter, 在别家是 Exhaust Pipe)。
        //   GetByOemAsync 以 oem3 单键反查, 有歧义时只返回其中一条, 很可能不是 URL 指向的那条,
        //   于是二次校验失败 → 全量 10012 条 sitemap URL 中仍有 27 条 404。
        //   此时用 URL 自带的 brand(+pn1) 做歧义消解, 精确定位到唯一产品。
        var resolved = await ResolveBySlugSegmentsAsync(
            oem3, pn1Normalized, pn1IsSentinel, brandNormalized, brandIsSentinel, ct);
        if (resolved != null)
        {
            _logger.LogInformation(
                "GetBySlugSegmentsAsync: oem3 歧义消解 pn1={Pn1} brand={Brand} oem3={Oem3} → id={Id}",
                pn1, brand, oem3, resolved.Id);
            return resolved;
        }

        if (detail != null)
        {
            _logger.LogWarning(
                "GetBySlugSegmentsAsync: URL 段与产品不符 pn1={Pn1} brand={Brand} oem3={Oem3} actualName={Actual}",
                pn1, brand, oem3, detail.ProductName1);
        }
        return null;
    }

    /// <summary>
    /// 二次校验: URL 的 pn1/brand 段是否与产品一致 (归一化比较, 容忍 URL 编码差异)。
    /// 哨兵值 "untitled" 视为"该段无约束", 跳过校验。
    /// </summary>
    private static bool SlugSegmentsMatch(
        ProductDetailDto detail, string pn1Normalized, bool pn1IsSentinel,
        string brandNormalized, bool brandIsSentinel)
    {
        if (pn1Normalized.Length > 0 && !pn1IsSentinel && !string.IsNullOrEmpty(detail.ProductName1)
            && !string.Equals(NormalizeSlugForCompare(detail.ProductName1), pn1Normalized,
                StringComparison.Ordinal))
        {
            return false;
        }
        if (brandNormalized.Length > 0 && !brandIsSentinel)
        {
            // brand 段与 crossReferences 中任意 OemBrand 匹配即可
            return detail.CrossReferences?.Any(x =>
                string.Equals(NormalizeSlugForCompare(x.OemBrand), brandNormalized,
                    StringComparison.Ordinal)) ?? false;
        }
        return true;
    }

    /// <summary>
    /// 按 URL 段精确定位产品 (OEM 号跨品牌重复时的歧义消解)。
    ///
    /// 与 GetByOemAsync 的区别: 后者只认 oem3, 命中即返回; 本方法要求 brand/pn1 同时吻合,
    /// 用于"oem3 有多个候选、URL 已指明是哪一个"的场景。
    /// 候选数取 200 上限, 防止异常数据导致大结果集; 消歧后仍不唯一则放弃(返回 null)而非猜。
    /// </summary>
    private async Task<ProductDetailDto?> ResolveBySlugSegmentsAsync(
        string oem3, string pn1Normalized, bool pn1IsSentinel,
        string brandNormalized, bool brandIsSentinel, CancellationToken ct)
    {
        var hasPn1 = pn1Normalized.Length > 0 && !pn1IsSentinel;
        var hasBrand = brandNormalized.Length > 0 && !brandIsSentinel;
        if (!hasPn1 && !hasBrand) return null;  // 无可用消歧条件

        var rows = await (
            from x in _db.CrossReferences.AsNoTracking()
            join p in _db.Products.AsNoTracking() on x.ProductId equals p.Id
            where x.OemNo3 == oem3
                  && x.IsPublished && !x.IsDiscontinued
                  && p.IsPublished && !p.IsDiscontinued
                  && !_db.XrefOemBrands.Any(b => b.Brand == x.OemBrand && b.DeletedAt != null)
            select new { ProductId = p.Id, x.OemBrand, p.ProductName1 }
        ).Take(200).ToListAsync(ct);

        if (rows.Count == 0) return null;

        var matchedIds = rows
            .Where(r =>
                (!hasBrand || string.Equals(NormalizeSlugForCompare(r.OemBrand), brandNormalized,
                    StringComparison.Ordinal))
                && (!hasPn1 || string.Equals(NormalizeSlugForCompare(r.ProductName1), pn1Normalized,
                    StringComparison.Ordinal)))
            .Select(r => r.ProductId)
            .Distinct()
            .ToList();

        if (matchedIds.Count == 0) return null;

        // 多条候选不是"语义歧义": brand + pn1 已唯一确定产品语义, 剩余的多个 id
        //   只是源数据里同一产品的重复记录 (实测 "MO 3600" 在 BOL PLASTIQUE 下有 5 条
        //   记录指向同名产品)。按 id 升序取第一条, 保证同一 URL 每次结果一致 (确定性),
        //   同时避免把这 0.02% 的 sitemap URL 变成永久死链。
        if (matchedIds.Count > 1)
        {
            _logger.LogInformation(
                "GetBySlugSegmentsAsync: 同一 brand+pn1+oem3 有 {Count} 条重复产品记录, 取 id 最小者",
                matchedIds.Count);
        }
        matchedIds.Sort();
        return await _adminService.GetByIdAsync(matchedIds[0], ct, DefaultMachineApplicationsPageSize);
    }

    /// <summary>
    /// SEO 路径段与真实值的一致性比较基准: 归一化为「仅字母数字 + 小写」。
    ///
    /// WHY 不能直接用 BuildSlug 比较:
    ///   路径段经 ASP.NET 路由绑定后已被 URL 解码 (百分号编码还原为原始字符),
    ///   而 BuildSlug 输出的是编码后形态 (百分号编码被保留)。
    ///   两者字面不等但语义相同, 严格比较会把合法 URL 判成 404。
    ///
    /// 归一化后 "Air Filter"、"air-filter"、"air%20filter" 都得到 "airfilter", 语义一致即通过。
    /// </summary>
    private static string NormalizeSlugForCompare(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;

        // 路径段可能仍带 %XX (框架未解码的极端情况), 先解码再比对
        string decoded;
        try
        {
            decoded = Uri.UnescapeDataString(value);
        }
        catch (UriFormatException)
        {
            decoded = value;
        }

        var sb = new System.Text.StringBuilder(decoded.Length);
        foreach (var ch in decoded)
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
        }
        return sb.ToString();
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
