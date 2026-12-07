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

    [Fact]
    public void PublicCatalogCompareUsesOemNo1AndKeepsMr1ExplicitlyEmpty()
    {
        var source = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "PublicOemCatalogEndpoints.cs"));

        source.Should().Contain("/api/public/oem-catalog");
        source.Should().Contain("catalog.oem_products");
        source.Should().Contain("oemNo1Display");
        source.Should().Contain("mr1 = (string?)null");
        source.Should().NotContain("activeMr1");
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
