using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using System.Text.Json;
using SakuraFilter.Api.Endpoints;
using Xunit;

namespace SakuraFilter.Api.Tests;

public sealed class PublicOemCatalogEndpointsContractTests
{
    [Theory]
    [InlineData("/api/public/oem-catalog/compare", "search")]
    [InlineData("/api/public/oem-catalog/typeahead", "search")]
    [InlineData("/api/public/oem-catalog/products/{**oemNo1}", "public")]
    [InlineData("/api/public/oem-catalog/applications/{**oemNo1}", "public")]
    public async Task PublicCatalogReadEndpointsUseExpectedRateLimitPolicy(string routePattern, string expectedPolicy)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(NpgsqlDataSource.Create("Host=localhost;Database=contract_test;Username=contract_test;Password=contract_test"));
        await using var app = builder.Build();
        app.MapPublicOemCatalogEndpoints();

        var endpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(dataSource => dataSource.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(route => route.RoutePattern.RawText == routePattern);

        var rateLimit = endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>();
        rateLimit.Should().NotBeNull("anonymous catalog lookups must be rate limited");
        rateLimit!.PolicyName.Should().Be(expectedPolicy);
    }

    [Fact]
    public async Task PublicCatalogSearchUsesSearchRateLimitPolicy()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(NpgsqlDataSource.Create("Host=localhost;Database=contract_test;Username=contract_test;Password=contract_test"));
        await using var app = builder.Build();
        app.MapPublicOemCatalogEndpoints();

        var endpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(dataSource => dataSource.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(route => route.RoutePattern.RawText == "/api/public/oem-catalog/search");

        var rateLimit = endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>();
        rateLimit.Should().NotBeNull("the public catalog search must be protected by the shared search rate limit");
        rateLimit!.PolicyName.Should().Be("search");
    }

    // 🔧 fix(2026-12-31 前端门面走查): 公开对比页的 MR.1 / OEM 2 曾写死 null，客户在对比页永远看到「—」。
    //   现在必须从 active MR.1 映射与人工覆盖读真实值，尺寸按 catalog.spec_number 同口径解析（"99.0 mm" → 99.0）。
    [Fact]
    public void PublicCatalogCompareUsesOemNo1AndRealMr1Oem2()
    {
        var source = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "PublicOemCatalogEndpoints.cs"));

        source.Should().Contain("/api/public/oem-catalog");
        source.Should().Contain("catalog.oem_products");
        source.Should().Contain("oemNo1Display");
        source.Should().Contain("(SELECT m.mr1 FROM catalog.oem_mr1_mappings m");
        source.Should().Contain("NULLIF(btrim(o.override_values->>'oem2'), '')");
        source.Should().NotContain("mr1 = (string?)null");
        source.Should().NotContain("oem2 = (string?)null");
        source.Should().Contain("SpecNumberAny(specs, \"d1\")");
    }

    // 🔧 fix(2027-01-01): 公开对比浮层展示的规格字段与详情页同源；此前对比端点未返回
    //   旁通/耐压/温度/包装等字段，且前端映射漏 oem2 → 浮层永远显示「—」。
    [Fact]
    public void PublicCatalogCompareReturnsSameSpecFieldsAsDetail()
    {
        var source = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "PublicOemCatalogEndpoints.cs"));

        static int CountOf(string text, string value)
            => System.Text.RegularExpressions.Regex.Matches(text, System.Text.RegularExpressions.Regex.Escape(value)).Count;

        CountOf(source, "SpecNumberAny(specs, \"collapse_pressure_bar\", \"δ_collapse_pressure\")").Should().BeGreaterOrEqualTo(2);
        CountOf(source, "SpecTextAny(specs, \"temp_range\", \"temperature_range\")").Should().BeGreaterOrEqualTo(2);
        CountOf(source, "SpecNumberAny(specs, \"bypass_valve_lr\", \"bypass_valve_setting_lr\")").Should().BeGreaterOrEqualTo(2);
        CountOf(source, "SpecIntAny(specs, \"no_check_valves\")").Should().BeGreaterOrEqualTo(2);
        CountOf(source, "SpecNumberAny(specs, \"volume_per_carton_m3\")").Should().BeGreaterOrEqualTo(2);
        CountOf(source, "SpecNumberAny(specs, \"weight_kgs\")").Should().BeGreaterOrEqualTo(2);
        source.Should().Contain("productName2 = reader.IsDBNull(11)");
        source.Should().Contain("remark = reader.IsDBNull(12)");
    }

    // 🔧 fix(2026-12-31): 公开详情页字段曾写死 null + 历史规格键名不识别 → 有数据却显示「—」。
    [Fact]
    public void PublicCatalogDetailReadsOverrideSpecAliasesAndRealOem2()
    {
        var source = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "PublicOemCatalogEndpoints.cs"));

        source.Should().Contain("o.override_values->>'oem2'");
        source.Should().Contain("COALESCE(o.override_values->>'remark', p.spec_payload->>'remark')");
        source.Should().Contain("SpecNumberAny(specs, \"collapse_pressure_bar\", \"δ_collapse_pressure\")");
        source.Should().Contain("SpecTextAny(specs, \"temp_range\", \"temperature_range\")");
        source.Should().Contain("SpecNumberAny(specs, \"bypass_valve_lr\", \"bypass_valve_setting_lr\")");
        source.Should().Contain("SpecIntAny(specs, \"no_check_valves\")");
        source.Should().NotContain("oem2 = (string?)null");
        source.Should().NotContain("collapsePressureBar = (decimal?)null");
        source.Should().NotContain("tempRange = (string?)null");
    }

    [Fact]
    public void PublicCatalogSearchBeyondLastPageSkipsDetailQuery()
    {
        // 2027-01-01 客户行程实测：带 page=99999 的搜索链接会让明细查询 OFFSET 数十万行，耗时 20s 并偶发 500。
        // 总数已知后必须在明细查询之前短路返回空页。
        var source = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "PublicOemCatalogEndpoints.cs"));
        var guardIndex = source.IndexOf("if (offset >= total)", StringComparison.Ordinal);
        var detailQueryIndex = source.IndexOf("WITH matched AS MATERIALIZED", StringComparison.Ordinal);

        guardIndex.Should().BeGreaterThan(-1, "搜索端点在返回明细前必须判断 offset 是否已越过 total");
        detailQueryIndex.Should().BeGreaterThan(guardIndex, "越界分页的短路判断必须位于明细查询 SQL 构造之前");
        source[guardIndex..detailQueryIndex].Should().Contain("hits = Array.Empty<object>()");
    }

    [Fact]
    public void PublicCatalogSearchRequestBindsD4AndH4SizeFilters()
    {
        var request = JsonSerializer.Deserialize<CatalogSearchRequest>("""
            { "d4": 45, "h4": 90 }
            """, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        var d4 = typeof(CatalogSearchRequest).GetProperty("D4");
        var h4 = typeof(CatalogSearchRequest).GetProperty("H4");
        d4.Should().NotBeNull("D4 must bind from a public search JSON request");
        h4.Should().NotBeNull("H4 must bind from a public search JSON request");
        d4!.GetValue(request).Should().Be(45m);
        h4!.GetValue(request).Should().Be(90m);

        var source = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "PublicOemCatalogEndpoints.cs"));
        source.Should().Contain("request.D4").And.Contain("request.H4")
            .And.Contain("AddWithValue(\"d4\"").And.Contain("AddWithValue(\"h4\"")
            .And.Contain("spec_number(e.specs, 'd4')").And.Contain("spec_number(e.specs, 'h4')");
    }

    [Fact]
    public void PublicCatalogSearchUsesManualProductNameOverrideForMatchingAndDisplay()
    {
        var source = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "PublicOemCatalogEndpoints.cs"));
        var predicateStart = source.IndexOf("var queryPredicate", StringComparison.Ordinal);
        var whereStart = source.IndexOf("var where", predicateStart, StringComparison.Ordinal);
        var queryPredicate = source[predicateStart..whereStart];
        var selectStart = source.IndexOf("var sql =", whereStart, StringComparison.Ordinal);
        var selectEnd = source.IndexOf("+ from", selectStart, StringComparison.Ordinal);
        var select = source[selectStart..selectEnd];

        queryPredicate.Should().Contain("catalog.oem_product_overrides manual_name")
            .And.Contain("manual_name.override_values->>'productName1'");
        select.Should().Contain("COALESCE(o.override_values->>'productName1', p.product_name_candidates->>0, '')");
    }

    /// <summary>
    /// 全局关键词 q 的候选集合必须「一张源表一个 UNION 分支」。
    ///
    /// WHY 需要契约测试 (2026-12-07 走查「点开页面比较慢」):
    ///   人工产品名覆盖 (oem_product_overrides) 的 EXISTS 曾被塞进 products 分支的 OR 里，
    ///   OR 中混入相关子查询后整条条件无法走 trigram → PG 退化为 oem_products 全表顺序扫描
    ///   (实测 48,733 行 × 4 次 regexp_replace = 214ms)。拆成独立 UNION 分支后同一查询 780ms → 325ms。
    ///   这个退化没有任何报错，只有"搜索变慢"这一条线索，因此在此拦住「再塞回 OR」的改动。
    /// </summary>
    [Fact]
    public void GlobalKeywordPredicate_KeepsOneUnionBranchPerSourceTable()
    {
        var source = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "PublicOemCatalogEndpoints.cs"));
        var predicateStart = source.IndexOf("var queryPredicate", StringComparison.Ordinal);
        var whereStart = source.IndexOf("var where", predicateStart, StringComparison.Ordinal);
        var queryPredicate = source[predicateStart..whereStart];

        // products 分支内不得出现 overrides 的 EXISTS (会拖垮 trigram)
        queryPredicate.Should().NotContain("OR EXISTS (SELECT 1 FROM catalog.oem_product_overrides");
        // 但覆盖名必须仍然参与匹配，只是作为独立分支
        queryPredicate.Should().Contain("SELECT manual_name.oem_product_id FROM catalog.oem_product_overrides manual_name");
        // 四张源表各一个分支
        foreach (var marker in new[]
                 {
                     "SELECT product.id FROM catalog.oem_products product",
                     "SELECT manual_name.oem_product_id FROM catalog.oem_product_overrides manual_name",
                     "SELECT x.oem_product_id FROM catalog.oem_cross_references x",
                     "SELECT a.oem_product_id FROM catalog.oem_machine_applications a"
                 })
        {
            queryPredicate.Should().Contain(marker);
        }
    }

    /// <summary>
    /// 机型品牌/型号过滤必须「字典反向驱动」，不能写回 apps 的相关 EXISTS。
    ///
    /// WHY: 写成 EXISTS(... a.oem_product_id=p.id ...) 时 PG 会改写成 semi join 并全量扫
    ///   apps 索引 (709,843 行) 再逐行 regexp 过滤 —— 实测 machineBrand=CAT 单条件 278~307ms，
    ///   点目录品牌 (category+brand+model) 叠加到 ~950ms。
    ///   改成「字典(104,331 行) 找命中 (brand, model) → apps(brand, model) 索引反查产品」后
    ///   同一查询 33ms。这个退化无报错、只是慢，因此在契约里拦住。
    /// </summary>
    [Fact]
    public void MachineBrandAndModelFilters_DriveFromDictionaryIndex()
    {
        var source = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "PublicOemCatalogEndpoints.cs"));
        var whereStart = source.IndexOf("var whereCore", StringComparison.Ordinal);
        var dimStart = source.IndexOf("var whereDim", whereStart, StringComparison.Ordinal);
        var whereCore = source[whereStart..dimStart];

        foreach (var column in new[] { "machine_brand", "machine_model" })
        {
            // 反向驱动: 字典命中列 + apps (brand, model) 等值 join
            whereCore.Should().Contain("SELECT a.oem_product_id FROM catalog.oem_machine_dictionary d");
            whereCore.Should().Contain("JOIN catalog.oem_machine_applications a ON a.machine_brand=d.machine_brand AND a.machine_model=d.machine_model");
            whereCore.Should().Contain($"regexp_replace(lower(d.{column})");
            // 旧写法 (触发 apps 全表扫描) 不得回归
            whereCore.Should().NotContain($"regexp_replace(lower(a.{column})");
            whereCore.Should().NotContain($"EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary d WHERE d.machine_brand=a.machine_brand AND d.machine_model=a.machine_model AND d.is_enabled) AND regexp_replace(lower(a.{column})");
        }

        // 字典里没有列的三个字段仍走 apps
        foreach (var column in new[] { "model_name", "engine_brand", "engine_type" })
        {
            whereCore.Should().Contain($"regexp_replace(lower(a.{column})");
        }
    }

    // 🔧 fix(2026-12-07 走查 P0): 回归拦网 —— SQL 对列做了 regexp_replace 去符号, 参数必须同步归一化。
    //   漏掉时表现为「含空格的品牌/型号点进去 0 结果」, 无任何报错, 极难发现
    //   (生产实测: JOHN DEERE 未归一化 0 条 / 归一化 916 条; 3,960 品牌中 653 个含空格)。
    [Theory]
    [InlineData("JOHN DEERE", "johndeere")]
    [InlineData("  New Holland  ", "newholland")]
    [InlineData("320-D", "320d")]
    [InlineData("CASE IH", "caseih")]
    [InlineData("10-300", "10300")]
    [InlineData("油 滤", "油滤")]
    public void NormalizeLoose_StripsNonAlphanumeric_LikeSqlColumnNormalization(string input, string expected)
    {
        PublicOemCatalogEndpoints.NormalizeLoose(input).Should().Be(expected);
    }

    [Fact]
    public void FuzzyFilterFields_AllUseNormalizeLoose()
    {
        // 这些字段在 SQL 里走 LIKE '%' || @param || '%', 参数必须去符号归一化
        var source = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "PublicOemCatalogEndpoints.cs"));
        foreach (var field in new[] { "Q", "OemBrand", "OemNo3", "MachineBrand", "MachineModel", "ModelName", "EngineBrand", "EngineType", "Type" })
        {
            source.Should().Contain($"NormalizeLoose(request.{field})",
                $"{field} 走 LIKE 匹配, 参数未归一化会导致含空格输入永远查不到");
        }
        // oemNo2 在 SQL 里恒为 NULL (不参与过滤), 不做要求
    }

    // 🔧 fix(2026-12-07 走查): 机型类型等值匹配必须大小写不敏感。
    // 🔧 fix(2026-12-14 P0): 列与参数归一化必须同口径。
    //   NormalizeText 去掉所有非字母数字并小写 ("Crawler tractor" -> "crawlertractor"),
    //   若列只 lower() 会保留空格 ("crawler tractor"), 等值比较恒 0 条 ——
    //   450 个机型类型里 294 个含空格全部点开无数据 (生产实测 crawler tractor 138 机型/212 产品)。
    //   修复: 对列也做 regexp_replace(lower(col),'[^[:alnum:]]','','g'),与参数口径对齐。
    [Fact]
    public void MachineNameFilter_NormalizesColumnAndParameter_Consistently()
    {
        var source = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "PublicOemCatalogEndpoints.cs"));

        // 参数端: NormalizeText (去符号 + 小写)
        source.Should().Contain("[\"machineName\"] = NormalizeText(request.MachineName)");
        // 列端: 去符号 + 小写, 与参数同口径
        source.Should().Contain("regexp_replace(lower(d.machine_name), '[^[:alnum:]]', '', 'g') = @machine_name");
        // 防回归: 不允许退回裸 lower() 等值 (含空格输入会恒 0 条)
        source.Should().NotContain("lower(d.machine_name) = @machine_name");
        source.Should().NotContain("d.machine_name=@machine_name");
    }

    private static string FindRepoFile(params string[] segments)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine([directory.FullName, .. segments]);
            if (File.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new FileNotFoundException($"无法定位仓库文件：{Path.Combine(segments)}");
    }
}
