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
using Xunit.Abstractions;

namespace SakuraFilter.Api.Tests.Integration;

[Trait("Category", "Integration")]
[Collection("PgSequential")]
public sealed class AdminOemCatalogCompareIntegrationTests
{
    private readonly ITestOutputHelper _output;
    private readonly string? _connectionString;

    public AdminOemCatalogCompareIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
        var configured = Environment.GetEnvironmentVariable("PG_TEST_CONNECTION_STRING");
        if (!string.IsNullOrWhiteSpace(configured)
            && new NpgsqlConnectionStringBuilder(configured).Database == "sakurafilter_int_tests")
            _connectionString = configured;
    }

    [Theory]
    [InlineData("SL5678")]
    [InlineData("SL 5678")]
    [InlineData("SL-5678")]
    public async Task BatchCompare_IgnoresCommonSeparatorsWithoutChangingDisplayedOem(string requestedOemNo1)
    {
        if (_connectionString is null)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests");
            return;
        }

        const string oemNo1 = "SL-5678";
        const string secondOemNo1 = "AB-123";
        var batchId = await CreateCatalogProductAsync(oemNo1);
        var secondBatchId = await CreateCatalogProductAsync(secondOemNo1);
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource);
            using var content = new StringContent(
                JsonSerializer.Serialize(new { oemNo1 = new[] { requestedOemNo1, "AB123" } }),
                Encoding.UTF8,
                "application/json");

            var response = await host.GetTestClient().PostAsync("/api/admin/oem-catalog/products/compare", content);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            body.RootElement.GetProperty("count").GetInt32().Should().Be(2);
            body.RootElement.GetProperty("items")[0].GetProperty("oemNo1").GetString().Should().Be(oemNo1);
            body.RootElement.GetProperty("items")[1].GetProperty("oemNo1").GetString().Should().Be(secondOemNo1);
        }
        finally
        {
            await DeleteCatalogProductAsync(oemNo1, batchId);
            await DeleteCatalogProductAsync(secondOemNo1, secondBatchId);
        }
    }

    [Fact]
    public async Task ProductDetail_ResolvesUniqueSeparatorAliasToCanonicalOem()
    {
        if (_connectionString is null)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests");
            return;
        }

        var suffix = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var canonicalOem = $"ALIAS{suffix}";
        var requestedAlias = $"ALIAS-{suffix}";
        var batchId = await CreateCatalogProductAsync(canonicalOem);
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource);
            var response = await host.GetTestClient().GetAsync(
                $"/api/admin/oem-catalog/products/{Uri.EscapeDataString(requestedAlias)}");

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            body.RootElement.GetProperty("oemNo1").GetString().Should().Be(canonicalOem);
        }
        finally
        {
            await DeleteCatalogProductAsync(canonicalOem, batchId);
        }
    }

    [Fact]
    public async Task ProductDetail_RejectsAmbiguousSeparatorAlias()
    {
        if (_connectionString is null)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests");
            return;
        }

        var suffix = Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        var firstOem = $"AMB{suffix} 1/23";
        var secondOem = $"AMB{suffix} 12/3";
        var firstBatchId = await CreateCatalogProductAsync(firstOem);
        var secondBatchId = await CreateCatalogProductAsync(secondOem);
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource);
            var exactResponse = await host.GetTestClient().GetAsync(
                $"/api/admin/oem-catalog/products/{Uri.EscapeDataString(firstOem)}");
            exactResponse.StatusCode.Should().Be(HttpStatusCode.OK);

            var response = await host.GetTestClient().GetAsync(
                $"/api/admin/oem-catalog/products/AMB{suffix}123");

            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            body.RootElement.GetProperty("code").GetString().Should().Be("OEM_CATALOG_OEM_ALIAS_AMBIGUOUS");
        }
        finally
        {
            await DeleteCatalogProductAsync(firstOem, firstBatchId);
            await DeleteCatalogProductAsync(secondOem, secondBatchId);
        }
    }

    private static async Task<IHost> CreateHostAsync(NpgsqlDataSource dataSource)
    {
        return await new HostBuilder()
            .ConfigureWebHost(webBuilder =>
            {
                webBuilder.UseTestServer();
                webBuilder.ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddAuthentication("AuthenticatedTest")
                        .AddScheme<AuthenticationSchemeOptions, AuthenticatedAuthHandler>("AuthenticatedTest", _ => { });
                    services.AddAuthorization(options => options.AddPolicy("Admin", policy => policy.RequireAuthenticatedUser()));
                    services.AddSingleton(dataSource);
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
    }

    private async Task<long> CreateCatalogProductAsync(string oemNo1)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var batch = new NpgsqlCommand(
            "INSERT INTO staging.import_batches (status) VALUES ('completed') RETURNING id", connection, transaction);
        var batchId = (long)(await batch.ExecuteScalarAsync())!;
        await using var product = new NpgsqlCommand("""
            INSERT INTO catalog.oem_products (oem_no_1_normalized, oem_no_1_display, source_batch_id)
            VALUES (@oem, @oem, @batch_id)
            """, connection, transaction);
        product.Parameters.AddWithValue("oem", oemNo1);
        product.Parameters.AddWithValue("batch_id", batchId);
        await product.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
        return batchId;
    }

    private async Task DeleteCatalogProductAsync(string oemNo1, long batchId)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var product = new NpgsqlCommand(
            "DELETE FROM catalog.oem_products WHERE oem_no_1_normalized = @oem", connection, transaction);
        product.Parameters.AddWithValue("oem", oemNo1);
        await product.ExecuteNonQueryAsync();
        await using var batch = new NpgsqlCommand(
            "DELETE FROM staging.import_batches WHERE id = @id", connection, transaction);
        batch.Parameters.AddWithValue("id", batchId);
        await batch.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
    }

    private sealed class AuthenticatedAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public AuthenticatedAuthHandler(
            IOptionsMonitor<AuthenticationSchemeOptions> options,
            ILoggerFactory logger,
            UrlEncoder encoder) : base(options, logger, encoder) { }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "test")], Scheme.Name);
            var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
