using FluentAssertions;
using Npgsql;
using SakuraFilter.Api.Extensions;
using Xunit;

namespace SakuraFilter.Api.Tests;

/// <summary>
/// API 连接串 JIT 关闭契约 (2026-12-07 机型目录点分类卡顿的根因修复)。
///
/// WHY 需要契约测试:
///   机型目录「点分类」列表接口在生产库 (48,733 产品) 实测 JIT on 1474ms / off 204ms。
///   原因是多层 EXISTS 子计划把估价推到 1.81 亿, 越过 jit_above_cost=100000 后
///   PG 编译 114 个函数, JIT 自身就吃掉 1463ms —— 真实执行只要 191ms。
///   这个劣化是**静默**的: 功能完全正常, 只是慢 7 倍, 排查成本极高。
///   因此把「API 数据源必须关 JIT」固化成契约, 防止后续有人重写连接串构造时把它丢掉。
/// </summary>
public class ApiDataSourceJitContractTests
{
    [Fact]
    public void BuildApiConnectionString_AppendsJitOffStartupOption()
    {
        var cs = ServiceCollectionExtensions.BuildApiConnectionString(
            "Host=localhost;Port=5432;Database=sakurafilter;Username=postgres;Password=pwd");

        var builder = new NpgsqlConnectionStringBuilder(cs);
        builder.Options.Should().NotBeNull();
        builder.Options!.Should().Contain("-c jit=off");

        // 原有连接串字段不能被丢 (改造成 URI 或漏字段会导致连不上库)
        builder.Host.Should().Be("localhost");
        builder.Port.Should().Be(5432);
        builder.Database.Should().Be("sakurafilter");
        builder.Username.Should().Be("postgres");
    }

    [Fact]
    public void BuildApiConnectionString_PreservesExistingStartupOptions()
    {
        var cs = ServiceCollectionExtensions.BuildApiConnectionString(
            "Host=db;Database=sakurafilter;Username=app;Options=-c statement_timeout=5000");

        var options = new NpgsqlConnectionStringBuilder(cs).Options;
        options.Should().Contain("-c statement_timeout=5000");
        options.Should().Contain("-c jit=off");
    }

    [Fact]
    public void BuildApiConnectionString_AddsExactlyOneJitOffFlag()
    {
        var cs = ServiceCollectionExtensions.BuildApiConnectionString(
            "Host=db;Database=sakurafilter;Options=-c statement_timeout=5000");
        var options = new NpgsqlConnectionStringBuilder(cs).Options!;

        // PG 启动参数以空格分隔; 用 ';' 或 ',' 把两个 -c 连起来会被当成单个参数值 → jit 实际没关掉
        CountOccurrences(options, "-c jit=off").Should().Be(1);
        options.Should().NotContain("jit=off;jit=off").And.NotContain("jit=off,jit=off");
        options.Split(' ').Should().Contain(new[] { "-c", "jit=off" });
    }

    [Fact]
    public void DatabaseRegistration_UsesJitOffConnectionString()
    {
        var di = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Extensions", "ServiceCollectionExtensions.cs"));

        // DI 必须走构造器, 而不是直接用原始 pgConn (否则 jit=off 形同虚设)
        di.Should().Contain("new NpgsqlDataSourceBuilder(BuildApiConnectionString(pgConn)).Build()");
    }

    [Fact]
    public void ReindexConnection_KeepsPostgresDefaultJit()
    {
        // Meili 重建走独立连接串 (原始 pgConn)，长事务仍可享受 PG 默认 JIT — 不要顺手把它也改成 jit=off
        // ADR #71: legacy EtlImportService 退役后，此处由 MeiliReindexService 承接同样约束
        var di = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Extensions", "ServiceCollectionExtensions.cs"));

        di.Should().Contain("new MeiliReindexService(");
        di.Should().Contain("pgConn,");
    }

    private static int CountOccurrences(string text, string token)
    {
        var count = 0;
        var index = 0;
        while ((index = text.IndexOf(token, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += token.Length;
        }

        return count;
    }

    private static string FindRepoFile(params string[] segments)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(new[] { dir.FullName }.Concat(segments).ToArray());
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException($"未找到仓库文件: {string.Join('/', segments)}");
    }
}
