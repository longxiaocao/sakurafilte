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
