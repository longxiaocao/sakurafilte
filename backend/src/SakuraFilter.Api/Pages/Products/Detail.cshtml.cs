using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.DTOs;
using SakuraFilter.Infrastructure.Data;

namespace SakuraFilter.Api.Pages.Products;

/// <summary>
/// V2 Task 4.1: 产品详情页 Razor PageModel (SSR)
///
/// 设计目标:
///   - 服务端渲染产品详情 HTML, 搜索引擎可直接索引 (修复漏洞 3/11/14/15)
///   - Vue client mount 在浏览器端接管交互层 (非 hydration 模式)
///   - 复用 IProductDetailService 公共服务 (修复 F19), 与 PublicProductController 查询逻辑统一
///
/// 路由: /products/{pn1}/{pn2}/{brand}/{oem3}
///   - oem3 段为核心匹配键 (调 IProductDetailService.GetBySlugSegmentsAsync)
///   - pn1/pn2/brand 段用于二次校验 (防止 SEO URL 误导), 不参与主查询
///
/// 安全:
///   - 404 渲染友好页 + 站内搜索入口 (修复 F2-16)
///   - JSON 数据岛用 @Json.Serialize (Razor @ 自动 HTML 编码, 修复 F2-1)
///   - 禁用 @Html.Raw, 防止 Product.remark/productName1 中 &lt;/script&gt; 截断攻击
/// </summary>
public class DetailModel : PageModel
{
    private readonly IProductDetailService _detailService;
    private readonly PublicCatalogDisplayService _catalogDisplay;
    private readonly OemCatalogImageService _catalogImages;
    private readonly ProductDbContext _db;
    private readonly ILogger<DetailModel> _logger;

    public DetailModel(
        IProductDetailService detailService,
        PublicCatalogDisplayService catalogDisplay,
        OemCatalogImageService catalogImages,
        ProductDbContext db,
        ILogger<DetailModel> logger)
    {
        _detailService = detailService;
        _catalogDisplay = catalogDisplay;
        _catalogImages = catalogImages;
        _db = db;
        _logger = logger;
    }

    /// <summary>产品详情 DTO; 查不到时为 null (404 分支渲染)</summary>
    public ProductDetailDto? Product { get; private set; }

    /// <summary>ADR #101: 详情主体匹配到的 catalog 行 (推荐块 catalog 分组锚点); 无匹配历史手工行时为 null</summary>
    private CatalogDisplayData? _catalogData;

    /// <summary>ADR #102: SEO URL 契约快照 (catalog enrich 前的 legacy 产品); canonical/og:url 与 sitemap 逐字同源</summary>
    private ProductDetailDto? _canonicalProduct;

    /// <summary>同 MR.1 其他 OEM 3 推荐列表 (前台"同 MR.1 其他品牌"区块)</summary>
    public List<SiblingOem3Item> SiblingOem3List { get; private set; } = new();

    /// <summary>SSR 兜底主图 (取 Product.Images 中 IsPrimary=true 的第一张; 无则 null)</summary>
    public ProductImageInfo? PrimaryImage { get; private set; }

    /// <summary>SEO 标题</summary>
    public string SeoTitle => Product == null
        ? "产品不存在 - SakuraFilter"
        : $"{Product.OemNoDisplay} {Product.ProductName1} {Product.ProductName2}".Trim();

    /// <summary>SEO 描述 (前 160 字符, 超出截断)</summary>
    public string SeoDescription
    {
        get
        {
            if (Product == null) return "产品不存在";
            var parts = new[]
            {
                Product.ProductName1,
                Product.ProductName2,
                $"OEM: {Product.OemNoDisplay}",
                Product.Type,
                Product.D1Mm.HasValue ? $"D1={Product.D1Mm}mm" : null,
                Product.H1Mm.HasValue ? $"H1={Product.H1Mm}mm" : null
            }.Where(x => !string.IsNullOrWhiteSpace(x));
            var desc = string.Join(" | ", parts);
            return desc.Length > 160 ? desc[..160] + "..." : desc;
        }
    }

    /// <summary>
    /// ADR #102: 规范 URL (用于 canonical link 与 og:url)。
    ///   WHY: ADR #99 将展示字段 enrich 为 catalog 后, Product.CrossReferences 变为 catalog 顺序
    ///        (ORDER BY x.id), 而 sitemap 与 slug 解析冻结在 legacy 首 xref 契约
    ///        (brand_sort_order → sort_order → oem_no_3)。实测两口径首选 OEM 3 在
    ///        29056/48735 (59.6%) 产品上不同, 20 条 sitemap 抽样中 12 条 canonical 不在 sitemap 内,
    ///        构成真实 canonical/sitemap 冲突。此处统一取 enrich 前的 legacy 快照生成 URL,
    ///        实现「显示数据 100% catalog, URL 契约 100% legacy」职责分离, 零 URL 漂移。
    /// </summary>
    public string CanonicalUrl => _canonicalProduct == null
        ? $"{Request.Scheme}://{Request.Host}/products/404"
        : $"{Request.Scheme}://{Request.Host}{_detailService.BuildProductUrl(_canonicalProduct)}";

    /// <summary>
    /// ADR #100: 推荐条目 SEO URL (修复空段 404)。
    ///   原模板直接拼原始值 `/products/@s.ProductName1/@s.ProductName2/...` —
    ///   pn2/brand 为空时产生 `//` 空段, 经 nginx merge_slashes 折叠后路由段错位 → 全部 404。
    ///   现改与 BuildProductUrl 完全同规则: pn1/pn2/brand 走 BuildSlug (空值 → "untitled" 哨兵,
    ///   slug 解析侧跳过校验), oem3 段保留大小写 EscapeDataString (BuildSlug 会小写化不能用)。
    /// </summary>
    public string BuildSiblingUrl(SiblingOem3Item s)
    {
        var pn1 = _detailService.BuildSlug(s.ProductName1);
        var pn2 = _detailService.BuildSlug(s.ProductName2);
        var brand = _detailService.BuildSlug(s.OemBrand);
        var oem3 = string.IsNullOrWhiteSpace(s.OemNo3) ? "untitled" : Uri.EscapeDataString(s.OemNo3);
        return $"/products/{pn1}/{pn2}/{brand}/{oem3}";
    }

    /// <summary>OG 图像 URL (取主图; 无则站点默认图)</summary>
    public string OgImage => PrimaryImage?.ImageUrl ?? $"{Request.Scheme}://{Request.Host}/static/og-default.png";

    /// <summary>
    /// V2 Task 4.1.1: 详情页入口
    ///   - 调 IProductDetailService.GetBySlugSegmentsAsync (三级 fallback + 二次校验)
    ///   - 查 sibling OEM 3 (同 MR.1 其他上架 OEM 3)
    ///   - 404 时设置状态码 + 渲染友好页 (修复 F2-16)
    /// </summary>
    public async Task<IActionResult> OnGetAsync(
        string pn1, string pn2, string brand, string oem3,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(oem3))
        {
            Response.StatusCode = 404;
            return Page();
        }

        // V2 Task 4.1.1: 调公共 IProductDetailService.GetBySlugSegmentsAsync
        //   WHY 不直接查 DB: 与 PublicProductController 共用查询逻辑, 避免 F19 重复
        Product = await _detailService.GetBySlugSegmentsAsync(pn1, pn2, brand, oem3, ct);

        if (Product == null)
        {
            // F2-16: 404 渲染友好页 + 站内搜索入口 (非裸 404 空响应)
            _logger.LogInformation("Detail OnGetAsync: 404 pn1={Pn1} pn2={Pn2} brand={Brand} oem3={Oem3}",
                pn1, pn2, brand, oem3);
            Response.StatusCode = 404;
            return Page();
        }

        // ADR #102: 先冻结 legacy URL 契约快照, 再做 catalog 显示 enrich (顺序不可颠倒)。
        //   canonical 与 sitemap/slug 解析共用同一 legacy 首 xref 口径, 保证 0 URL 漂移。
        _canonicalProduct = Product;

        // ADR #99: 显示口径统一到 catalog — slug 解析仍走 legacy (三级 fallback + 二次校验),
        //   但展示字段 (OEM 2/名称 2/规格/备注/交叉引用/机型应用/图片) 全部改读 catalog,
        //   与公开 SPA (/seo/... → /api/public/oem-catalog/products) 单一数据路径。
        //   匹配失败或查询异常时回退 legacy 值, SSR 永不因 catalog enrich 失败而 500。
        Product = await EnrichFromCatalogAsync(Product, ct);

        // 取主图 (SSR 兜底 + og:image)
        PrimaryImage = Product.Images?.FirstOrDefault(i => i.IsPrimary)
                       ?? Product.Images?.FirstOrDefault();

        // ADR #101: 推荐块 MR.1 分组锚点与列表数据源统一到 catalog。
        //   - 锚点优先 catalog.oem_mr1_mappings.mr1; 表内无映射时用当前 catalog.oem_products.id
        //     (生产实测 legacy products.mr_1 与 OEM NO.1 1:1, 故语义等价且覆盖全部 48733 行)。
        //   - 仅当 catalog 匹配失败 (历史手工行) 或查询异常时才回退 legacy, 绝不空白。
        //   WHY 直接查 DB 而非调 API: SSR 页内避免 HTTP 自调用, 减少网络往返。
        if (_catalogData is not null)
        {
            try
            {
                var catalogItems = await _catalogDisplay.GetSiblingRecommendationsAsync(
                    _catalogData.CatalogId, _catalogData.OemNo1Display, 50, ct);
                SiblingOem3List = catalogItems.Select(i => new SiblingOem3Item
                {
                    OemBrand = i.OemBrand,
                    OemNo3 = i.OemNo3,
                    Oem2 = i.Oem2,
                    SortOrder = i.SortOrder,
                    MachineType = null,
                    ProductName1 = i.ProductName1,
                    ProductName2 = i.ProductName2
                }).ToList();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "SSR catalog sibling query failed for catalog {Id}; fallback to legacy", _catalogData.CatalogId);
                SiblingOem3List = await LoadSiblingOem3Async(Product.Mr1 ?? string.Empty, Product.OemNoDisplay, ct);
            }
        }
        else if (!string.IsNullOrEmpty(Product.Mr1))
        {
            // 历史手工行 (catalog 无匹配): 保留 legacy 回退
            SiblingOem3List = await LoadSiblingOem3Async(Product.Mr1, Product.OemNoDisplay, ct);
        }

        // ADR #100: 每个条目机型摘要按 catalog 机型应用覆盖 (含 OEM 3 回退匹配), 保持推荐块无 legacy 显示值
        await EnrichSiblingMachineTypeFromCatalogAsync(SiblingOem3List, ct);

        return Page();
    }

    /// <summary>
    /// 查询同 MR.1 其他上架 OEM 3 (排除当前产品自身)
    ///   - 排序: brand_sort_order → sort_order → oem_no_3 (与 PublicProductController.GetSiblingOem3 一致)
    ///   - 过滤: is_published=true AND is_discontinued=false (前台不展示下架/未发布)
    ///   - 限制: 最多 50 条 (防止极端情况下拖慢 SSR)
    /// </summary>
    private async Task<List<SiblingOem3Item>> LoadSiblingOem3Async(
        string mr1, string currentOemDisplay, CancellationToken ct)
    {
        // V2 Task 4.1.1: LEFT JOIN xref_oem_brands 取 brand_sort_order (软删除 brand 排末尾)
        //   WHY int.MaxValue 兜底: brand 软删除时 brand_sort_order 为 null, 排序时按最大值兜底
        var items = await (
            from x in _db.CrossReferences.AsNoTracking()
            join p in _db.Products.AsNoTracking() on x.ProductId equals p.Id
            where p.Mr1 == mr1
                  && !p.IsDiscontinued
                  && p.IsPublished
                  && !x.IsDiscontinued
                  && x.IsPublished
                  && x.OemNo3 != currentOemDisplay  // 排除当前产品自身
            orderby (_db.XrefOemBrands
                        .Where(b => b.Brand == x.OemBrand && b.DeletedAt == null)
                        .Select(b => (int?)b.SortOrder)
                        .FirstOrDefault() ?? int.MaxValue),
                    x.SortOrder,
                    x.OemNo3
            select new SiblingOem3Item
            {
                OemBrand = x.OemBrand,
                OemNo3 = x.OemNo3,
                Oem2 = x.Oem2,
                SortOrder = x.SortOrder,
                MachineType = x.MachineType,
                ProductName1 = p.ProductName1,
                ProductName2 = p.ProductName2
            }).Take(50).ToListAsync(ct);

        return items;
    }

    /// <summary>
    /// ADR #100: 批量用 catalog 机型应用覆盖推荐条目的机型显示 (MachineType)。
    ///   - 匹配键: catalog.normalize_oem_no1(OemNo3) → catalog.oem_products.oem_key (与详情主体 enrich 同口径)。
    ///   - 机型摘要: 该目录产品第一条「机型字典启用」的机型应用 brand + model (与公开 SPA 机型应用表同源)。
    ///   - 无匹配目录行 / 无启用机型应用 → 保留 legacy machine_type, 推荐块永不因 enrich 失败而空白。
    ///   - 单条 SQL 批量查询 (最多 50 条目), 避免 N+1; 异常仅记日志回退 legacy。
    /// </summary>
    private async Task EnrichSiblingMachineTypeFromCatalogAsync(List<SiblingOem3Item> items, CancellationToken ct)
    {
        var oemNos = items
            .Where(i => !string.IsNullOrWhiteSpace(i.OemNo3))
            .Select(i => i.OemNo3!)
            .Distinct()
            .Take(50)
            .ToArray();
        if (oemNos.Length == 0) return;

        Dictionary<string, string> catalogTypes;
        try
        {
            catalogTypes = await _catalogDisplay.GetMachineTypeSummariesAsync(oemNos, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SSR sibling catalog machine-type enrichment failed; keep legacy machine_type");
            return;
        }

        foreach (var item in items)
        {
            if (item.OemNo3 != null && catalogTypes.TryGetValue(item.OemNo3, out var summary))
            {
                item.MachineType = summary;
            }
        }
    }

    /// <summary>
    /// ADR #99: 用 catalog 口径覆盖 DTO 显示字段。
    ///   - 按 catalog.normalize_oem_no1(OemNoDisplay) 匹配; 无匹配 (历史手工行) 时原样返回。
    ///   - OEM 2 覆盖为 override 值: legacy oem_2 100% 复制 OEM 编号 (ETL 历史伪影), catalog 口径为 null → 显示「-」。
    ///   - 规格/名称 2/备注/交叉引用/机型应用与公开 SPA 详情端点完全同源。
    ///   - 图片: catalog 有图则用 catalog (与 SPA 一致); catalog 无图保留 legacy 主图 (兼容旧数据)。
    ///   - 任何异常仅记日志并回退 legacy, 不影响 SSR 可用性。
    /// </summary>
    private async Task<ProductDetailDto> EnrichFromCatalogAsync(ProductDetailDto product, CancellationToken ct)
    {
        CatalogDisplayData? data;
        try
        {
            data = await _catalogDisplay.GetByOemDisplayAsync(product.OemNoDisplay, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SSR catalog enrichment query failed for {Oem}; fallback to legacy display", product.OemNoDisplay);
            _catalogData = null;
            return product;
        }

        _catalogData = data;
        if (data is null) return product;

        var specs = data.Specs;
        var images = product.Images;
        try
        {
            var catalogImages = await _catalogImages.ListAsync(data.OemNo1Display, ct);
            if (catalogImages.Count > 0)
            {
                images = catalogImages.Select(i => new ProductImageInfo(
                    Id: i.Slot, ProductId: data.CatalogId, Slot: i.Slot, ImageKey: i.ImageKey,
                    ImageUrl: i.ImageUrl, SizeBytes: i.SizeBytes, ContentType: i.ContentType,
                    Width: null, Height: null, IsPrimary: i.Slot == 1,
                    UploadedAt: i.UploadedAt, UploadedBy: i.UploadedBy,
                    OemNo3: null, ImageRole: i.Slot == 1 ? "primary" : "secondary", ShowDimension: false)).ToList();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SSR catalog image enrichment failed for {Oem}; keep legacy images", data.OemNo1Display);
        }

        return product with
        {
            Oem2 = data.Oem2,
            ProductName1 = data.ProductName1 ?? product.ProductName1,
            ProductName2 = data.ProductName2,
            Type = string.IsNullOrWhiteSpace(data.Type) ? product.Type : data.Type,
            Remark = data.Remark ?? product.Remark,
            D1Mm = CatalogSpecJson.SpecNumberAny(specs, "d1"),
            D2Mm = CatalogSpecJson.SpecNumberAny(specs, "d2"),
            D3Mm = CatalogSpecJson.SpecNumberAny(specs, "d3"),
            D4Mm = CatalogSpecJson.SpecNumberAny(specs, "d4"),
            H1Mm = CatalogSpecJson.SpecNumberAny(specs, "h1"),
            H2Mm = CatalogSpecJson.SpecNumberAny(specs, "h2"),
            H3Mm = CatalogSpecJson.SpecNumberAny(specs, "h3"),
            H4Mm = CatalogSpecJson.SpecNumberAny(specs, "h4"),
            D7Thread = CatalogSpecJson.ReadSpecText(specs, "d7"),
            D8Thread = CatalogSpecJson.ReadSpecText(specs, "d8"),
            NoCheckValves = CatalogSpecJson.SpecIntAny(specs, "no_check_valves"),
            NoBypassValves = CatalogSpecJson.SpecIntAny(specs, "no_bypass_valves"),
            Media = CatalogSpecJson.ReadSpecText(specs, "media"),
            MediaModel = CatalogSpecJson.ReadSpecText(specs, "media_model"),
            BypassValveLr = CatalogSpecJson.SpecNumberAny(specs, "bypass_valve_lr", "bypass_valve_setting_lr"),
            BypassValveHr = CatalogSpecJson.SpecNumberAny(specs, "bypass_valve_hr", "bypass_valve_setting_hr"),
            Efficiency1 = CatalogSpecJson.ReadSpecText(specs, "efficiency_1"),
            Efficiency2 = CatalogSpecJson.ReadSpecText(specs, "efficiency_2"),
            BypassPressure = CatalogSpecJson.SpecNumberAny(specs, "bypass_pressure"),
            CollapsePressureBar = CatalogSpecJson.SpecNumberAny(specs, "collapse_pressure_bar", "δ_collapse_pressure"),
            SealingMaterial = CatalogSpecJson.ReadSpecText(specs, "seal_material"),
            TempRange = CatalogSpecJson.SpecTextAny(specs, "temp_range", "temperature_range"),
            QtyPerCarton = CatalogSpecJson.SpecIntAny(specs, "qty_per_carton"),
            WeightKgs = CatalogSpecJson.SpecNumberAny(specs, "weight_kgs"),
            CartonLengthMm = CatalogSpecJson.SpecNumberAny(specs, "carton_length_mm"),
            CartonWidthMm = CatalogSpecJson.SpecNumberAny(specs, "carton_width_mm"),
            CartonHeightMm = CatalogSpecJson.SpecNumberAny(specs, "carton_height_mm"),
            VolumePerCartonM3 = CatalogSpecJson.SpecNumberAny(specs, "volume_per_carton_m3"),
            CrossReferences = data.CrossReferences,
            MachineApplications = data.MachineApplications,
            MachineApplicationCount = data.MachineApplicationCount,
            Images = images
        };
    }
}

/// <summary>
/// 同 MR.1 其他 OEM 3 推荐项 (SSR 渲染用)
///   - 与 PublicProductController.GetSiblingOem3 返回结构对齐 (字段名 camelCase → PascalCase 适配 C#)
///   - 新增 ProductName1/ProductName2: SSR 拼接 SEO URL 用 (BuildProductUrl 需要 pn1/pn2)
/// </summary>
public class SiblingOem3Item
{
    public string? OemBrand { get; set; }
    public string? OemNo3 { get; set; }
    public string? Oem2 { get; set; }
    public int SortOrder { get; set; }
    public string? MachineType { get; set; }
    public string? ProductName1 { get; set; }
    public string? ProductName2 { get; set; }
}
