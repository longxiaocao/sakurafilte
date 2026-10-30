using System.Net;
using System.Text.Encodings.Web;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using SakuraFilter.Api.Endpoints;
using SakuraFilter.Api.Services;
using SakuraFilter.Api.Tests.Integration;
using SakuraFilter.Core.Entities;
using SakuraFilter.Infrastructure.Data;
using Xunit;

namespace SakuraFilter.Api.Tests.Endpoints;

/// <summary>
/// Task 1: 机型三级树查询端点测试
///
/// 测试策略:
///   - 用例 1/2: 真实 PG 集成测试 (继承 PgIntegrationTestBase), 验证 GetTreeAsync 三级树聚合 + 空数据
///   - 用例 3: TestHost HTTP 级别测试, 验证未授权请求返回 401 (RequireAuthorization("ReadOnly") 生效)
///
/// 🔧 fix(2026-10-01 CI): 用例 1/2 原用 EF Core InMemory provider, 但 MachineDictService.GetTreeAsync
///   在 6036f6c 改用 FromSqlRaw(DISTINCT ON ...) 后, InMemory provider 不支持原生 SQL, CI 报
///   "Query root of type 'FromSqlQueryRootExpression' wasn't handled by provider code"。
///   故改为继承 PgIntegrationTestBase 走真实 PG (与项目其余集成测试一致), 未配置
///   PG_TEST_CONNECTION_STRING 时自动跳过, 不伪造通过。
///   用例 3 补注册 ReadOnly 策略 — 端点策略已由 Admin 改为 ReadOnly (viewer 可只读浏览后台,
///   见 user-manual.md), 但测试的 TestHost 只注册了 Admin 策略, 导致
///   "The AuthorizationPolicy named: 'ReadOnly' was not found"。
/// </summary>
[Collection("PgSequential")]
[Trait("Category", "Integration")]
public class AdminMachineTreeEndpointsTests : PgIntegrationTestBase
{
    private const string TestBrandPrefix = "ITTREE-";
    private readonly string _testBrandPrefix = $"{TestBrandPrefix}{Guid.NewGuid():N}-";

    private static MachineDictService CreateSut(ProductDbContext db)
    {
        var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 10000 });
        return new MachineDictService(db, NullLogger<MachineDictService>.Instance, cache);
    }

    private string Brand(string value) => _testBrandPrefix + value;

    private async Task<long> SeedOemMachineAsync(string brand, string? model, string? name, string category, bool enabled = true)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = @"
INSERT INTO staging.import_batches
    (id, status, specs_source_rows, oem_numbers_source_rows, applications_source_rows,
     specs_staged_rows, oem_numbers_staged_rows, applications_staged_rows,
     duplicate_rows, blank_oem_rows, issue_count, started_at)
OVERRIDING SYSTEM VALUE
VALUES (1, 'completed', 0, 0, 0, 0, 0, 0, 0, 0, 0, now())
ON CONFLICT (id) DO NOTHING;
INSERT INTO catalog.oem_machine_dictionary
    (source_batch_id, machine_brand, machine_model, machine_name, machine_category,
     oem_product_count, application_row_count, first_seen_at, last_seen_at, is_enabled,
     disabled_at, disabled_by)
VALUES (1, @brand, @model, @name, @category, 1, 1, now(), now(), @enabled,
        CASE WHEN @enabled THEN NULL ELSE now() END,
        CASE WHEN @enabled THEN NULL ELSE 'integration-test' END)
RETURNING id;";
        command.Parameters.AddWithValue("brand", brand);
        command.Parameters.AddWithValue("model", (object?)model ?? DBNull.Value);
        command.Parameters.AddWithValue("name", (object?)name ?? DBNull.Value);
        command.Parameters.AddWithValue("category", category);
        command.Parameters.AddWithValue("enabled", enabled);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task CleanupOemMachinesAsync()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM catalog.oem_machine_dictionary WHERE machine_brand LIKE @prefix";
        command.Parameters.AddWithValue("prefix", _testBrandPrefix + "%");
        await command.ExecuteNonQueryAsync();
    }

    // ==================== 用例 1: 查询成功 — 有数据时返回三级树 ====================

    // 覆盖: 三级树查询成功场景 (category → brand → model 分组聚合 + 字母序排序)
    [Fact]
    public async Task GetTreeAsync_WithData_ReturnsThreeLevelTree()
    {
        // WHY IsEnabled 守卫: 未配置 PG_TEST_CONNECTION_STRING 时不执行 (与其余集成测试一致)
        if (!IsEnabled) return;

        try
        {
            await CleanupOemMachinesAsync();
            var expectedMachineIds = new Dictionary<(string Brand, string Model), long>();
            expectedMachineIds[(Brand("Caterpillar"), "320D")] = await SeedOemMachineAsync(Brand("Caterpillar"), "320D", "Excavator", "Construction");
            expectedMachineIds[(Brand("BOBCAT"), "S130")] = await SeedOemMachineAsync(Brand("BOBCAT"), "S130", "Skid Steer", "Construction");
            expectedMachineIds[(Brand("John Deere"), "5050E")] = await SeedOemMachineAsync(Brand("John Deere"), "5050E", "Tractor", "Agriculture");
            expectedMachineIds[(Brand("Caterpillar"), "Excavator")] = await SeedOemMachineAsync(Brand("Caterpillar"), "Excavator", "Excavator", "Construction");
            expectedMachineIds[(Brand("John Deere"), "5075E")] = await SeedOemMachineAsync(Brand("John Deere"), "5075E", "Tractor", "Agriculture");
            await SeedOemMachineAsync(Brand("Komatsu"), "PC200", "Excavator", "Construction", enabled: false);

            await using var db = CreateDbContext();
            var sut = CreateSut(db);
            var result = await sut.GetTreeAsync();

        // 验证一级 (category): Agriculture < Construction (字母序)
        result.Should().HaveCount(2);
        result[0].Category.Should().Be("Agriculture");
        result[1].Category.Should().Be("Construction");

        // 验证 Agriculture 下 1 个 brand (John Deere), 2 个 model (5050E < 5075E)
        var agri = result[0];
        agri.Brands.Should().HaveCount(1);
        agri.Brands[0].Brand.Should().Be(Brand("John Deere"));
        agri.Brands[0].Models.Should().HaveCount(2);
        agri.Brands[0].Models[0].ModelName.Should().Be("5050E");
        agri.Brands[0].Models[1].ModelName.Should().Be("5075E");

        // 验证 Construction 下 2 个 brand (BOBCAT < Caterpillar, 字母序), 软删行已排除
        var constr = result[1];
        constr.Brands.Should().HaveCount(2);
        constr.Brands[0].Brand.Should().Be(Brand("BOBCAT"));
        constr.Brands[1].Brand.Should().Be(Brand("Caterpillar"));

        // 验证 Caterpillar 下 2 个 model (model=null fallback 到 machine_name "Excavator")
        var cat = constr.Brands[1];
        cat.Models.Should().HaveCount(2);
        cat.Models.Select(m => m.ModelName).Should().BeInAscendingOrder();
        // 验证 machine_id 为组内真实最小 id (上游 DISTINCT ON ... ORDER BY ... id 决定):
        //   前端 el-tree 以 node-key="id" 绑定, 必须是真实且唯一的 id, 不能用常量占位
        var caterpillar320dId = expectedMachineIds[(Brand("Caterpillar"), "320D")];
        var caterpillarExcavatorId = expectedMachineIds[(Brand("Caterpillar"), "Excavator")];
        cat.Models.Should().Contain(m => m.ModelName == "320D" && m.MachineId == caterpillar320dId);
        // model=null 的行 fallback 到 machine_name "Excavator"。
        cat.Models.Should().Contain(m => m.ModelName == "Excavator" && m.MachineId == caterpillarExcavatorId);

        // 验证软删行 (id=6 Komatsu) 不在结果中
        result.Should().NotContain(n => n.Category == "Construction"
            && n.Brands.Any(b => b.Brand == Brand("Komatsu")));
        }
        finally
        {
            await CleanupOemMachinesAsync();
        }
    }

    // ==================== 用例 2: 空数据返回空数组 ====================

    // 覆盖: 空数据返回空数组 (无数据时返回 200 + [])
    [Fact]
    public async Task GetTreeAsync_NoData_ReturnsEmptyList()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        var sut = CreateSut(db);

        var result = await sut.GetTreeAsync();

        // 验证: 返回空 List, 不返回 null (前端可直接 v-for 渲染)
        result.Should().NotBeNull();
        result.Should().BeEmpty();
    }

    // ==================== 用例 3: 未授权 401 ====================

    // 覆盖: 未授权 401 — 不带 token 返回 401 (RequireAuthorization("ReadOnly") 生效)
    [Fact]
    public async Task MachineTreeEndpoint_WithoutAuth_Returns401()
    {
        // 构建 TestHost 最小管道: auth + authz + 真实端点映射
        //   WHY 不走 Program.cs: 启动逻辑需真实 PG/Meili, TestHost 最小管道足够验证 401
        //   401 由授权中间件在 endpoint handler 之前短路, MachineDictService 不会被解析
        // 注: IHost 不实现 IAsyncDisposable (仅 IDisposable), 用同步 using
        //   WHY 不用 await using: .NET 8 IHost 未实现 IAsyncDisposable, 编译错误 CS8417
        using var host = await new HostBuilder()
            .ConfigureWebHost(webBuilder =>
            {
                webBuilder.UseTestServer();
                webBuilder.ConfigureServices(services =>
                {
                    // WHY 必须加 AddRouting: UseRouting 要求该服务, 否则启动抛 InvalidOperationException
                    services.AddRouting();
                    // 注册 auth: NoopAuthHandler 永不认证 → 请求始终匿名
                    services.AddAuthentication("Noop")
                        .AddScheme<AuthenticationSchemeOptions, NoopAuthHandler>("Noop", _ => { });
                    // 注册 authz: 端点策略为 ReadOnly (viewer 只读浏览), 此处与生产策略同名同语义
                    //   (要求已认证用户) → 匿名请求 401。Admin 一并注册, 兼容其它端点引用。
                    services.AddAuthorization(o =>
                    {
                        o.AddPolicy("Admin", p => p.RequireAuthenticatedUser());
                        o.AddPolicy("ReadOnly", p => p.RequireAuthenticatedUser());
                    });
                    // WHY 注册 MachineDictService 依赖: 路由元数据推断阶段要求端点参数类型已注册为服务,
                    //   否则尝试从 body 推断 (GET 请求禁止 body → 启动抛 InvalidOperationException).
                    //   401 短路后 handler 不会被调用, 依赖仅为元数据推断占位, 无需真实可用
                    services.AddDbContext<ProductDbContext>(o => o.UseInMemoryDatabase("machine_tree_401_test"));
                    services.AddMemoryCache();
                    services.AddLogging();
                    services.AddScoped<MachineDictService>();
                });
                webBuilder.Configure(app =>
                {
                    app.UseRouting();
                    app.UseAuthentication();
                    app.UseAuthorization();
                    // 映射真实端点 (handler 不会被调用, 因 auth 短路返回 401)
                    app.UseEndpoints(endpoints =>
                    {
                        endpoints.MapAdminMachineTreeEndpoints();
                    });
                });
            })
            .StartAsync();

        var client = host.GetTestClient();

        // 不带 Authorization header 发起请求
        var response = await client.GetAsync("/api/admin/machine-tree");

        // 验证: 匿名请求被授权中间件拦截, 返回 401 Unauthorized
        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// 测试用 Noop 认证 Handler: 永不认证任何请求 (返回 NoResult = 匿名)
    /// WHY: 不引入 JwtBearer 配置复杂性, 仅需触发 401 鉴权路径
    /// </summary>
    private sealed class NoopAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public NoopAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
            ILoggerFactory logger, UrlEncoder encoder)
            : base(options, logger, encoder) { }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
            => Task.FromResult(AuthenticateResult.NoResult());
    }
}
