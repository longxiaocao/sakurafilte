using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Encodings.Web;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using SakuraFilter.Api.Endpoints;
using Xunit;

namespace SakuraFilter.Api.Tests.Endpoints;

public class AdminOemCatalogEndpointsTests
{
    [Fact]
    public async Task ProductDetailEndpoint_WithSlashInOem_StillMatchesProtectedRoute()
    {
        using var host = await new HostBuilder()
            .ConfigureWebHost(webBuilder =>
            {
                webBuilder.UseTestServer();
                webBuilder.ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddAuthentication("Noop")
                        .AddScheme<AuthenticationSchemeOptions, NoopAuthHandler>("Noop", _ => { });
                    services.AddAuthorization(o => o.AddPolicy("Admin", p => p.RequireAuthenticatedUser()));
                    services.AddSingleton(new NpgsqlDataSourceBuilder(
                        "Host=localhost;Port=5432;Database=unused;Username=unused;Password=unused").Build());
                });
                webBuilder.Configure(app =>
                {
                    app.UseRouting();
                    app.UseAuthentication();
                    app.UseAuthorization();
                    app.UseEndpoints(endpoints => endpoints.MapAdminOemCatalogEndpoints());
                });
            })
            .StartAsync();

        var response = await host.GetTestClient().GetAsync("/api/admin/oem-catalog/products/AB%2F123");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task BatchCompareEndpoint_RejectsMoreThanSixOemKeysBeforeDatabaseAccess()
    {
        using var host = await new HostBuilder()
            .ConfigureWebHost(webBuilder =>
            {
                webBuilder.UseTestServer();
                webBuilder.ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddAuthentication("AuthenticatedTest")
                        .AddScheme<AuthenticationSchemeOptions, AuthenticatedAuthHandler>("AuthenticatedTest", _ => { });
                    services.AddAuthorization(o => o.AddPolicy("Admin", p => p.RequireAuthenticatedUser()));
                    services.AddSingleton(new NpgsqlDataSourceBuilder(
                        "Host=localhost;Port=5432;Database=unused;Username=unused;Password=unused").Build());
                });
                webBuilder.Configure(app =>
                {
                    app.UseRouting();
                    app.UseAuthentication();
                    app.UseAuthorization();
                    app.UseEndpoints(endpoints => endpoints.MapAdminOemCatalogEndpoints());
                });
            })
            .StartAsync();

        using var content = new StringContent(
            JsonSerializer.Serialize(new { oemNo1 = Enumerable.Range(1, 7).Select(i => $"OEM-{i}") }),
            Encoding.UTF8,
            "application/json");
        var response = await host.GetTestClient().PostAsync("/api/admin/oem-catalog/products/compare", content);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("code").GetString().Should().Be("OEM_COMPARE_MAX_ITEMS");
    }

    private sealed class NoopAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public NoopAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
            ILoggerFactory logger, UrlEncoder encoder)
            : base(options, logger, encoder) { }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
            => Task.FromResult(AuthenticateResult.NoResult());
    }

    private sealed class AuthenticatedAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public AuthenticatedAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
            ILoggerFactory logger, UrlEncoder encoder)
            : base(options, logger, encoder) { }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "test")], Scheme.Name);
            var principal = new ClaimsPrincipal(identity);
            var ticket = new AuthenticationTicket(principal, Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
