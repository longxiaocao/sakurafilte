using System.Net;
using System.Net.Http.Headers;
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
/// ADR #99 后续: 字典 XLSX 导入健壮性 —
///   1) 损坏/伪造 .xlsx 必须返回 400 可读中文错误 (此前 ClosedXML 异常冒泡 → 500「服务内部错误」);
///   2) 行级保存失败时 errors 携带内层异常信息 (此前只有 EF 包装消息, 无法定位)。
/// </summary>
[Trait("Category", "Integration")]
[Collection("PgSequential")]
public sealed class DictXlsxImportRobustnessIntegrationTests
{
    private readonly ITestOutputHelper _output;

    public DictXlsxImportRobustnessIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private static readonly byte[] CorruptXlsx = [0x50, 0x4B, 0x03, 0x04, 0x00, 0x00, 0x00, 0x00];

    [Fact]
    public async Task CorruptXlsxUpload_Returns400ReadableError_Not500()
    {
        var configured = Environment.GetEnvironmentVariable("PG_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(configured) ||
            new NpgsqlConnectionStringBuilder(configured).Database != "sakurafilter_int_tests")
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 未指向 sakurafilter_int_tests");
            return;
        }

        await using var dataSource = new NpgsqlDataSourceBuilder(configured).Build();
        using var host = await CreateHostAsync(dataSource, configured);
        var client = host.GetTestClient();

        using var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(CorruptXlsx);
        fileContent.Headers.ContentType = new MediaTypeHeaderValue(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        form.Add(fileContent, "file", "broken.xlsx");

        var response = await client.PostAsync("/api/admin/dict/oem-brands/import-xlsx", form);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest,
            "损坏 XLSX 必须返回 400 可读错误, 而非 500");
        var body = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        body.GetProperty("error").GetString().Should().Contain("无法解析 XLSX 文件");

        // 通用 3 列字典 section 同样受保护 (product-name1s)
        using var form2 = new MultipartFormDataContent();
        var fileContent2 = new ByteArrayContent(CorruptXlsx);
        fileContent2.Headers.ContentType = new MediaTypeHeaderValue(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        form2.Add(fileContent2, "file", "broken2.xlsx");
        var response2 = await client.PostAsync("/api/admin/dict/product-name1s/import-xlsx", form2);
        response2.StatusCode.Should().Be(HttpStatusCode.BadRequest);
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
                    app.UseEndpoints(endpoints => endpoints.MapDictionaryEndpoints());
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
