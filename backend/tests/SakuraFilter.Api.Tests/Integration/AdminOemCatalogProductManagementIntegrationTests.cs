using System.Net;
using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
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
public sealed class AdminOemCatalogProductManagementIntegrationTests
{
    private readonly ITestOutputHelper _output;
    private readonly string? _connectionString;

    public AdminOemCatalogProductManagementIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
        var configured = Environment.GetEnvironmentVariable("PG_TEST_CONNECTION_STRING");
        if (!string.IsNullOrWhiteSpace(configured)
            && new NpgsqlConnectionStringBuilder(configured).Database == "sakurafilter_int_tests")
            _connectionString = configured;
    }

    [Fact]
    public void ProductManagementItemsSql_PaginatesBeforeOemAggregations()
    {
        var builder = typeof(AdminOemCatalogEndpoints).GetMethod(
            "BuildProductManagementItemsSql",
            BindingFlags.NonPublic | BindingFlags.Static);

        builder.Should().NotBeNull();
        var sql = (string)builder!.Invoke(null, ["FROM catalog.oem_products p WHERE TRUE"])!;

        var pageLimitPosition = sql.IndexOf("LIMIT @limit OFFSET @offset", StringComparison.Ordinal);
        var aggregationPosition = sql.IndexOf("string_agg", StringComparison.Ordinal);

        sql.Should().Contain("WITH page AS MATERIALIZED");
        pageLimitPosition.Should().BeGreaterThanOrEqualTo(0);
        aggregationPosition.Should().BeGreaterThan(pageLimitPosition);
    }

    [Fact]
    public async Task ProductManagement_FiltersD4AndH4AndReturnsParsedValues()
    {
        if (_connectionString is null)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests");
            return;
        }

        var oemNo1 = $"FILTER-{Guid.NewGuid():N}"[..20];
        var batchId = await CreateFixtureAsync(oemNo1);
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource);
            var client = host.GetTestClient();

            using var d4Response = await client.GetAsync(
                "/api/admin/oem-catalog/product-management?d4Min=42&d4Max=42&sizeTolerance=1&page=1&pageSize=50");
            d4Response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var d4Body = JsonDocument.Parse(await d4Response.Content.ReadAsStringAsync());
            d4Body.RootElement.GetProperty("total").GetInt64().Should().Be(1);
            var d4Item = d4Body.RootElement.GetProperty("items").EnumerateArray()
                .Single(item => item.GetProperty("oemNoDisplay").GetString() == oemNo1);
            d4Item.GetProperty("d4Mm").GetDecimal().Should().Be(42m);

            using var h4Response = await client.GetAsync(
                "/api/admin/oem-catalog/product-management?h4Min=55&h4Max=55&sizeTolerance=1&page=1&pageSize=50");
            h4Response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var h4Body = JsonDocument.Parse(await h4Response.Content.ReadAsStringAsync());
            h4Body.RootElement.GetProperty("total").GetInt64().Should().Be(1);
            var h4Item = h4Body.RootElement.GetProperty("items").EnumerateArray()
                .Single(item => item.GetProperty("oemNoDisplay").GetString() == oemNo1);
            h4Item.GetProperty("h4Mm").GetDecimal().Should().Be(55m);

            using var outsideTolerance = await client.GetAsync(
                "/api/admin/oem-catalog/product-management?d4Min=40&d4Max=40&sizeTolerance=1&page=1&pageSize=50");
            using var outsideBody = JsonDocument.Parse(await outsideTolerance.Content.ReadAsStringAsync());
            outsideBody.RootElement.GetProperty("items").EnumerateArray()
                .Should().NotContain(item => item.GetProperty("oemNoDisplay").GetString() == oemNo1);
        }
        finally
        {
            await DeleteFixtureAsync(oemNo1, batchId);
        }
    }

    [Fact]
    public async Task ProductManagementTypeahead_ReturnsSpecCandidateIgnoringPunctuation()
    {
        if (_connectionString is null)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests");
            return;
        }

        var oemNo1 = $"FILTER-{Guid.NewGuid():N}"[..20];
        var batchId = await CreateFixtureAsync(oemNo1);
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource);
            using var response = await host.GetTestClient().GetAsync(
                "/api/admin/oem-catalog/product-management/typeahead?field=mediaModel&q=element-22");
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            body.RootElement.GetProperty("items").EnumerateArray()
                .Select(item => item.GetString()).Should().Contain("Element-22");
        }
        finally
        {
            await DeleteFixtureAsync(oemNo1, batchId);
        }
    }

    private static async Task<IHost> CreateHostAsync(NpgsqlDataSource dataSource) =>
        await new HostBuilder()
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

    private async Task<long> CreateFixtureAsync(string oemNo1)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var batch = new NpgsqlCommand(
            "INSERT INTO staging.import_batches (status) VALUES ('completed') RETURNING id", connection, transaction);
        var batchId = (long)(await batch.ExecuteScalarAsync())!;
        await using var product = new NpgsqlCommand("""
            INSERT INTO catalog.oem_products
                (oem_no_1_normalized, oem_no_1_display, spec_payload, source_batch_id)
            VALUES (@oem, @oem, '{"d4":"42.0 mm","h4":"55 mm","media_model":"Element-22"}'::jsonb, @batch_id)
            """, connection, transaction);
        product.Parameters.AddWithValue("oem", oemNo1);
        product.Parameters.AddWithValue("batch_id", batchId);
        await product.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
        return batchId;
    }

    private async Task DeleteFixtureAsync(string oemNo1, long batchId)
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
