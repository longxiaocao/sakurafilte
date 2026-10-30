using System.Net;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SakuraFilter.Core.DTOs;
using SakuraFilter.Infrastructure.Data;
using SakuraFilter.Search;
using Xunit;

namespace SakuraFilter.Api.Tests;

public class MeiliSearchDisplayNumberTests
{
    [Fact]
    public async Task SearchAsync_UsesOemNo1InsteadOfProductNameOrInternalMr1()
    {
        var options = new DbContextOptionsBuilder<ProductDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new ProductDbContext(options);
        var handler = new SearchResponseHandler("""
            {
              "hits": [{
                "id": 7,
                "oem_no_1": "OEM-ANCHOR-001",
                "mr_1": "COMPAT001",
                "product_name_1": "Sample Filter",
                "type": "oil",
                "is_discontinued": false
              }],
              "query": "sample",
              "processingTimeMs": 1,
              "limit": 20,
              "offset": 0,
              "estimatedTotalHits": 1
            }
            """);
        var provider = new MeiliSearchProvider(
            Options.Create(new MeiliSearchOptions { Endpoint = "http://meili.test:7700" }),
            NullLogger<MeiliSearchProvider>.Instance,
            db,
            handler);

        var result = await provider.SearchAsync(new SearchRequest(
            Q: "sample", Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null));

        Assert.Equal("OEM-ANCHOR-001", Assert.Single(result.Items).OemNoDisplay);
    }

    private sealed class SearchResponseHandler(string response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(response, Encoding.UTF8, "application/json")
            });
    }
}
