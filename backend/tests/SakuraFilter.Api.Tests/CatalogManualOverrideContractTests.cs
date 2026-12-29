using FluentAssertions;
using Xunit;

namespace SakuraFilter.Api.Tests;

public sealed class CatalogManualOverrideContractTests
{
    [Fact]
    public void Migration_UsesOemNo1Anchor_AndKeepsManualValuesSeparate()
    {
        var path = FindRepoFile("backend/migrations/045_catalog_manual_overrides.sql");
        var sql = File.ReadAllText(path);

        sql.Should().Contain("catalog.oem_product_overrides");
        sql.Should().Contain("catalog.oem_product_override_audit");
        sql.Should().Contain("catalog.normalize_oem_no1(p_oem_no_1)");
        sql.Should().Contain("p_expected_xmin");
        sql.Should().Contain("ERRCODE");
        sql.Should().Contain("INSERT INTO catalog.oem_product_overrides (oem_product_id, override_values, updated_by, change_reason)");
        sql.Should().NotContain("(oem_product_id, values, updated_by, change_reason)");
    }

    [Fact]
    public void Migration_ExplicitlyRejectsBaseIdentityFields()
    {
        var path = FindRepoFile("backend/migrations/045_catalog_manual_overrides.sql");
        var sql = File.ReadAllText(path);

        sql.Should().Contain("OEM NO 1");
        sql.Should().Contain("MR.1");
        sql.Should().Contain("changed_fields");
    }

    [Fact]
    public void Endpoint_UsesOverrideRoute_AndDoesNotReuseLegacyProductUpdate()
    {
        var path = FindRepoFile("backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs");
        var source = File.ReadAllText(path);

        source.Should().Contain("/products/override/{**oemNo1}");
        source.Should().Contain("catalog.apply_oem_product_override");
        source.Should().Contain("CATALOG_OVERRIDE_CONFLICT");
        // 无覆盖行的产品也必须返回可比较的 rowVersion（产品行 xmin），否则首次覆盖无乐观锁保护
        source.Should().Contain("COALESCE(o.xmin, p.xmin)::text");
        source.Should().Contain("LEFT JOIN catalog.oem_product_overrides");
        source.Should().Contain("overrideValues");
        source.Should().Contain("SELECT id FROM catalog.oem_products WHERE oem_key = catalog.normalize_oem_no1(@oem_no_1)");
        source.Should().Contain("LEFT JOIN catalog.oem_product_overrides o ON o.oem_product_id = p.id");
        source.Should().Contain("effective_spec_payload");
        source.Should().Contain("o.override_values->>'productName1'");
        source.Should().NotContain("AdminProductService svc");
    }

    private static string FindRepoFile(string relativePath)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md"))) dir = dir.Parent;
        return Path.Combine(dir?.FullName ?? throw new InvalidOperationException("仓库根目录未找到"), relativePath);
    }
}
