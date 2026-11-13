using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SakuraFilter.Api.Endpoints;
using SakuraFilter.Core.DTOs;
using SakuraFilter.Infrastructure.Data;
using SakuraFilter.Search;
using Xunit;

namespace SakuraFilter.Api.Tests.Endpoints;

public class ProductEndpointsTests
{
    [Fact]
    public async Task SearchEndpoint_ReturnsProviderAndSearchResultAsJson()
    {
        var expected = new SearchResult(
            Total: 1,
            Page: 1,
            PageSize: 20,
            TotalPages: 1,
            ElapsedMs: 7,
            Items: [new SearchResultItem(42, "SH56212", null, "oil filter", null, null, null, null, false)]);
        var provider = new FixedSearchProvider(expected);

        using var host = await new HostBuilder()
            .ConfigureWebHost(webBuilder =>
            {
                webBuilder.UseTestServer();
                webBuilder.ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddDbContext<ProductDbContext>(options =>
                        options.UseInMemoryDatabase("product-endpoint-tests"));
                    services.AddRateLimiter(options =>
                        options.AddFixedWindowLimiter("search", limiter =>
                        {
                            limiter.PermitLimit = 10;
                            limiter.Window = TimeSpan.FromMinutes(1);
                        }));
                    services.AddSingleton<ISearchProvider>(provider);
                });
                webBuilder.Configure(app =>
                {
                    app.UseRouting();
                    app.UseRateLimiter();
                    app.UseEndpoints(endpoints => endpoints.MapProductEndpoints());
                });
            })
            .StartAsync();

        using var response = await host.GetTestClient().PostAsJsonAsync("/api/search", new SearchRequest(
            Q: "SH 56212", Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("SH 56212", provider.ReceivedRequest?.Q);
        using var body = await System.Text.Json.JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        Assert.Equal("test-provider", body.RootElement.GetProperty("provider").GetString());
        var result = body.RootElement.GetProperty("result");
        Assert.Equal(1, result.GetProperty("total").GetInt64());
        Assert.Equal("SH56212", result.GetProperty("items")[0].GetProperty("oemNoDisplay").GetString());
    }

    private sealed class FixedSearchProvider(SearchResult result) : ISearchProvider
    {
        public string Name => "test-provider";
        public SearchRequest? ReceivedRequest { get; private set; }

        public Task<SearchResult> SearchAsync(SearchRequest request, CancellationToken ct = default)
        {
            ReceivedRequest = request;
            return Task.FromResult(result);
        }

        public Task<bool> HealthCheckAsync(CancellationToken ct = default)
            => Task.FromResult(true);

        public Task IndexAsync(IEnumerable<Mr1IndexDoc> docs, CancellationToken ct = default)
            => Task.CompletedTask;

        public Task DeleteAsync(IEnumerable<string> productIds, CancellationToken ct = default)
            => Task.CompletedTask;
    }
}
