using FluentAssertions;
using Xunit;

namespace SakuraFilter.Api.Tests;

/// <summary>
/// 迁移 060 契约: 未归类必须带"可枚举的缺失原因"与"可定位的源表行号"。
///
/// WHY 锁死这些: 060 落地前, 38 条 others 曾被归因为"源表混入了竞品编号"。该结论经
/// 三份源文件 + 生产库交叉验证后被推翻 —— 自引用交叉引用(443 条)与无 HIFI 品牌
/// (39,767 条)在正常数据里同样普遍, 都归得上类。真正的共性是**类型证据为零**。
/// 若这条错误结论回到注释/文案里, 下一次就会有人按错误判据去删数据, 因此本测试同时
/// 守住 "归因必须落在类型证据上"。
/// </summary>
public class ProductTypeEvidenceContractTests
{
    [Fact]
    public void Migration_AddsEnumConstrainedReasonColumn()
    {
        var sql = RepoText("backend", "migrations", "060_product_type_evidence.sql");

        sql.Should().Contain("ADD COLUMN IF NOT EXISTS unclassified_reason");
        // 取值白名单: 让"原因"保持可枚举, 不退化成一堆自由文本
        sql.Should().Contain("chk_oem_products_unclassified_reason");
        sql.Should().Contain("'name_missing'");
        sql.Should().Contain("'name_generic'");
    }

    [Fact]
    public void Migration_RefreshWritesAndClearsReason()
    {
        var sql = RepoText("backend", "migrations", "060_product_type_evidence.sql");

        // 归上类必须把 reason 清掉, 否则陈旧原因会永久残留
        sql.Should().Contain("CASE WHEN cat = 'others' THEN catalog.unclassified_reason_of(names) END");
        sql.Should().Contain("unclassified_reason   = f.reason");
        sql.Should().Contain("p.unclassified_reason   IS DISTINCT FROM f.reason");
        // 自检: 落库后 others 必须有原因、已归类必须没原因, 否则迁移直接失败
        sql.Should().Contain("未写入 unclassified_reason");
        sql.Should().Contain("残留 unclassified_reason");
    }

    [Fact]
    public void Migration_ExposesSourceRowForTraceability()
    {
        var sql = RepoText("backend", "migrations", "060_product_type_evidence.sql");

        // 源表行号是本迁移的核心可执行性: 补录方要能直接打开 Excel 定位到那一行
        sql.Should().Contain("unnest(c.source_row_nos)");
        sql.Should().Contain("AS source_row");
        sql.Should().Contain("CREATE VIEW catalog.unclassified_summary");
    }

    [Fact]
    public void Migration_KeepsThreeLevelFallbackIntact()
    {
        var sql = RepoText("backend", "migrations", "060_product_type_evidence.sql");

        // 060 只加"原因", 不得动派生链: others 短路修复与前缀阈值必须原样保留
        sql.Should().Contain("NULLIF(t.family, 'others')");
        sql.Should().Contain("dom_pct >= 90");
        sql.Should().Contain("sample >= 30");
    }

    [Fact]
    public void Service_ProjectsReasonAndSourceRow()
    {
        var svc = RepoText("backend", "src", "SakuraFilter.Api", "Services", "TypeDictService.cs");

        svc.Should().Contain("'UnclassifiedReason', unclassified_reason");
        svc.Should().Contain("'SourceRow', source_row");
        svc.Should().Contain("'Brands', brands");
        svc.Should().Contain("record UnclassifiedSummaryRow");
    }

    [Fact]
    public void Endpoints_ExportUnclassifiedListWithBom()
    {
        var endpoints = RepoText("backend", "src", "SakuraFilter.Api", "Endpoints", "DictionaryEndpoints.cs");

        endpoints.Should().Contain("/unclassified/export");
        // BOM 不能省: 中文表头在 Excel 里直接打开会乱码
        endpoints.Should().Contain("sb.Append('\\uFEFF')");
        endpoints.Should().Contain("OEM号,产品名,缺失原因");
        endpoints.Should().Contain("源表行号");
    }

    [Fact]
    public void Migration061_WiresRefreshIntoRuntime()
    {
        var sql = RepoText("backend", "migrations", "061_product_family_refresh_wiring.sql");

        // 后台覆盖的产品名必须参与派生: 改名是补录类型最快的手段
        sql.Should().Contain("o.override_values ->> 'productName1'");
        // 无越界状态 (others 必有原因 / 已归类必无原因) 的自检不能省
        sql.Should().Contain("缺 unclassified_reason");
    }

    [Fact]
    public void EtlPublish_TriggersFamilyRefresh()
    {
        // WHY: 061 之前派生函数只在迁移里被调用过, 新导入的产品会全部停在默认 'others'
        var publish = RepoText("backend", "src", "SakuraFilter.Etl", "Staging", "OemCatalogPublishService.cs");

        publish.Should().Contain("SELECT catalog.refresh_product_families();");
        // 顺序必须是"先发布、再派生", 否则派生看不到新数据
        publish.IndexOf("publish_oem_clean_batch").Should()
            .BeLessThan(publish.IndexOf("refresh_product_families"));
    }

    [Fact]
    public void Endpoints_ExposeManualRefresh()
    {
        var endpoints = RepoText("backend", "src", "SakuraFilter.Api", "Endpoints", "DictionaryEndpoints.cs");

        endpoints.Should().Contain("/refresh-families");
        // 写操作: 必须是 Operator, 不能开放给只读角色
        endpoints.Should().Contain("AdminRefreshProductFamilies\").RequireAuthorization(\"Operator\")");
        RepoText("backend", "src", "SakuraFilter.Api", "Services", "TypeDictService.cs")
            .Should().Contain("RefreshProductFamiliesAsync");
    }

    [Fact]
    public void Docs_DoNotClaimTheRefutedCompetitorNumberTheory()
    {
        // 回归守卫: 这条已被证据推翻的归因不得再出现在任何源码/文案里
        var files = new[]
        {
            new[] { "backend", "migrations", "060_product_type_evidence.sql" },
            new[] { "backend", "src", "SakuraFilter.Api", "Services", "TypeDictService.cs" },
            new[] { "frontend", "src", "views", "admin", "AdminTypesView.vue" },
        };

        foreach (var f in files)
        {
            var text = RepoText(f);
            text.Should().NotContain("多数为竞品自有编号被当成产品建档",
                $"{string.Join('/', f)} 仍残留已被推翻的归因");
        }
    }

    private static string RepoText(params string[] parts)
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            var candidate = Path.Combine(new[] { current.FullName }.Concat(parts).ToArray());
            if (File.Exists(candidate)) return File.ReadAllText(candidate);
            current = current.Parent;
        }

        throw new FileNotFoundException($"未找到仓库文件: {Path.Combine(parts)}");
    }
}
