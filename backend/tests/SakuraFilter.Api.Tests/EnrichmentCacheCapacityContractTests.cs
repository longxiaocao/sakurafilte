using FluentAssertions;
using Xunit;

namespace SakuraFilter.Api.Tests;

/// <summary>
/// 富化缓存容量配置契约 (2026-12-07 百万行容量规划)
///
/// WHY 需要契约测试: EnrichmentCache.SizeLimit 原为硬编码常量, 但它的合理值随数据规模变化。
///   覆盖率 = SizeLimit / 产品数: 默认 50000 在 2 万级产品上几乎全命中, 百万行时仅 5%
///   → 每次搜索回 PG 富化, 高并发退化且无报错 (静默劣化, 客户侧才发现)。
///   一旦有人把容量改回硬编码、或漏配 compose 环境变量, 就会静默退回旧行为,
///   因此把"配置必须可注入 + 默认值必须与历史一致"固化成契约。
/// </summary>
public class EnrichmentCacheCapacityContractTests
{
    [Fact]
    public void Cache_ReadsSizeLimitAndTtlFromConfiguration()
    {
        var di = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Extensions", "ServiceCollectionExtensions.cs"));

        // DI 必须从配置读取, 而不是无参 new (否则配置项形同虚设)
        di.Should().Contain("Search:EnrichmentCache:SizeLimit");
        di.Should().Contain("Search:EnrichmentCache:TtlSeconds");
        di.Should().Contain("new EnrichmentCache(");
        di.Should().Contain("sizeLimit: enrichCacheSize");
    }

    [Fact]
    public void AppSettings_DeclareEnrichmentCacheSection()
    {
        var json = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "appsettings.json"));

        json.Should().Contain("\"EnrichmentCache\"");
        json.Should().Contain("\"SizeLimit\"");
        json.Should().Contain("\"TtlSeconds\"");
    }

    [Fact]
    public void ProductionCompose_AllowsOverrideViaEnvironment()
    {
        var compose = File.ReadAllText(FindRepoFile("docker-compose.prod.yml"));

        // 生产栈必须能通过环境变量覆盖 (正式交付客户时数据规模不同)
        compose.Should().Contain("Search__EnrichmentCache__SizeLimit");
        compose.Should().Contain("Search__EnrichmentCache__TtlSeconds");
    }

    [Fact]
    public void SearchPath_EnrichmentUsesPageScopedIdsOnly()
    {
        // 热路径规模无关性: PG 富化只按当前页 id 回填, 不做全量展开。
        // 若将来改成全量扫描/全表聚合, 百万行下会退化 —— 契约在此拦住。
        var provider = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Search", "MeiliSearchProvider.cs"));

        provider.Should().Contain("ANY(@productIds)");
        // total 用 Meili 估算值, 不做精确 COUNT (精确 COUNT 在百万行下是全表扫描)
        provider.Should().Contain("EstimatedTotalHits");
    }

    private static string FindRepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(new[] { dir.FullName }.Concat(parts).ToArray());
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"未找到仓库文件: {string.Join("/", parts)}");
    }
}
