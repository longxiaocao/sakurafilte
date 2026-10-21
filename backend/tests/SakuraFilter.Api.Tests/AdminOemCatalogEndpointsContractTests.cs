using FluentAssertions;
using Xunit;

namespace SakuraFilter.Api.Tests;

public class AdminOemCatalogEndpointsContractTests
{
    [Fact]
    public void EndpointModule_ProvidesProtectedReadOnlyCatalogRoutes()
    {
        var endpoint = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "AdminOemCatalogEndpoints.cs"));
        var registration = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Extensions", "EndpointRouteBuilderExtensions.cs"));

        endpoint.Should().Contain("MapGroup(\"/api/admin/oem-catalog\")");
        endpoint.Should().Contain("RequireAuthorization(\"Admin\")");
        endpoint.Should().Contain("MapGet(\"/summary\"");
        endpoint.Should().Contain("MapGet(\"/products\"");
        endpoint.Should().Contain("MapGet(\"/product-management\"");
        endpoint.Should().Contain("MapGet(\"/product-management/typeahead\"");
        endpoint.Should().Contain("jsonb_array_elements_text(");
        endpoint.Should().Contain("FROM catalog.oem_cross_references");
        endpoint.Should().Contain("catalog.oem_cross_references");
        endpoint.Should().Contain("catalog.spec_number(e.effective_spec_payload");
        endpoint.Should().Contain("mr1 = (string?)null");
        var managementRoute = endpoint.Substring(endpoint.IndexOf("MapGet(\"/product-management\"", StringComparison.Ordinal));
        managementRoute = managementRoute[..managementRoute.IndexOf("MapGet(\"/quality/conflicts\"", StringComparison.Ordinal)];
        managementRoute.Should().NotContain("catalog.oem_mr1_mappings");
        managementRoute.Should().NotContain("FROM products");
        managementRoute.Should().Contain("string? productName1");
        managementRoute.Should().Contain("@product_name IS NULL OR regexp_replace(lower(e.effective_product_names::text)");
        foreach (var field in new[] { "productName2", "machineBrand", "machineModel", "modelName", "engineBrand", "engineType", "media", "mediaModel", "sealingMaterial", "efficiency1" })
            managementRoute.Should().Contain($"string? {field}");
        managementRoute.Should().Contain("EXISTS (SELECT 1 FROM catalog.oem_machine_applications a");
        managementRoute.Should().Contain("@machine_brand IS NULL OR regexp_replace(lower(a.machine_brand)");
        managementRoute.Should().Contain("@product_name_2 IS NULL OR EXISTS (SELECT 1 FROM catalog.oem_machine_applications");
        managementRoute.Should().Contain("e.effective_spec_payload->>'d7'");
        managementRoute.Should().Contain("e.effective_spec_payload->>'d8'");
        managementRoute.Should().Contain("string? engineType");
        foreach (var field in new[] { "d1", "d2", "d3", "d4", "h1", "h2", "h3", "h4" })
        {
            managementRoute.Should().Contain($"catalog.spec_number(e.effective_spec_payload, '{field}') >= @{field}_min - @tolerance");
            managementRoute.Should().Contain($"catalog.spec_number(e.effective_spec_payload, '{field}') <= @{field}_max + @tolerance");
        }
        managementRoute.Should().Contain("Math.Clamp(pageSize == 0 ? 50 : pageSize, 1, 200)");
        foreach (var field in new[] { "productName2", "machineBrand", "machineModel", "modelName", "engineBrand", "engineType", "media", "mediaModel", "sealingMaterial", "efficiency1" })
            endpoint.Should().Contain($"\"{field}\" =>");
        endpoint.Should().Contain("MapGet(\"/products/{**oemNo1}\"");
        endpoint.Should().Contain("MapGet(\"/products/xrefs/{**oemNo1}\"");
        endpoint.Should().Contain("MapGet(\"/products/applications/{**oemNo1}\"");
        endpoint.Should().Contain("WHERE p.oem_key = catalog.normalize_oem_no1(@oem_no_1)");
        endpoint.Should().Contain("WHERE oem_key = catalog.normalize_oem_no1(@oem_no_1)");
        endpoint.Should().Contain("MapGet(\"/quality/conflicts\"");
        endpoint.Should().Contain("MapGet(\"/quality/missing-oem\"");
        endpoint.Should().Contain("staging.product_spec_conflict_summary");
        endpoint.Should().Contain("staging.validation_issues");
        endpoint.Should().Contain("Uri.UnescapeDataString(oemNo1)");
        endpoint.Should().Contain("catalog.oem_products");
        endpoint.Should().Contain("o.override_values->>'productName1'");
        endpoint.Should().Contain("o.override_values->>'productName1' IS NOT NULL");
        endpoint.Should().Contain("LEFT JOIN catalog.oem_product_overrides o");
        endpoint.Should().Contain("COALESCE(o.override_values->>'{overrideKey}'");
        endpoint.Should().Contain("WITH filtered AS");
        endpoint.Should().NotContain("INSERT INTO catalog");
        endpoint.Should().NotContain("UPDATE catalog");
        endpoint.Should().NotContain("DELETE FROM catalog");
        registration.Should().Contain("app.MapAdminOemCatalogEndpoints()");
    }

    [Fact]
    public void ProductManagement_ItemFieldsKeepContractOrderAndOemNo1FromDisplayColumn()
    {
        var endpoint = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "AdminOemCatalogEndpoints.cs"));
        var route = endpoint.Substring(endpoint.IndexOf("MapGet(\"/product-management\"", StringComparison.Ordinal));
        route = route[..route.IndexOf("MapGet(\"/quality/conflicts\"", StringComparison.Ordinal)];

        // OEM NO 1 必须直接取 catalog.oem_products 的展示列；
        // OEM NO 3 来自交叉号聚合，二者不能互相回填（历史缺陷：NO 3 冒填 NO 1）。
        route.Should().Contain("SELECT p.id, p.oem_no_1_display,");
        route.Should().Contain("p.oem_no_1_display,");
        route.Should().NotContain("oem_no_1_display = (SELECT");
        route.Should().NotContain("p.oem_no_1_display = (SELECT");
        // MR.1 当前批次无有效映射，必须保持空值，不能从旧 products 表回填。
        route.Should().Contain("mr1 = (string?)null");
        route.Should().NotContain("catalog.oem_mr1_mappings");
        route.Should().Contain("media_model");
        route.Should().Contain("isCatalog = true");

        // 返回字段顺序即前端列顺序契约（OEM Brand → OEM NO 1 → MR.1 → OEM NO 3 → 名称 → 类型 → 尺寸 → 螺纹 → 介质）。
        var fieldOrder = new[]
        {
            "id = reader.GetInt64(0), oemNoDisplay = reader.GetString(1)",
            "oemBrand = reader.IsDBNull(2)",
            "oemNo3 = reader.IsDBNull(3)",
            "productName1 = reader.IsDBNull(4)",
            "type = reader.IsDBNull(5)",
            "mr1 = (string?)null, oem2 = (string?)null",
            "d1Mm = ReadDecimal(reader, 6)",
            "d2Mm = ReadDecimal(reader, 7)",
            "d3Mm = ReadDecimal(reader, 8)",
            "d4Mm = ReadDecimal(reader, 9)",
            "h1Mm = ReadDecimal(reader, 10)",
            "h2Mm = ReadDecimal(reader, 11)",
            "h3Mm = ReadDecimal(reader, 12)",
            "h4Mm = ReadDecimal(reader, 13)",
            "d7Thread = reader.IsDBNull(14)",
            "d8Thread = reader.IsDBNull(15)",
            "media = reader.IsDBNull(16)",
            "mediaModel = reader.IsDBNull(17)",
            "updatedAt = reader.GetDateTime(18), isCatalog = true"
        };
        var lastIndex = -1;
        foreach (var field in fieldOrder)
        {
            var current = route.IndexOf(field, StringComparison.Ordinal);
            current.Should().BeGreaterThan(lastIndex, $"{field} 应按契约顺序返回");
            lastIndex = current;
        }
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
