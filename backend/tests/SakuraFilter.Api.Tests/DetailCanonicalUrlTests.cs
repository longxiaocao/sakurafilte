using System.Reflection;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using SakuraFilter.Api.Pages.Products;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.DTOs;
using Xunit;

namespace SakuraFilter.Api.Tests;

/// <summary>
/// ADR #102 回归守卫: SSR 详情页 canonical/og:url 必须取 catalog enrich 前的 legacy URL 契约快照,
/// 与 sitemap.xml / slug 二次校验逐字同源, 避免 canonical 与 sitemap 大面积冲突 (实测 59.6% 首选 OEM 3 不同)。
/// </summary>
public class DetailCanonicalUrlTests
{
    [Fact]
    public void CanonicalUrl_UsesLegacySnapshot_NotCatalogEnrichedProduct()
    {
        var legacy = MakeDto("Hydraulic Filter", null,
            new XrefInfo(1, "Hydraulic Filter", "SF", "SL 14505", null, 0, null, true, 0));
        var catalogEnriched = MakeDto("Hydraulic Filter", "Primary filter",
            new XrefInfo(2, "Hydraulic Filter", "ASAS FILTER", "HF 486", null, 0, null, true, 0));

        // BuildSlug / BuildProductUrl 为纯函数, ProductDetailService 构造不访问依赖
        var detailService = new ProductDetailService(null!, null!, null!, null!);
        var model = new DetailModel(detailService, null!, null!, null!, null!);
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("example.com");
        model.PageContext = new PageContext { HttpContext = httpContext };

        SetPrivate(model, "Product", catalogEnriched);
        SetPrivate(model, "_canonicalProduct", legacy);

        // 页面显示已 catalog 化 (pn2 来自机型应用, xref 来自 catalog)
        model.Product!.ProductName2.Should().Be("Primary filter");
        // 但 canonical 仍冻结在 sitemap 同款的 legacy URL 契约上
        model.CanonicalUrl.Should().Be("https://example.com/products/hydraulic-filter/untitled/sf/SL%2014505");
        model.CanonicalUrl.Should().NotContain("primary-filter");
        model.CanonicalUrl.Should().NotContain("hf-486");
    }

    [Fact]
    public void CanonicalUrl_WhenNoLegacySnapshot_Returns404Fallback()
    {
        var detailService = new ProductDetailService(null!, null!, null!, null!);
        var model = new DetailModel(detailService, null!, null!, null!, null!);
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("example.com");
        model.PageContext = new PageContext { HttpContext = httpContext };

        model.CanonicalUrl.Should().Be("https://example.com/products/404");
    }

    private static void SetPrivate(object target, string name, object? value)
    {
        var prop = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (prop?.SetMethod is not null)
        {
            prop.SetValue(target, value);
            return;
        }
        var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        field.Should().NotBeNull($"字段或属性 {name} 应存在");
        field!.SetValue(target, value);
    }

    private static ProductDetailDto MakeDto(string pn1, string? pn2, params XrefInfo[] xrefs) => new(
        Id: 1, OemNoDisplay: "SH 56212", Oem2: null, Mr1: "SH56212",
        ProductName1: pn1, ProductName2: pn2, Type: "hydraulic",
        IsPublished: true, Remark: null, RowVersion: 0,
        D1Mm: null, D2Mm: null, D3Mm: null, D4Mm: null,
        H1Mm: null, H2Mm: null, H3Mm: null, H4Mm: null,
        D7Thread: null, D8Thread: null, NoCheckValves: null, NoBypassValves: null,
        NoCheckValvesRaw: null, NoBypassValvesRaw: null, Media: null, MediaModel: null,
        BypassValveLr: null, BypassValveHr: null, Efficiency1: null, Efficiency2: null,
        BypassPressure: null, CollapsePressureBar: null, BypassValveLrRaw: null,
        BypassValveHrRaw: null, BypassPressureRaw: null, CollapsePressureBarRaw: null,
        SealingMaterial: null, TempRange: null,
        QtyPerCarton: null, WeightKgs: null, CartonLengthMm: null, CartonWidthMm: null,
        CartonHeightMm: null, MasterBoxQty: null, MasterBoxWeightKgs: null,
        MasterBoxLengthMm: null, MasterBoxWidthMm: null, MasterBoxHeightMm: null,
        VolumePerCartonM3: null,
        IsDiscontinued: false, CreatedAt: DateTime.UtcNow, UpdatedAt: DateTime.UtcNow,
        CrossReferences: xrefs.ToList(), MachineApplications: new(), Images: new());
}
