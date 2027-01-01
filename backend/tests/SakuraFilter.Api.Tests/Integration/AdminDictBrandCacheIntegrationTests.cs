using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using SakuraFilter.Api.Endpoints;
using SakuraFilter.Api.Services;
using SakuraFilter.Infrastructure.Data;
using Xunit;
using Xunit.Abstractions;

namespace SakuraFilter.Api.Tests.Integration;

/// <summary>
/// ADR #98 D12: 字典写操作 (新增/软删) 必须立即失效「OEM 3 排序」页品牌列表缓存 (xref.brands.list, 5 分钟 TTL)。
/// WHY: 缓存只失效于白名单排序写路径, 字典新增品牌后排序页最长 5 分钟看不到新品牌 (客户行程实测)。
/// </summary>
[Trait("Category", "Integration")]
[Collection("PgSequential")]
public sealed class AdminDictBrandCacheIntegrationTests
{
    private readonly ITestOutputHelper _output;

    public AdminDictBrandCacheIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task BrandDictCreateAndDelete_InvalidateXrefBrandsListCache()
    {
        var configured = Environment.GetEnvironmentVariable("PG_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(configured) ||
            new NpgsqlConnectionStringBuilder(configured).Database != "sakurafilter_int_tests")
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 未指向 sakurafilter_int_tests");
            return;
        }

        var brand = $"CACHE{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        var sortOrder = 990_000 + Random.Shared.Next(1000);
        await using var dataSource = new NpgsqlDataSourceBuilder(configured).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource, configured);
            var client = host.GetTestClient();

            // 第一次 GET 预热缓存 (此时不含新品牌)
            var first = await client.GetAsync("/api/admin/xrefs/reorder/brands");
            first.StatusCode.Should().Be(HttpStatusCode.OK);
            var bodyBefore = await first.Content.ReadAsStringAsync();
            bodyBefore.Should().NotContain(brand);

            // 字典新增品牌
            var create = await client.PostAsJsonAsync("/api/admin/dict/oem-brands", new { brand, sortOrder });
            ((int)create.StatusCode).Should().Be(201);
            var created = await create.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
            var id = created.GetProperty("id").GetInt64();

            // 排序页品牌列表必须立即包含新品牌 (缓存已失效)
            var afterCreate = await client.GetAsync("/api/admin/xrefs/reorder/brands");
            afterCreate.StatusCode.Should().Be(HttpStatusCode.OK);
            (await afterCreate.Content.ReadAsStringAsync()).Should().Contain(brand);

            // 字典软删品牌 → 排序页立即不再包含
            var delete = await client.DeleteAsync($"/api/admin/dict/oem-brands/{id}");
            delete.StatusCode.Should().Be(HttpStatusCode.OK);
            var afterDelete = await client.GetAsync("/api/admin/xrefs/reorder/brands");
            afterDelete.StatusCode.Should().Be(HttpStatusCode.OK);
            (await afterDelete.Content.ReadAsStringAsync()).Should().NotContain(brand);
        }
        finally
        {
            // 清理: 硬删测试品牌, 不污染隔离库基线 (新品牌无关联产品, ApplyChangeAsync 不会产生重建信号)
            await using var connection = new NpgsqlConnection(configured);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                "DELETE FROM xref_oem_brand WHERE brand = @brand;",
                connection);
            command.Parameters.AddWithValue("brand", brand);
            await command.ExecuteNonQueryAsync();
        }
    }

    private static async Task<IHost> CreateHostAsync(NpgsqlDataSource dataSource, string connectionString) =>
        await new HostBuilder()
            .ConfigureWebHost(webBuilder =>
            {
                webBuilder.UseTestServer();
                webBuilder.ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddDbContext<ProductDbContext>(opt => opt.UseNpgsql(connectionString));
                    services.AddMemoryCache();
                    services.AddLogging();
                    services.AddSingleton(dataSource);
                    // MapDictionaryEndpoints 构建全部 8 组字典端点, 服务需全部注册否则路由推断把 svc 当 Body
                    services.AddScoped<OemBrandDictService>();
                    services.AddScoped<ProductName1DictService>();
                    services.AddScoped<ProductName2DictService>();
                    services.AddScoped<TypeDictService>();
                    services.AddScoped<OemNo3DictService>();
                    services.AddScoped<MediaDictService>();
                    services.AddScoped<MachineDictService>();
                    services.AddScoped<EngineDictService>();
                    services.AddAuthentication("AuthenticatedTest")
                        .AddScheme<AuthenticationSchemeOptions, AuthenticatedAuthHandler>("AuthenticatedTest", _ => { });
                    services.AddAuthorization(options =>
                    {
                        options.AddPolicy("ReadOnly", policy => policy.RequireAuthenticatedUser());
                        options.AddPolicy("Operator", policy => policy.RequireAuthenticatedUser());
                        options.AddPolicy("Admin", policy => policy.RequireAuthenticatedUser());
                    });
                });
                webBuilder.Configure(app =>
                {
                    app.UseRouting();
                    app.UseAuthentication();
                    app.UseAuthorization();
                    app.UseEndpoints(endpoints =>
                    {
                        endpoints.MapDictionaryEndpoints();
                        endpoints.MapAdminXrefReorderEndpoints();
                    });
                });
            })
            .StartAsync();

    private sealed class AuthenticatedAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public AuthenticatedAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
            ILoggerFactory logger, UrlEncoder encoder) : base(options, logger, encoder) { }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "test")], Scheme.Name);
            var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
