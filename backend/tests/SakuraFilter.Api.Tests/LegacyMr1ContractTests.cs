using FluentAssertions;
using Xunit;

namespace SakuraFilter.Api.Tests;

/// <summary>
/// ADR #103 回归守卫: 客户已确认真实 MR.1 尚未设计、字段必须为空。
/// legacy public.products.mr_1 不得再承载 OEM NO 1 锚点键， catalog.oem_mr1_mappings
/// 是真实 MR.1 的唯一载体（当前 0 行）。
/// </summary>
public class LegacyMr1ContractTests
{
    [Fact]
    public void Migration069_StopsOemKeyWrites_AndClearsLegacyMr1()
    {
        var sql = File.ReadAllText(FindRepoFile(
            "backend", "migrations", "069_clear_legacy_mr1_contract.sql"));

        sql.Should().Contain("UPDATE public.products SET mr_1 = NULL WHERE mr_1 IS NOT NULL;");
        sql.Should().Contain("pg_get_functiondef('catalog.publish_oem_clean_batch(bigint)'::regprocedure)");
        sql.Should().Contain("NULL::varchar(50) AS mr_1,");
        sql.Should().Contain("mr_1                = NULL,");
        sql.Should().Contain("pg_get_functiondef(");
        sql.Should().Contain("'oem_no_1', v_oem_key, 'trigger', 'catalog_override'");
    }

    [Fact]
    public void ManualCatalogCreate_NeverWritesOemAnchorIntoLegacyMr1()
    {
        var src = File.ReadAllText(FindRepoFile(
            "backend", "src", "SakuraFilter.Api", "Endpoints", "AdminOemCatalogEndpoints.cs"));
        src.Should().Contain("string? legacyMr1 = null;");
        src.Should().NotContain("Regex.IsMatch(catalogKey, \"^[A-Za-z0-9_-]{1,50}$\") ? catalogKey : null");
    }

    [Fact]
    public void PublicReadPaths_DoNotUseLegacyMr1AsBusinessKey()
    {
        var sitemap = File.ReadAllText(FindRepoFile(
            "backend", "src", "SakuraFilter.Api", "Endpoints", "SitemapEndpoints.cs"));
        sitemap.Should().Contain("catalog_product_id IS NOT NULL");
        sitemap.Should().Contain("orderby p.Id");
        sitemap.Should().NotContain("p.Mr1");
        sitemap.Should().NotContain("p.mr_1");

        var detail = File.ReadAllText(FindRepoFile(
            "backend", "src", "SakuraFilter.Api", "Services", "IProductDetailService.cs"));
        detail.Should().NotContain("p.Mr1");
        detail.Should().NotContain("p.mr_1");

        var page = File.ReadAllText(FindRepoFile(
            "backend", "src", "SakuraFilter.Api", "Pages", "Products", "Detail.cshtml.cs"));
        page.Should().NotContain("Product.Mr1");
        page.Should().NotContain("p.Mr1");

        var search = File.ReadAllText(FindRepoFile(
            "backend", "src", "SakuraFilter.Api", "Controllers", "PublicSearchController.cs"));
        search.Should().Contain("hitProductIds");
        search.Should().NotContain("hitMr1s");
        search.Should().NotContain("hit.Mr1");
    }

    [Fact]
    public void MeiliIndex_DoesNotExposeOrIndexMr1()
    {
        var src = File.ReadAllText(FindRepoFile(
            "backend", "src", "SakuraFilter.Search", "MeiliSearchProvider.cs"));
        src.Should().Contain("Mr1: null,");
        src.Should().NotContain("Mr1: p.Mr1");
        src.Should().NotContain("Mr1: r.Mr1");
        src.Should().NotContain("if (string.IsNullOrWhiteSpace(r.Mr1))");
        src.Should().NotContain("\"id\", \"mr_1\",");
        src.Should().NotContain("\"mr_1\",                       // MR.1 主键搜索");
    }

    private static string FindRepoFile(params string[] parts)
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            var candidate = Path.Combine(new[] { current.FullName }.Concat(parts).ToArray());
            if (File.Exists(candidate)) return candidate;
            current = current.Parent;
        }

        throw new FileNotFoundException($"未找到仓库文件: {Path.Combine(parts)}");
    }
}
