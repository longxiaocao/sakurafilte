using FluentAssertions;
using SakuraFilter.Api.Endpoints;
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
        var detailRoute = endpoint.Substring(endpoint.IndexOf("MapGet(\"/products/{**oemNo1}\"", StringComparison.Ordinal));
        detailRoute = detailRoute[..detailRoute.IndexOf("MapGet(\"/products/xrefs/{**oemNo1}\"", StringComparison.Ordinal)];
        detailRoute.Should().Contain("SELECT oem_key FROM catalog.oem_products WHERE oem_key = catalog.normalize_oem_no1(@oem_no_1)");
        detailRoute.Should().Contain("regexp_replace(upper(oem_key), '[^[:alnum:]]', '', 'g') = @compact_key");
        detailRoute.Should().Contain("OEM_CATALOG_OEM_ALIAS_AMBIGUOUS");
        detailRoute.Should().Contain("WHERE p.oem_key = @oem_no_1");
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
    public void EndpointModule_ProvidesCatalogBatchCompareRouteUsingOemNo1()
    {
        var endpoint = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "AdminOemCatalogEndpoints.cs"));

        endpoint.Should().Contain("MapPost(\"/products/compare\"");
        endpoint.Should().Contain("IReadOnlyList<string> OemNo1");
        endpoint.Should().Contain("requested.Length > 6");
        endpoint.Should().Contain("catalog.normalize_oem_no1");
        endpoint.Should().Contain("catalog.oem_products");
        endpoint.Should().Contain("catalog.oem_cross_references");
        endpoint.Should().Contain("catalog.oem_machine_applications");
        endpoint.Should().Contain("NormalizeCatalogOemKey(value)");
        var keyNormalizer = endpoint.Substring(endpoint.IndexOf("private static string? NormalizeCatalogOemKey", StringComparison.Ordinal));
        keyNormalizer = keyNormalizer[..keyNormalizer.IndexOf("private static void AddManagementFilters", StringComparison.Ordinal)];
        keyNormalizer.Should().Contain("char.IsLetterOrDigit", "批量对比输入应忽略空格、连字符等常见分隔符");
        endpoint.Should().NotContain("AdminProductService");
    }

    [Fact]
    public void ProductManagement_ItemFieldsKeepContractOrderAndOemNo1FromDisplayColumn()
    {
        var endpoint = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "AdminOemCatalogEndpoints.cs"));
        var route = endpoint.Substring(endpoint.IndexOf("MapGet(\"/product-management\"", StringComparison.Ordinal));
        route = route[..route.IndexOf("MapGet(\"/quality/conflicts\"", StringComparison.Ordinal)];
        var itemsSqlBuilder = endpoint.Substring(endpoint.IndexOf("private static string BuildProductManagementItemsSql", StringComparison.Ordinal));
        itemsSqlBuilder = itemsSqlBuilder[..itemsSqlBuilder.IndexOf("private static void AddSearchParameter", StringComparison.Ordinal)];

        // OEM NO 1 必须直接取 catalog.oem_products 的展示列；
        // OEM NO 3 来自交叉号聚合，二者不能互相回填（历史缺陷：NO 3 冒填 NO 1）。
        itemsSqlBuilder.Should().Contain("SELECT page.id, page.oem_no_1_display,");
        itemsSqlBuilder.Should().NotContain("oem_no_1_display = (SELECT");
        // MR.1 当前批次无有效映射，必须保持空值，不能从旧 products 表回填。
        route.Should().Contain("mr1 = (string?)null");
        route.Should().NotContain("catalog.oem_mr1_mappings");
        itemsSqlBuilder.Should().Contain("page.effective_spec_payload->>'media_model'");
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

    [Fact]
    public void ProductManagement_UnfilteredItemsUseKeyPageBeforeJsonMerge()
    {
        var endpoint = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "AdminOemCatalogEndpoints.cs"));

        endpoint.Should().Contain("var itemsSql = hasManagementFilters");
        endpoint.Should().Contain("BuildProductManagementItemsSqlFastPath()");
        var fastPath = endpoint.Substring(endpoint.IndexOf("private static string BuildProductManagementItemsSqlFastPath", StringComparison.Ordinal));
        fastPath.Should().Contain("SELECT id, oem_no_1_display, oem_no_1_normalized");
        fastPath.Should().Contain("ORDER BY oem_no_1_normalized");
        fastPath.Should().Contain("LIMIT @limit OFFSET @offset");
        fastPath.IndexOf("LIMIT @limit OFFSET @offset", StringComparison.Ordinal)
            .Should().BeLessThan(fastPath.IndexOf("string_agg", StringComparison.Ordinal));
    }

    [Fact]
    public void ProductManagementTypeahead_PrioritizesNormalizedPrefixMatchesBeforeOtherContainsMatches()
    {
        var endpoint = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "AdminOemCatalogEndpoints.cs"));
        var typeaheadRoute = endpoint.Substring(endpoint.IndexOf("MapGet(\"/product-management/typeahead\"", StringComparison.Ordinal));
        typeaheadRoute = typeaheadRoute[..typeaheadRoute.IndexOf("MapGet(\"/product-management\"", StringComparison.Ordinal)];

        // q=LIN 时，LINDE 必须排在仅包含 LIN 的候选之前，避免 LIMIT 20 将前缀候选截断。
        endpoint.Split("LIKE @query || '%' THEN 0 ELSE 1 END", StringSplitOptions.None).Length.Should().Be(8,
            "5 个直写字段和 2 个共享 SQL 生成函数都必须以规范化前缀优先排序");
        endpoint.Split("AS prefix_rank", StringSplitOptions.None).Length.Should().Be(8,
            "PostgreSQL 的 DISTINCT 查询必须投影排序表达式，避免联想接口在运行时返回 500");
        typeaheadRoute.Should().Contain("END AS prefix_rank");
        typeaheadRoute.Should().Contain("ORDER BY prefix_rank");
        typeaheadRoute.Should().Contain("ManagementTypeaheadSql");
        typeaheadRoute.Should().Contain("ManagementSpecTypeaheadSql");
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData(10d, null, false)]
    [InlineData(null, 10d, false)]
    [InlineData(10d, 10d, false)]
    [InlineData(10d, 5d, true)]
    public void SizeRange_IsInvalidOnlyWhenMinExceedsMax(double? min, double? max, bool expected)
    {
        // 覆盖: AC-6 尺寸范围最小值大于最大值时返回可读错误，单边范围照常放行
        AdminOemCatalogEndpoints.IsInvalidSizeRange((decimal?)min, (decimal?)max).Should().Be(expected);
    }

    [Theory]
    [InlineData("A/B 100%", "ab100")]
    [InlineData("  %_/ - ", null)]
    [InlineData("", null)]
    [InlineData("OEM NO 1", "oemno1")]
    public void ManagementSearch_NormalizesToLettersAndDigitsOnly(string? raw, string? expected)
    {
        // 覆盖: AC-5 特殊字符输入不得进入 LIKE 模式，仅保留字母数字
        AdminOemCatalogEndpoints.NormalizeManagementSearch(raw).Should().Be(expected);
    }

    [Fact]
    public void ProductManagement_RejectsInvertedSizeRangeBeforeQuerying()
    {
        var endpoint = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "AdminOemCatalogEndpoints.cs"));
        var route = endpoint.Substring(endpoint.IndexOf("MapGet(\"/product-management\"", StringComparison.Ordinal));
        route = route[..route.IndexOf("MapGet(\"/quality/conflicts\"", StringComparison.Ordinal)];

        route.Should().Contain("SIZE_RANGE_INVALID");
        route.Should().Contain("IsInvalidSizeRange(d1Min, d1Max)");
        route.Should().Contain("IsInvalidSizeRange(h4Min, h4Max)");
    }

    [Fact]
    public void ProductManagement_SizeRangeSqlHandlesOneSidedNullAndTolerance()
    {
        var endpoint = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "AdminOemCatalogEndpoints.cs"));
        var route = endpoint.Substring(endpoint.IndexOf("MapGet(\"/product-management\"", StringComparison.Ordinal));
        route = route[..route.IndexOf("MapGet(\"/quality/conflicts\"", StringComparison.Ordinal)];

        // 覆盖: AC-6 最小值/最大值/仅一侧/空值语义
        // 仅一侧有值时另一侧条件必须为 NULL 短路，缺失尺寸的记录不参与范围过滤。
        route.Should().Contain("(@d1_min IS NULL OR catalog.spec_number(e.effective_spec_payload, 'd1') >= @d1_min - @tolerance)");
        route.Should().Contain("(@d1_max IS NULL OR catalog.spec_number(e.effective_spec_payload, 'd1') <= @d1_max + @tolerance)");
        route.Should().Contain("(@h4_min IS NULL OR catalog.spec_number(e.effective_spec_payload, 'h4') >= @h4_min - @tolerance)");
        route.Should().Contain("(@h4_max IS NULL OR catalog.spec_number(e.effective_spec_payload, 'h4') <= @h4_max + @tolerance)");
        // 容差仅接受 1/5/10，其余回退 5，避免异常容差放大查询范围。
        route.Should().Contain("sizeTolerance is 1 or 5 or 10 ? sizeTolerance.Value : 5");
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
