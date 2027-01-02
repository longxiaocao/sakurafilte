using FluentAssertions;
using SakuraFilter.Api.Endpoints;
using SakuraFilter.Core.DTOs;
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
        endpoint.Should().Contain("mr1 = reader.IsDBNull(20) ? null : reader.GetString(20)");
        var managementRoute = endpoint.Substring(endpoint.IndexOf("MapGet(\"/product-management\"", StringComparison.Ordinal));
        managementRoute = managementRoute[..managementRoute.IndexOf("MapPost(\"/batch-lookup\"", StringComparison.Ordinal)];
        managementRoute.Should().Contain("BuildProductManagementItemsSql");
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
            managementRoute.Should().Contain($"catalog.spec_number(e.effective_spec_payload, '{field}') BETWEEN @{field} - @tolerance AND @{field} + @tolerance");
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
        // 快捷添加（POST /products）会写入 catalog；只读查询路由本身不得包含写语句。
        endpoint.Should().Contain("MapPost(\"/products\"");
        endpoint.Should().Contain("CreateManualCatalogProductAsync");
        managementRoute.Should().NotContain("INSERT INTO catalog");
        detailRoute.Should().NotContain("INSERT INTO catalog");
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
        // 对比页 MR.1 / OEM 2 列必须来自目录真实来源（映射表 / 覆盖值），不返回恒 null
        endpoint.Should().Contain("(SELECT m.mr1 FROM catalog.oem_mr1_mappings m");
        endpoint.Should().Contain("o.override_values->>'oem2'");
        // 对比页主图行：与公开对比同口径返回 images（slot=1 为主线图），无图返回空数组
        endpoint.Should().Contain("'imageUrl', '/api/public/images/' || i.image_key");
        endpoint.Should().Contain("FROM catalog.oem_product_images i WHERE i.oem_product_id = p.id), '[]'::jsonb)");
        endpoint.Should().Contain("images = ReadJson(reader, 22)");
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
        route = route[..route.IndexOf("MapPost(\"/batch-lookup\"", StringComparison.Ordinal)];
        var itemsSqlBuilder = endpoint.Substring(endpoint.IndexOf("private static string BuildProductManagementItemsSql", StringComparison.Ordinal));
        itemsSqlBuilder = itemsSqlBuilder[..itemsSqlBuilder.IndexOf("private static void AddSearchParameter", StringComparison.Ordinal)];

        // OEM NO 1 必须直接取 catalog.oem_products 的展示列；
        // OEM NO 3 来自交叉号聚合，二者不能互相回填（历史缺陷：NO 3 冒填 NO 1）。
        itemsSqlBuilder.Should().Contain("SELECT page.id, page.oem_no_1_display,");
        itemsSqlBuilder.Should().NotContain("oem_no_1_display = (SELECT");
        // MR.1 与 OEM 2 必须读目录层真实来源：MR.1 取生效映射、OEM 2 取覆盖值，不从旧 products 表回填。
        route.Should().Contain("mr1 = reader.IsDBNull(20) ? null : reader.GetString(20)");
        route.Should().Contain("oem2 = reader.IsDBNull(21) ? null : reader.GetString(21)");
        route.Should().NotContain("mr1 = (string?)null");
        itemsSqlBuilder.Should().Contain("(SELECT m.mr1 FROM catalog.oem_mr1_mappings m");
        itemsSqlBuilder.Should().Contain("(SELECT o.override_values->>'oem2' FROM catalog.oem_product_overrides o");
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
            "mr1 = reader.IsDBNull(20) ? null : reader.GetString(20)",
            "oem2 = reader.IsDBNull(21) ? null : reader.GetString(21)",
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
            "updatedAt = reader.GetDateTime(18), isCatalog = true",
            "oemRefs = ReadJson(reader, 19)"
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
    public void ProductManagement_UsesSingleValuePlusToleranceSizeModel()
    {
        var endpoint = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "AdminOemCatalogEndpoints.cs"));
        var route = endpoint.Substring(endpoint.IndexOf("MapGet(\"/product-management\"", StringComparison.Ordinal));
        route = route[..route.IndexOf("MapPost(\"/batch-lookup\"", StringComparison.Ordinal)];

        // 客户统一为「单值 ± 容差」模型，不再有 MIN/MAX 区分与 min>max 校验。
        route.Should().NotContain("SIZE_RANGE_INVALID");
        route.Should().NotContain("IsInvalidSizeRange");
        route.Should().NotContain("_min");
        route.Should().NotContain("_max");
        foreach (var field in new[] { "d1", "d4", "h1", "h4" })
            route.Should().Contain($"(@{field} IS NULL OR catalog.spec_number(e.effective_spec_payload, '{field}') BETWEEN @{field} - @tolerance AND @{field} + @tolerance)");
        // 容差仅接受 1/5/10，其余回退 5，避免异常容差放大查询范围。
        route.Should().Contain("sizeTolerance is 1 or 5 or 10 ? sizeTolerance.Value : 5");
    }

    [Fact]
    public void ProductManagement_ConvergesOemRefsToSearchQueryWithPairedBrandAndNo3()
    {
        var endpoint = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "AdminOemCatalogEndpoints.cs"));
        var builder = endpoint.Substring(endpoint.IndexOf("private static string BuildProductManagementItemsSql", StringComparison.Ordinal));
        builder = builder[..builder.IndexOf("private static void AddSearchParameter", StringComparison.Ordinal)];

        // 客户输入一个 OEM 号时，OEM Brand / OEM NO 3 只聚合与本次搜索词命中的交叉引用，
        // 且以 oemRefs 成对返回「品牌↔号码」，避免摊开全部别名并造成两列错位。
        builder.Should().Contain("jsonb_build_object('oemBrand', x.oem_brand, 'oemNo3', x.oem_no_3)");
        builder.Should().Contain("regexp_replace(lower(x.oem_no_3), '[^[:alnum:]]', '', 'g') LIKE '%' || @query || '%'");
        builder.Split("AND (@query IS NULL OR regexp_replace(lower(x.oem_no_3)").Length.Should().Be(3,
            "oemBrand、oemNo3 两处子查询按搜索词收敛；oemRefs 单独处理回退");
        // 搜索词命中产品 OEM NO.1/产品名但无任何 xref.oem_no_3 命中时，回退为全部配对，避免品牌/号码显示为 —
        builder.Should().Contain("OR NOT EXISTS (");
        builder.Should().Contain("qm.oem_product_id = page.id");
    }

    [Fact]
    public void BatchLookup_ExpandsAllPairsInPasteOrderAndNeverTouchesPublicBenchTarget()
    {
        var endpoint = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "AdminOemCatalogEndpoints.cs"));
        var block = endpoint.Substring(endpoint.IndexOf("MapPost(\"/batch-lookup\"", StringComparison.Ordinal));
        block = block[..block.IndexOf("MapPost(\"/products/compare\"", StringComparison.Ordinal)];

        // 后台专用逐行明细端点：按粘贴顺序展开每个 OEM 命中的全部「品牌↔号码」配对
        block.Should().Contain("MapPost(\"/batch-lookup\"");
        block.Should().Contain("WithName(\"AdminOemCatalogBatchLookup\")");
        block.Should().Contain("unnest(@oems::text[]) WITH ORDINALITY");
        block.Should().Contain("ORDER BY ord, fuzzy, rn");
        // 精确命中 xref.oem_no_3 与产品 OEM NO.1 两段，模糊仅对精确无命中兜底
        block.Should().Contain("regexp_replace(lower(x.oem_no_3), '[^[:alnum:]]', '', 'g') = i.norm");
        block.Should().Contain("regexp_replace(lower(p.oem_no_1_display), '[^[:alnum:]]', '', 'g') = i.norm");
        block.Should().Contain("LIKE '%' || i.norm || '%'");
        block.Should().Contain("NOT EXISTS (SELECT 1 FROM exact e WHERE e.ord = i.ord)");
        block.Should().Contain("length(i.norm) >= 3");
        block.Should().Contain("WHERE rn <= 30");
        // 配对总数随行返回：前端据此提示「仅展示前 30 条」并提供完整查看入口
        block.Should().Contain("COUNT(*) OVER (PARTITION BY ord) AS total_pairs");
        block.Should().Contain("c.total_pairs");
        block.Should().Contain("TotalPairs: reader.GetInt32(22)");
        // 大批量效率：先定位命中配对再计算 LATERAL 覆盖合并，避免全表物化 prod CTE
        block.Should().Contain("top_cand AS MATERIALIZED");
        block.Should().Contain("SELECT DISTINCT product_id AS id FROM top_cand");
        // 客户要求不去重、严格保序；重复仅在结果行标记 Duplicate=true 由前端标红
        block.Should().NotContain(".Distinct()");
        block.Should().Contain("Duplicate = duplicate");
        block.Should().Contain("total = oems.Count");
        // 未命中补一行空明细供「快捷添加」，FirstOfOrder 供续行标记
        block.Should().Contain("FirstOfOrder = k == 0");
        block.Should().Contain("FirstOfOrder: true");
        block.Should().Contain("Hit: false, Duplicate: duplicate, IsCatalog: false");
        // 完整规格字段与 product-management 同源
        block.Should().Contain("catalog.spec_number(pr.effective_spec_payload");
        block.Should().Contain("pr.effective_spec_payload->>'media_model'");
        block.Should().Contain("catalog.oem_mr1_mappings");
        // 只读端点，绝不含任何删除产品语句
        block.Should().NotContain("DELETE FROM");
        block.Should().NotContain("IsDiscontinued");

        // Perf 门禁压测靶子 /api/public/search/batch-oem 保持不动
        var publicCtrl = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Controllers", "PublicSearchController.cs"));
        publicCtrl.Should().Contain("[HttpPost(\"batch-oem\")]");
        publicCtrl.Should().Contain("xref+display+oem2 三段");
    }

    [Theory]
    [InlineData("0H56617", "OEM-2", "MR00001", "0H56617")]
    [InlineData(null, "OEM-2", "MR00001", "OEM-2")]
    [InlineData(null, "", "MR00001", "MR00001")]
    [InlineData(null, "  ", " mr00001 ", "MR00001")]
    [InlineData(null, "OEM-2", null, "OEM-2")]
    [InlineData("  0H56617  ", null, null, "0H56617")]
    // 覆盖: 本次迭代「OEM 2 与 MR.1 均非必填；两者皆空时用有效交叉引用 OEM NO.3 作目录锚点」
    public void ManualCatalogAnchor_PrefersOem2Mr1ThenXrefNo3(string? oemNo1, string? oem2, string? mr1, string expected)
    {
        var form = new ProductFormDto { OemNo1 = oemNo1, Oem2 = oem2 ?? "", Mr1 = mr1 };

        AdminOemCatalogEndpoints.ResolveManualCatalogAnchor(form).Should().Be(expected);
    }

    [Fact]
    public void ManualCatalogAnchor_FallsBackToFirstValidCrossReferenceNo3()
    {
        // 覆盖: OEM 2 与 MR.1 全空时，不得伪造内部编号，直接取客户 Excel 的 Oem NO.3 列作锚点
        var form = new ProductFormDto
        {
            CrossReferences =
            [
                new XrefInput(null, "", "SKIP-NO-BRAND", null, 0, null, true),
                new XrefInput(null, "BALDWIN", "PT 23276 MPG", null, 0, null, true),
                new XrefInput(null, "DONALDSON", "P 17-3464", null, 0, null, true)
            ]
        };

        AdminOemCatalogEndpoints.ResolveManualCatalogAnchor(form).Should().Be("PT 23276 MPG");
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("", "   ", "\t")]
    // 覆盖: 无任何真实编号（含无有效交叉引用）时拒绝，避免 catalog.oem_key 非空唯一约束被违反
    public void ManualCatalogAnchor_RejectsWhenAllIdentifiersBlank(string? oemNo1, string? oem2, string? mr1)
    {
        var form = new ProductFormDto
        {
            OemNo1 = oemNo1,
            Oem2 = oem2 ?? "",
            Mr1 = mr1,
            CrossReferences = [new XrefInput(null, "BALDWIN", "", null, 0, null, true)]
        };

        Action act = () => AdminOemCatalogEndpoints.ResolveManualCatalogAnchor(form);
        act.Should().Throw<ArgumentException>().WithMessage("请至少填写 OEM 2、MR.1 或一条交叉引用 OEM NO.3");
    }

    [Theory]
    [InlineData("PT 23276 MPG", "PT23276MPG")]
    [InlineData("PT23276MPG", "PT23276MPG")]
    [InlineData("pt-23276/mpg", "PT23276MPG")]
    [InlineData("CR60/03", "CR6003")]
    [InlineData("CR6003", "CR6003")]
    [InlineData("  0h56617 ", "0H56617")]
    // 覆盖: 手工建档紧凑键与 batch-lookup 归一化口径一致，分隔符变体不会建出同号双产品
    public void CompactCatalogKey_MatchesBatchLookupNormalization(string raw, string expected)
    {
        AdminOemCatalogEndpoints.CompactCatalogKey(raw).Should().Be(expected);
    }

    [Fact]
    public void ManualCatalogAnchor_RejectsXrefNo3WhenBrandBlank()
    {
        // 覆盖: 交叉引用品牌为空时该行不是有效数据，不得被当作目录锚点
        var form = new ProductFormDto
        {
            CrossReferences = [new XrefInput(null, "", "PT 23276 MPG", null, 0, null, true)]
        };

        Action act = () => AdminOemCatalogEndpoints.ResolveManualCatalogAnchor(form);
        act.Should().Throw<ArgumentException>().WithMessage("请至少填写 OEM 2、MR.1 或一条交叉引用 OEM NO.3");
    }

    [Theory]
    [InlineData("PT 23276 MPG", "PT23276MPG")]
    [InlineData("pt-23276/mpg", "PT-23276/MPG")]
    [InlineData("CR60/03", "CR60/03")]
    [InlineData("ZZ-RECOST-01", "ZZ-RECOST-01")]
    [InlineData("  0h56617 ", "0H56617")]
    // 覆盖: 落库键必须与数据库 catalog.normalize_oem_no1 同口径（仅去空白、保留符号），
    //   否则含 - / . 的锚点建档后编辑抽屉保存覆盖、图片上传/删除、分页查询都会按 display 查不到行
    public void CatalogKeyOf_MatchesDatabaseNormalizeOemNo1(string raw, string expected)
    {
        AdminOemCatalogEndpoints.CatalogKeyOf(raw).Should().Be(expected);
    }

    [Fact]
    public void ManualCatalogCreate_StoresCatalogKeyAndDetectsConflictsWithCompactKey()
    {
        // 覆盖: 回归守卫——存储键用 CatalogKeyOf，查重/重叠检测用 CompactCatalogKey，legacy display 保留原始大小写
        var source = File.ReadAllText(FindRepoFile(
            "backend", "src", "SakuraFilter.Api", "Endpoints", "AdminOemCatalogEndpoints.cs"));
        source.Should().Contain("var catalogKey = CatalogKeyOf(display);");
        source.Should().Contain("var compactKey = CompactCatalogKey(display);");
        source.Should().Contain("insertProduct.Parameters.AddWithValue(\"norm\", catalogKey)");
        source.Should().Contain("mr1Cmd.Parameters.AddWithValue(\"norm\", catalogKey)");
        source.Should().Contain("var legacyNormalized = catalogKey;");
        source.Should().Contain("var legacyDisplay = rawAnchor!;");
        // ADR #103: 客户 MR.1 未定义，legacy mr_1 恒 NULL，不得把 OEM 锚点写进该列
        source.Should().Contain("string? legacyMr1 = null;");
        source.Should().Contain("AddNullable(insertLegacy, \"mr1\", NpgsqlDbType.Varchar, legacyMr1);");
        // 建档时 OEM 2 同步写入 override，编辑抽屉/详情按 override_values.oem2 回填
        source.Should().Contain("overrideValues[\"oem2\"] = form.Oem2.Trim();");
        // 产品管理列表两列读真实来源：MR.1 取生效映射，OEM 2 取目录覆盖值
        source.Should().Contain("(SELECT m.mr1 FROM catalog.oem_mr1_mappings m");
        source.Should().Contain("(SELECT o.override_values->>'oem2' FROM catalog.oem_product_overrides o");
        // 长度校验必须同时覆盖原始锚点（legacy varchar(50)），不能只校验折叠后的 display
        source.Should().Contain("CheckMaxLength(\"OEM NO 1\", rawAnchor, 50);");
        // 显式 null 集合不得触发 NRE 500
        source.Should().Contain("form.CrossReferences ?? new List<XrefInput>()");
        source.Should().Contain("existsCmd.Parameters.AddWithValue(\"compact\", compactKey)");
        source.Should().Contain("legacyExistsCmd.Parameters.AddWithValue(\"compact\", compactKey)");
        source.Should().Contain("xrefOwnerCmd.Parameters.AddWithValue(\"compact\", compactKey)");
    }

    [Fact]
    public void ManualCatalogAnchorRaw_ToleratesNullCrossReferenceList()
    {
        // 覆盖: JSON 显式传 null 数组时锚点解析不得 NRE（返回 null 由调用方转 400）
        var form = new ProductFormDto { OemNo1 = "  manual-abc123  ", CrossReferences = null! };
        AdminOemCatalogEndpoints.ResolveManualCatalogAnchorRaw(form).Should().Be("manual-abc123");

        var empty = new ProductFormDto { CrossReferences = null! };
        AdminOemCatalogEndpoints.ResolveManualCatalogAnchorRaw(empty).Should().BeNull();
    }

    [Fact]
    public void ManualCatalogAnchorRaw_PreservesInputCasingForLegacyDisplay()
    {
        // 覆盖: 集成契约——legacy products.oem_no_display 保留管理员输入的原始大小写（仅 trim），
        //   catalog.oem_no_1_display 才统一大写；否则按原始大小写查询 legacy 行会落空
        var form = new ProductFormDto { OemNo1 = "manual-abc123" };

        AdminOemCatalogEndpoints.ResolveManualCatalogAnchorRaw(form).Should().Be("manual-abc123");
        AdminOemCatalogEndpoints.ResolveManualCatalogAnchor(form).Should().Be("MANUAL-ABC123");
        AdminOemCatalogEndpoints.ResolveManualCatalogAnchorRaw(new ProductFormDto { Oem2 = "  oem-2  " })
            .Should().Be("oem-2");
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
