using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using Meilisearch;
using System.Data.Common;
using System.Text.Json;
using SakuraFilter.Api.Controllers;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.DTOs;
using SakuraFilter.Core.Entities;
using SakuraFilter.Infrastructure.Data;
using SakuraFilter.Search;
using Xunit;

namespace SakuraFilter.Api.Tests.Integration;

/// <summary>
/// V24-F94 (v28-2): PostgresSearchProvider 集成测试
///
/// 覆盖目标:
///   - CTE UNION 拆分 SQL 语义正确性 (vs baseline OR + EXISTS)
///   - 单 token q 命中 products 5 字段 / xref 3 字段 / machine 2 字段
///   - 多 token q 用 INTERSECT 取交集 (类似 Meili matchingStrategy='all')
///   - type / d1-h3 / d7-d8 / includeDiscontinued / machineCategory 过滤
///   - AggregateSearchAsync 聚合搜索 + OEM 3 列表 + 机型列表 JSON 解析
///
/// 依赖:
///   - 本地 PG (sakurafilter_int_tests 库, 由 PgIntegrationTestBase 重置)
///   - GIN trgm 索引 (可选, 无索引时 SQL 仍能跑, 仅性能差)
///
/// 关联 spec: 28.2 (v28-2 CTE UNION 拆分 + GIN trgm 索引)
/// </summary>
[Collection("PgSequential")]
[Trait("Category", "Integration")]
public class PostgresSearchProviderIntegrationTests : PgIntegrationTestBase
{
    // WHY 位置参数构造: SearchRequest 是 record, 不能用对象初始化器

    [Fact]
    public async Task SearchAsync_NoQ_ReturnsAllPublishedNotDiscontinuedProducts()
    {
        // 覆盖: 无 q 时走 base filter, 不生成 q_match CTE
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var req = new SearchRequest(
            Q: null, Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: false,
            Page: 1, PageSize: 100);
        var result = await provider.SearchAsync(req);

        // 3 个上架未停产产品 (Product1/2/3), Product4 已下架被排除
        Assert.Equal(3, result.Total);
        Assert.Equal(3, result.Items.Count());
    }

    [Fact]
    public async Task SearchAsync_UsesOemDisplayNumberInsteadOfInternalMr1()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var product = await db.Products.SingleAsync(p => p.ProductName1 == "Alpha Filter");
        product.Mr1 = "ANCHOR001";
        product.OemNoDisplay = "OEM-DISPLAY-001";
        await db.SaveChangesAsync();

        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);
        var result = await provider.SearchAsync(new SearchRequest(
            Q: null, Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: false,
            Page: 1, PageSize: 100));

        Assert.Equal("OEM-DISPLAY-001", result.Items.Single(i => i.Id == product.Id).OemNoDisplay);
    }

    [Fact]
    public async Task SearchAsync_SingleToken_MatchProductName1()
    {
        // 覆盖: 单 token q 走 q_match CTE UNION, 命中 products.product_name_1
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var req = new SearchRequest(
            Q: "Alpha", Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: false,
            Page: 1, PageSize: 100);
        var result = await provider.SearchAsync(req);

        Assert.Equal(1, result.Total);
        Assert.Contains(result.Items, i => i.OemNoDisplay == "MR10001");
    }

    [Fact]
    public async Task SearchAsync_SingleToken_MatchXrefOemBrand()
    {
        // 覆盖: 单 token q 走 q_match CTE UNION, 命中 cross_references.oem_brand
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var req = new SearchRequest(
            Q: "Bosch", Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: false,
            Page: 1, PageSize: 100);
        var result = await provider.SearchAsync(req);

        // Product1 的 xref.oem_brand='Bosch' 命中 (Product4 已下架被排除)
        Assert.Equal(1, result.Total);
        Assert.Contains(result.Items, i => i.OemNoDisplay == "MR10001");
    }

    [Fact]
    public async Task SearchAsync_SingleToken_MatchMachineBrand()
    {
        // 覆盖: 单 token q 走 q_match CTE UNION, 命中 machine_applications.machine_brand
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var req = new SearchRequest(
            Q: "Caterpillar", Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: false,
            Page: 1, PageSize: 100);
        var result = await provider.SearchAsync(req);

        // Product1 的 machine.machine_brand='Caterpillar' 命中 (Product4 已下架被排除)
        Assert.Equal(1, result.Total);
        Assert.Contains(result.Items, i => i.OemNoDisplay == "MR10001");
    }

    [Fact]
    public async Task SearchAsync_MultiToken_IntersectMatch()
    {
        // 覆盖: 多 token q 用 INTERSECT 取交集 (类似 Meili matchingStrategy='all')
        //   q='Alpha Bosch' → 两个 token 都需命中同一 product_id
        //   Product1: product_name_1='Alpha Filter' 命中 'Alpha', xref.oem_brand='Bosch' 命中 'Bosch' → 交集命中
        //   Product2/3: 只命中一个 token, 不在交集
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var req = new SearchRequest(
            Q: "Alpha Bosch", Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: false,
            Page: 1, PageSize: 100);
        var result = await provider.SearchAsync(req);

        Assert.Equal(1, result.Total);
        Assert.Contains(result.Items, i => i.OemNoDisplay == "MR10001");
    }

    [Fact]
    public async Task SearchAsync_TypeFilter_FiltersByType()
    {
        // 覆盖: type 过滤走 base filter (p.type = @type)
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var req = new SearchRequest(
            Q: null, Type: "bearing",
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: false,
            Page: 1, PageSize: 100);
        var result = await provider.SearchAsync(req);

        // Product1 (bearing) + Product3 (bearing), Product2 是 filter, Product4 已下架
        Assert.Equal(2, result.Total);
    }

    [Fact]
    public async Task SearchAsync_IncludeDiscontinued_ReturnsDiscontinuedProducts()
    {
        // 覆盖: includeDiscontinued=true 移除 is_discontinued = false 过滤
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var req = new SearchRequest(
            Q: null, Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: true,
            Page: 1, PageSize: 100);
        var result = await provider.SearchAsync(req);

        // Product1/2/3 + Product4 (已下架)
        Assert.Equal(4, result.Total);
    }

    [Fact]
    public async Task SearchAsync_DimensionFilter_FiltersByD1WithTolerance()
    {
        // 覆盖: d1 尺寸范围 filter (±tolerance)
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        // d1=50, tolerance=0 → 只命中 Product2 (d1_mm=50)
        var req = new SearchRequest(
            Q: null, Type: null,
            D1: 50m, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 0m, IncludeDiscontinued: false,
            Page: 1, PageSize: 100);
        var result = await provider.SearchAsync(req);

        Assert.Equal(1, result.Total);
        Assert.Contains(result.Items, i => i.OemNoDisplay == "MR10002");
    }

    [Fact]
    public async Task SearchAsync_Pagination_RespectsPageAndPageSize()
    {
        // 覆盖: 分页 LIMIT/OFFSET
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var req = new SearchRequest(
            Q: null, Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: false,
            Page: 1, PageSize: 2);
        var result = await provider.SearchAsync(req);

        Assert.Equal(3, result.Total);
        Assert.Equal(2, result.Items.Count());
        Assert.Equal(2, result.TotalPages);
    }

    [Fact]
    public async Task AggregateSearchAsync_NoQ_ReturnsAllWithOemListAndMachineList()
    {
        // 覆盖: AggregateSearchAsync 聚合搜索 + OEM 3 列表 + 机型列表 JSON 解析
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var req = new AggregateSearchRequest(
            Q: null, Page: 1, PageSize: 100,
            Tolerance: 5m, IncludeDiscontinued: false,
            MachineCategory: null, Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null);
        var result = await provider.AggregateSearchAsync(req);

        Assert.Equal(3, result.Total);
        Assert.Equal(3, result.Hits.Count);
        // Product1 应有 1 个 OEM 3 + 1 个机型
        var p1 = result.Hits.First(h => h.Mr1 == "MR10001");
        Assert.Single(p1.OemList);
        Assert.Equal("Bosch", p1.OemList[0].OemBrand);
        Assert.Single(p1.MachineList);
        Assert.Equal("Caterpillar", p1.MachineList[0].MachineBrand);
    }

    [Fact]
    public async Task PublicAggregateSearch_MeiliCommunicationFailure_FallsBackToPostgres()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        using var meiliHandler = new ThrowingMeiliHandler(
            new MeilisearchCommunicationError("Meili unavailable", new HttpRequestException("connection failed")));
        var meili = new MeiliSearchProvider(
            Options.Create(new MeiliSearchOptions
            {
                Endpoint = "http://127.0.0.1:7700",
                TimeoutMs = 250
            }),
            NullLogger<MeiliSearchProvider>.Instance,
            db,
            meiliHandler);
        var postgres = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);
        var controller = new PublicSearchController(
            db,
            NullLogger<PublicSearchController>.Instance,
            meili,
            postgres,
            new MemoryCache(new MemoryCacheOptions()),
            new PublicAggregateResponseCache(),
            new EnrichmentCache());

        var action = await controller.Aggregate(
            new AggregateSearchRequest(Q: "BOSCH-001", Page: 1, PageSize: 20),
            CancellationToken.None);

        // 2026-12-08: 聚合响应改为「预序列化字节 + FileContentResult」直写
        //   (省掉每请求的 DTO 投影/JSON 序列化/图片回填, 并用 Content-Length 取代 chunked),
        //   因此断言对象从 OkObjectResult 变成 FileContentResult, 且 JSON 字段名是真实线缆格式 (camelCase)。
        var file = Assert.IsType<Microsoft.AspNetCore.Mvc.FileContentResult>(action);
        using var response = JsonDocument.Parse(file.FileContents!);
        Assert.Equal(1, response.RootElement.GetProperty("total").GetInt64());
        var hit = Assert.Single(response.RootElement.GetProperty("hits").EnumerateArray());
        Assert.Contains("BOSCH-001", hit.GetProperty("oemList").ToString());
    }

    [Fact]
    public async Task PublicAggregateSearch_ResponseCache_SameQueryReturnsIdenticalBytes()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        using var meiliHandler = new ThrowingMeiliHandler(
            new MeilisearchCommunicationError("Meili unavailable", new HttpRequestException("connection failed")));
        var meili = new MeiliSearchProvider(
            Options.Create(new MeiliSearchOptions { Endpoint = "http://127.0.0.1:7700", TimeoutMs = 250 }),
            NullLogger<MeiliSearchProvider>.Instance,
            db,
            meiliHandler);
        var postgres = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);
        // 共用一个 PublicAggregateResponseCache 才能验证命中路径
        var publicCache = new PublicAggregateResponseCache();
        var controller = new PublicSearchController(
            db,
            NullLogger<PublicSearchController>.Instance,
            meili,
            postgres,
            new MemoryCache(new MemoryCacheOptions()),
            publicCache,
            new EnrichmentCache());

        var req = new AggregateSearchRequest(Q: "BOSCH-001", Page: 1, PageSize: 20);
        var first = Assert.IsType<Microsoft.AspNetCore.Mvc.FileContentResult>(
            await controller.Aggregate(req, CancellationToken.None));
        var second = Assert.IsType<Microsoft.AspNetCore.Mvc.FileContentResult>(
            await controller.Aggregate(req, CancellationToken.None));

        // 命中缓存 → 字节完全一致 (缓存的是最终响应体, 不是重新序列化)
        Assert.Equal(first.FileContents, second.FileContents);
    }

    [Fact]
    public async Task PublicAggregateSearch_ResponseCache_DifferentQueryDoesNotCollide()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        using var meiliHandler = new ThrowingMeiliHandler(
            new MeilisearchCommunicationError("Meili unavailable", new HttpRequestException("connection failed")));
        var meili = new MeiliSearchProvider(
            Options.Create(new MeiliSearchOptions { Endpoint = "http://127.0.0.1:7700", TimeoutMs = 250 }),
            NullLogger<MeiliSearchProvider>.Instance,
            db,
            meiliHandler);
        var postgres = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);
        var publicCache = new PublicAggregateResponseCache();
        var controller = new PublicSearchController(
            db,
            NullLogger<PublicSearchController>.Instance,
            meili,
            postgres,
            new MemoryCache(new MemoryCacheOptions()),
            publicCache,
            new EnrichmentCache());

        var a = Assert.IsType<Microsoft.AspNetCore.Mvc.FileContentResult>(
            await controller.Aggregate(new AggregateSearchRequest(Q: "BOSCH-001", Page: 1, PageSize: 20), CancellationToken.None));
        var b = Assert.IsType<Microsoft.AspNetCore.Mvc.FileContentResult>(
            await controller.Aggregate(new AggregateSearchRequest(Q: "BOSCH-001", Page: 1, PageSize: 1), CancellationToken.None));

        // 缓存键必须含全部筛选入参 (pageSize 不同 → 不能串响应)
        Assert.NotEqual(a.FileContents, b.FileContents);
    }

    [Fact]
    public async Task PublicAggregateSearch_ClientCancellation_DoesNotFallbackToPostgres()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        using var requestCancellation = new CancellationTokenSource();
        using var meiliHandler = new CancelingMeiliHandler(requestCancellation);
        var meili = new MeiliSearchProvider(
            Options.Create(new MeiliSearchOptions { Endpoint = "http://127.0.0.1:7700" }),
            NullLogger<MeiliSearchProvider>.Instance,
            db,
            meiliHandler);
        var postgres = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);
        var controller = new PublicSearchController(
            db,
            NullLogger<PublicSearchController>.Instance,
            meili,
            postgres,
            new MemoryCache(new MemoryCacheOptions()),
            new PublicAggregateResponseCache(),
            new EnrichmentCache());

        var exception = await Record.ExceptionAsync(() => controller.Aggregate(
            new AggregateSearchRequest(Q: "BOSCH-001", Page: 1, PageSize: 20),
            requestCancellation.Token));

        Assert.True(requestCancellation.IsCancellationRequested);
        Assert.IsAssignableFrom<OperationCanceledException>(exception);
    }

    [Fact]
    public async Task MeiliAggregateBoostQueries_PropagateClientCancellation()
    {
        if (!IsEnabled) return;

        await using var whitelistDb = CreateDbContext();
        var whitelistProvider = new MeiliSearchProvider(
            Options.Create(new MeiliSearchOptions { Endpoint = "http://127.0.0.1:7700" }),
            NullLogger<MeiliSearchProvider>.Instance,
            whitelistDb);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var whitelistTask = (Task<List<AggregateSearchHit>>)typeof(MeiliSearchProvider)
            .GetMethod("LoadWhitelistBoostHitsAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(whitelistProvider, new object[] { "bosch", cancellation.Token })!;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await whitelistTask);

        await using var exactOemDb = CreateDbContext();
        var exactOemProvider = new MeiliSearchProvider(
            Options.Create(new MeiliSearchOptions { Endpoint = "http://127.0.0.1:7700" }),
            NullLogger<MeiliSearchProvider>.Instance,
            exactOemDb);
        var exactOemTask = (Task<List<AggregateSearchHit>>)typeof(MeiliSearchProvider)
            .GetMethod("LoadOemExactBoostHitsAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(exactOemProvider, new object[] { "bosch123", cancellation.Token })!;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await exactOemTask);
    }

    [Theory]
    [InlineData("SH56212")]
    [InlineData("SH 56212")]
    [InlineData("SH-56212")]
    public async Task LoadOemExactBoostHitsAsync_MatchesNormalizedPrimaryOem2(string query)
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var product = await db.Products.SingleAsync(p => p.Mr1 == "MR10001");
        product.Oem2 = "SH 56212";
        await db.SaveChangesAsync();

        var provider = new MeiliSearchProvider(
            Options.Create(new MeiliSearchOptions { Endpoint = "http://127.0.0.1:7700" }),
            NullLogger<MeiliSearchProvider>.Instance,
            db);
        var search = (Task<List<AggregateSearchHit>>)typeof(MeiliSearchProvider)
            .GetMethod("LoadOemExactBoostHitsAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(provider, new object[] { query, CancellationToken.None })!;

        var hit = Assert.Single(await search);
        Assert.Equal(product.Id, hit.ProductId);
        Assert.Equal("SH 56212", hit.Oem2);
    }

    [Fact]
    public async Task LoadOemExactBoostHitsAsync_UsesIndexableUnionForOem3AndOem2()
    {
        if (!IsEnabled) return;

        var sqlCapture = new SqlCommandCaptureInterceptor();
        var options = new DbContextOptionsBuilder<ProductDbContext>()
            .UseNpgsql(ConnectionString)
            .AddInterceptors(sqlCapture)
            .Options;
        await using var db = new ProductDbContext(options);
        await SeedTestDataAsync(db);
        var product = await db.Products.SingleAsync(p => p.Mr1 == "MR10001");
        product.Oem2 = "BOSCH-001";
        await db.SaveChangesAsync();
        sqlCapture.Commands.Clear();

        var provider = new MeiliSearchProvider(
            Options.Create(new MeiliSearchOptions { Endpoint = "http://127.0.0.1:7700" }),
            NullLogger<MeiliSearchProvider>.Instance,
            db);
        var search = (Task<List<AggregateSearchHit>>)typeof(MeiliSearchProvider)
            .GetMethod("LoadOemExactBoostHitsAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(provider, new object[] { "BOSCH001", CancellationToken.None })!;

        var hit = Assert.Single(await search);
        Assert.Equal(product.Id, hit.ProductId);
        Assert.Contains(sqlCapture.Commands, sql => sql.Contains("UNION", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(sqlCapture.Commands, sql =>
            sql.Contains("oem_no_3", StringComparison.OrdinalIgnoreCase)
            && sql.Contains("oem_2", StringComparison.OrdinalIgnoreCase)
            && sql.Contains(" OR ", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task LoadOemExactBoostHitsAsync_ContinuesToMatchCrossReferenceOem3()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var product = await db.Products.SingleAsync(p => p.Mr1 == "MR10001");
        var provider = new MeiliSearchProvider(
            Options.Create(new MeiliSearchOptions { Endpoint = "http://127.0.0.1:7700" }),
            NullLogger<MeiliSearchProvider>.Instance,
            db);
        var search = (Task<List<AggregateSearchHit>>)typeof(MeiliSearchProvider)
            .GetMethod("LoadOemExactBoostHitsAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(provider, new object[] { "BOSCH001", CancellationToken.None })!;

        var hit = Assert.Single(await search);
        Assert.Equal(product.Id, hit.ProductId);
        Assert.Equal("BOSCH-001", Assert.Single(hit.OemList).OemNo3);
    }

    [Fact]
    public async Task LoadOemExactBoostHitsAsync_MatchesPrimaryOem2WhenMr1IsEmpty()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var product = await db.Products.SingleAsync(p => p.Mr1 == "MR10001");
        product.Mr1 = null;
        product.Oem2 = "SH 56212";
        await db.SaveChangesAsync();

        var provider = new MeiliSearchProvider(
            Options.Create(new MeiliSearchOptions { Endpoint = "http://127.0.0.1:7700" }),
            NullLogger<MeiliSearchProvider>.Instance,
            db);
        var search = (Task<List<AggregateSearchHit>>)typeof(MeiliSearchProvider)
            .GetMethod("LoadOemExactBoostHitsAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(provider, new object[] { "SH56212", CancellationToken.None })!;

        var hit = Assert.Single(await search);
        Assert.Equal(product.Id, hit.ProductId);
        Assert.Equal(string.Empty, hit.Mr1);
        Assert.Equal("SH 56212", hit.Oem2);
    }

    [Fact]
    public async Task AggregateSearchAsync_IncludesExactOemSupplementInHitsAndTotal()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var product = await db.Products.SingleAsync(p => p.Mr1 == "MR10001");
        product.Mr1 = null;
        product.Oem2 = "SH 56212";
        await db.SaveChangesAsync();

        using var meiliHandler = new StaticMeiliHandler("""
            {"hits":[],"query":"SH56212","processingTimeMs":1,"limit":20,"offset":0,"estimatedTotalHits":0,"facetDistribution":{}}
            """);
        var provider = new MeiliSearchProvider(
            Options.Create(new MeiliSearchOptions { Endpoint = "http://127.0.0.1:7700" }),
            NullLogger<MeiliSearchProvider>.Instance,
            db,
            meiliHandler);

        var result = await provider.AggregateSearchAsync(new AggregateSearchRequest(
            Q: "SH56212", Page: 1, PageSize: 20));

        var hit = Assert.Single(result.Hits);
        Assert.Equal(product.Id, hit.ProductId);
        Assert.Equal("SH 56212", hit.Oem2);
        Assert.Equal(1, result.Total);
    }

    [Theory]
    [InlineData("SH56212")]
    [InlineData("SH 56212")]
    [InlineData("SH-56212")]
    public async Task AggregateSearchAsync_SeparatorVariantsUseSameCompactMeiliQuery(string query)
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var product = await db.Products.SingleAsync(p => p.Mr1 == "MR10001");
        product.Mr1 = null;
        product.Oem2 = "SH 56212";
        await db.SaveChangesAsync();

        var hasSeparators = query.Any(c => !char.IsAsciiLetterOrDigit(c));
        var meiliResponse = hasSeparators ? """
            {"hits":[{"id":999999,"mr_1":"FUZZY","oem_2":"UNRELATED 999","is_published":true,"is_discontinued":false}],"query":"SH-56212","processingTimeMs":1,"limit":20,"offset":0,"estimatedTotalHits":1000,"facetDistribution":{}}
            """ : """
            {"hits":[],"processingTimeMs":1,"limit":20,"offset":0,"estimatedTotalHits":0,"facetDistribution":{}}
            """;
        using var meiliHandler = new StaticMeiliHandler(meiliResponse, broadQuery: hasSeparators ? query : null);
        var provider = new MeiliSearchProvider(
            Options.Create(new MeiliSearchOptions { Endpoint = "http://127.0.0.1:7700" }),
            NullLogger<MeiliSearchProvider>.Instance,
            db,
            meiliHandler);

        var result = await provider.AggregateSearchAsync(new AggregateSearchRequest(
            Q: query, Page: 1, PageSize: 20));

        var hit = Assert.Single(result.Hits);
        Assert.Equal(product.Id, hit.ProductId);
        Assert.Equal(1, result.Total);
        Assert.Equal("SH56212", meiliHandler.Query);
    }

    [Fact]
    public async Task AggregateSearchAsync_UnmatchedNumericPhrasePreservesOriginalMeiliQuery()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        using var meiliHandler = new StaticMeiliHandler("""
            {"hits":[],"processingTimeMs":1,"limit":20,"offset":0,"estimatedTotalHits":0,"facetDistribution":{}}
            """);
        var provider = new MeiliSearchProvider(
            Options.Create(new MeiliSearchOptions { Endpoint = "http://127.0.0.1:7700" }),
            NullLogger<MeiliSearchProvider>.Instance,
            db,
            meiliHandler);

        await provider.AggregateSearchAsync(new AggregateSearchRequest(
            Q: "Hydraulic Filter 12345", Page: 1, PageSize: 20));

        Assert.Equal("Hydraulic Filter 12345", meiliHandler.Query);
    }

    private sealed class SqlCommandCaptureInterceptor : DbCommandInterceptor
    {
        public List<string> Commands { get; } = new();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }

    [Fact]
    public async Task AggregateSearchAsync_HidesSoftDeletedBrandFromFiltersAndOemList()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        db.XrefOemBrands.Add(new XrefOemBrand { Brand = "Bosch", DeletedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var unfiltered = await provider.AggregateSearchAsync(new AggregateSearchRequest(
            Q: null, Page: 1, PageSize: 100, Tolerance: 5m, IncludeDiscontinued: false,
            MachineCategory: null, Type: null, D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null, D7Thread: null, D8Thread: null));
        var product = Assert.Single(unfiltered.Hits.Where(hit => hit.Mr1 == "MR10001"));
        Assert.DoesNotContain(product.OemList, item => item.OemBrand == "Bosch");

        var byDisabledBrand = await provider.AggregateSearchAsync(new AggregateSearchRequest(
            Q: null, Page: 1, PageSize: 100, Tolerance: 5m, IncludeDiscontinued: false,
            MachineCategory: null, Type: null, D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null, D7Thread: null, D8Thread: null,
            OemBrand: "Bosch"));
        Assert.Empty(byDisabledBrand.Hits);

        var byDisabledBrandKeyword = await provider.SearchAsync(new SearchRequest(
            Q: "Bosch", Type: null, D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null, D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: false, Page: 1, PageSize: 100));
        Assert.Empty(byDisabledBrandKeyword.Items);
    }

    [Fact]
    public async Task AggregateSearchAsync_MachineCategoryFilter_FiltersByCategory()
    {
        // 覆盖: 机型分类过滤 (聚合搜索独有, base filter 追加 EXISTS machine_category)
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var req = new AggregateSearchRequest(
            Q: null, Page: 1, PageSize: 100,
            Tolerance: 5m, IncludeDiscontinued: false,
            MachineCategory: "construction", Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null);
        var result = await provider.AggregateSearchAsync(req);

        // 只 Product1 的 machine_category='construction' 命中 (Product4 已下架被排除)
        Assert.Equal(1, result.Total);
        Assert.Equal("MR10001", result.Hits[0].Mr1);
    }

    [Fact]
    public async Task AggregateSearchAsync_EightFieldFilters_RequireMatchingRelatedRows()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var result = await provider.AggregateSearchAsync(new AggregateSearchRequest(
            Q: null,
            Page: 1,
            PageSize: 20,
            OemBrand: "Bosch",
            OemNo3: "BOSCH-001",
            MachineBrand: "Caterpillar",
            MachineModel: "CAT-320"));

        Assert.Equal(1, result.Total);
        Assert.Single(result.Hits);
        Assert.Equal("MR10001", result.Hits[0].Mr1);
    }

    [Fact]
    public async Task SearchAsync_OemNumberQuery_IgnoresSeparatorsAndKeepsOriginalDisplayValue()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var result = await provider.SearchAsync(new SearchRequest(
            Q: "BOSCH001", Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: false,
            Page: 1, PageSize: 20));

        Assert.Contains(result.Items, item => item.OemNoDisplay == "MR10001");
    }

    [Fact]
    public async Task AggregateSearchAsync_OemNo3Filter_IgnoresSeparators()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var result = await provider.AggregateSearchAsync(new AggregateSearchRequest(
            Q: null, Page: 1, PageSize: 20, OemNo3: "BOSCH001"));

        Assert.Single(result.Hits);
        Assert.Equal("MR10001", result.Hits[0].Mr1);
        Assert.Equal("BOSCH-001", result.Hits[0].OemList.Single().OemNo3);
    }

    [Fact]
    public async Task PublicBatchOem_AcceptsSeparatorVariants_AndPreservesInputAndStoredValue()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var controller = new PublicSearchController(
            db,
            NullLogger<PublicSearchController>.Instance,
            meili: null!,
            pg: null!,
            new MemoryCache(new MemoryCacheOptions()),
            new PublicAggregateResponseCache(),
            new EnrichmentCache());

        var action = await controller.BatchOem(
            new BatchOemRequest(new List<string> { "BOSCH001", "BOSCH 001", "BOSCH-001" }),
            CancellationToken.None);

        var ok = Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(action);
        var response = Assert.IsType<BatchOemResponse>(ok.Value);
        Assert.Equal(3, response.Hits);
        Assert.All(response.Results, item => Assert.True(item.Hit));
        Assert.Equal(new[] { "BOSCH001", "BOSCH 001", "BOSCH-001" }, response.Results.Select(x => x.Oem));
        Assert.All(response.Results, item => Assert.Equal("OEM-X", item.Oem2));
        Assert.Single(response.Results.Select(x => x.ProductId).Distinct());
    }

    [Fact]
    public async Task PublicEightFieldSearch_OemNo3AcceptsAlternateSeparators()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var controller = new PublicSearchController(
            db,
            NullLogger<PublicSearchController>.Instance,
            meili: null!,
            pg: null!,
            new MemoryCache(new MemoryCacheOptions()),
            new PublicAggregateResponseCache(),
            new EnrichmentCache());

        var action = await controller.EightField(
            oemBrand: null, oemNo2: null, oemNo3: "BOSCH001",
            machineBrand: null, machineModel: null, modelName: null,
            engineBrand: null, engineType: null, fuzzy: null,
            page: 1, pageSize: 20, ct: CancellationToken.None);

        var ok = Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(action);
        var response = Assert.IsType<PublicEightResponse>(ok.Value);
        Assert.Equal(1, response.Total);
        Assert.Equal("BOSCH-001", Assert.Single(response.Items).OemNoDisplay);
    }

    [Fact]
    public async Task PublicEightFieldSearch_OemNo2AcceptsAlternateSeparators()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var controller = new PublicSearchController(
            db,
            NullLogger<PublicSearchController>.Instance,
            meili: null!,
            pg: null!,
            new MemoryCache(new MemoryCacheOptions()),
            new PublicAggregateResponseCache(),
            new EnrichmentCache());

        var action = await controller.EightField(
            oemBrand: null, oemNo2: "OEMX", oemNo3: null,
            machineBrand: null, machineModel: null, modelName: null,
            engineBrand: null, engineType: null, fuzzy: null,
            page: 1, pageSize: 20, ct: CancellationToken.None);

        var response = Assert.IsType<PublicEightResponse>(Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(action).Value);
        Assert.Equal(1, response.Total);
        var hit = Assert.Single(response.Items);
        Assert.Equal("MR10001", await db.Products.Where(p => p.Id == hit.Id).Select(p => p.Mr1).SingleAsync());
    }

    [Fact]
    public async Task PublicEightFieldFuzzy_OemNumberAcceptsAlternateSeparators()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var controller = new PublicSearchController(
            db,
            NullLogger<PublicSearchController>.Instance,
            meili: null!,
            pg: null!,
            new MemoryCache(new MemoryCacheOptions()),
            new PublicAggregateResponseCache(),
            new EnrichmentCache());

        var action = await controller.EightField(
            oemBrand: null, oemNo2: null, oemNo3: null,
            machineBrand: null, machineModel: null, modelName: null,
            engineBrand: null, engineType: null, fuzzy: "BOSCH001",
            page: 1, pageSize: 20, ct: CancellationToken.None);

        var response = Assert.IsType<PublicEightResponse>(Assert.IsType<Microsoft.AspNetCore.Mvc.OkObjectResult>(action).Value);
        Assert.Equal(1, response.Total);
        Assert.Equal("BOSCH-001", Assert.Single(response.Items).OemNoDisplay);
    }

    [Fact]
    public async Task SearchAsync_OemOnlySeparatorQuery_DoesNotMatchEveryRecord()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var result = await provider.SearchAsync(new SearchRequest(
            Q: "---", Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: false,
            Page: 1, PageSize: 20));

        Assert.Equal(0, result.Total);
    }

    [Fact]
    public async Task SearchAsync_QWithSpecialCharacters_EscapesLikePattern()
    {
        // 覆盖: q 含 LIKE 特殊字符 (%, _, \) 时正确转义, 不破坏 SQL
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        // % 和 _ 是 LIKE 通配符, 应被转义为字面量
        var req = new SearchRequest(
            Q: "100%_spec", Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: false,
            Page: 1, PageSize: 100);
        var result = await provider.SearchAsync(req);

        // 无匹配 (无产品含字面量 '100%_spec'), 但 SQL 应能正常执行不报错
        Assert.Equal(0, result.Total);
    }

    [Fact]
    public async Task SearchAsync_QExceedingMaxTokens_TruncatesToEightTokens()
    {
        // 覆盖 (V24-F97 v29-1, spec 28.3 P2 候选 1): q token 数量超过 8 上限时, 截断为前 8 个
        //   WHY 防御性兜底: v28-5/v28-3 验证 1-5 token 退化可控, 但 6+ token 缺乏压测数据
        //     极端场景 (20+ token 恶意搜索) 可能触发 INTERSECT HashSetOp Append 退化
        //   验证点:
        //     1. 10 个相同 token "Alpha" 截断为 8 个, 等价于 1 token "Alpha" 的 INTERSECT
        //     2. SQL 不报错, 返回 Product1 (product_name_1='Alpha Filter' 命中)
        //     3. 与 1 token "Alpha" 结果一致 (INTERSECT 相同集合 = 单个集合)
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        // 10 个 token (超出 8 上限), 全部为 "Alpha" → 截断为 8 个 "Alpha"
        var q10 = "Alpha Alpha Alpha Alpha Alpha Alpha Alpha Alpha Alpha Alpha";
        var req10 = new SearchRequest(
            Q: q10, Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: false,
            Page: 1, PageSize: 100);
        var result10 = await provider.SearchAsync(req10);

        // 期望: Product1 命中 (与单 token "Alpha" 等价)
        Assert.Equal(1, result10.Total);
        Assert.Contains(result10.Items, i => i.OemNoDisplay == "MR10001");

        // 对照组: 单 token "Alpha" 结果
        var req1 = new SearchRequest(
            Q: "Alpha", Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: false,
            Page: 1, PageSize: 100);
        var result1 = await provider.SearchAsync(req1);

        // 截断后 10 token 与 1 token 结果一致 (INTERSECT 相同集合 = 单个集合)
        Assert.Equal(result1.Total, result10.Total);
    }

    [Fact]
    public async Task SearchAsync_QWithExactlyEightTokens_DoesNotTruncate()
    {
        // 覆盖 (V24-F97 v29-1): 边界值 8 token 不截断, 正常 INTERSECT
        //   8 个 token 全部 "Alpha" → INTERSECT 8 个相同集合 = 单个集合 → Product1 命中
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        await SeedTestDataAsync(db);
        var provider = new PostgresSearchProvider(db, NullLogger<PostgresSearchProvider>.Instance);

        var q8 = "Alpha Alpha Alpha Alpha Alpha Alpha Alpha Alpha";
        var req = new SearchRequest(
            Q: q8, Type: null,
            D1: null, D2: null, D3: null,
            H1: null, H2: null, H3: null,
            D7Thread: null, D8Thread: null,
            Tolerance: 5m, IncludeDiscontinued: false,
            Page: 1, PageSize: 100);
        var result = await provider.SearchAsync(req);

        // 8 token (恰好上限, 不截断), INTERSECT 8 个相同集合 = 单个集合
        Assert.Equal(1, result.Total);
        Assert.Contains(result.Items, i => i.OemNoDisplay == "MR10001");
    }

    /// <summary>
    /// 种子测试数据: 4 个产品 (3 上架 + 1 下架), 每产品配 1 个 xref + 1 个 machine
    ///   Product1 (MR10001): bearing, Alpha Filter, xref Bosch, machine Caterpillar (construction)
    ///   Product2 (MR10002): filter, Beta Filter, d1_mm=50, xref Denso, machine Komatsu (industrial)
    ///   Product3 (MR10003): bearing, Gamma Filter, xref NGK, machine Hitachi (commercial)
    ///   Product4 (MR10004): 下架, Delta Filter, xref Bosch, machine Caterpillar
    /// </summary>
    private async Task SeedTestDataAsync(ProductDbContext db)
    {
        // WHY 显式列举字段: 避免新增字段时漏种子
        // WHY 不硬编码 ProductId: TRUNCATE RESTART IDENTITY 后实际 Id 由 PG 分配 (可能非 1-4)
        //   用 navigation property 关联, EF Core 自动设置 ProductId
        // WHY MR1 用纯字母数字 (无连字符): chk_mr_1_format 约束要求 1-10 位 [A-Za-z0-9]
        var p1 = new Product
        {
            Mr1 = "MR10001", OemNoDisplay = "MR10001", OemNoNormalized = "001",
            ProductName1 = "Alpha Filter", ProductName2 = "Alpha Premium", Oem2 = "OEM-A",
            Type = "bearing", IsPublished = true, IsDiscontinued = false,
            D1Mm = 10m, D2Mm = 20m, H1Mm = 5m,
            Remark = "Alpha series bearing", UpdatedAt = DateTime.UtcNow
        };
        var p2 = new Product
        {
            Mr1 = "MR10002", OemNoDisplay = "MR10002", OemNoNormalized = "002",
            ProductName1 = "Beta Filter", ProductName2 = "Beta Standard", Oem2 = "OEM-B",
            Type = "filter", IsPublished = true, IsDiscontinued = false,
            D1Mm = 50m, D2Mm = 60m, H1Mm = 15m,
            Remark = "Beta series filter", UpdatedAt = DateTime.UtcNow.AddSeconds(-1)
        };
        var p3 = new Product
        {
            Mr1 = "MR10003", OemNoDisplay = "MR10003", OemNoNormalized = "003",
            ProductName1 = "Gamma Filter", ProductName2 = "Gamma Plus", Oem2 = "OEM-C",
            Type = "bearing", IsPublished = true, IsDiscontinued = false,
            D1Mm = 30m, D2Mm = 40m, H1Mm = 10m,
            Remark = "Gamma series bearing", UpdatedAt = DateTime.UtcNow.AddSeconds(-2)
        };
        var p4 = new Product
        {
            Mr1 = "MR10004", OemNoDisplay = "MR10004", OemNoNormalized = "004",
            ProductName1 = "Delta Filter", ProductName2 = "Delta Plus", Oem2 = "OEM-D",
            Type = "bearing", IsPublished = true, IsDiscontinued = true,  // 下架
            D1Mm = 30m, D2Mm = 40m, H1Mm = 10m,
            Remark = "Delta series discontinued", UpdatedAt = DateTime.UtcNow.AddSeconds(-3)
        };
        db.Products.AddRange(p1, p2, p3, p4);

        // WHY 先 SaveChanges: 让 PG 分配 product.Id, 再用实际 Id 关联 xref / machine
        await db.SaveChangesAsync();

        db.CrossReferences.AddRange(
            new CrossReference
            {
                ProductId = p1.Id, OemBrand = "Bosch", OemNo3 = "BOSCH-001", Oem2 = "OEM-X",
                IsPublished = true, IsDiscontinued = false, SortOrder = 0
            },
            new CrossReference
            {
                ProductId = p2.Id, OemBrand = "Denso", OemNo3 = "DENSO-002", Oem2 = "OEM-Y",
                IsPublished = true, IsDiscontinued = false, SortOrder = 0
            },
            new CrossReference
            {
                ProductId = p3.Id, OemBrand = "NGK", OemNo3 = "NGK-003", Oem2 = "OEM-Z",
                IsPublished = true, IsDiscontinued = false, SortOrder = 0
            },
            new CrossReference
            {
                ProductId = p4.Id, OemBrand = "Bosch", OemNo3 = "BOSCH-004", Oem2 = "OEM-W",
                IsPublished = true, IsDiscontinued = false, SortOrder = 0
            }
        );

        db.MachineApplications.AddRange(
            new MachineApplication
            {
                ProductId = p1.Id, MachineBrand = "Caterpillar", MachineModel = "CAT-320",
                MachineCategory = "construction"
            },
            new MachineApplication
            {
                ProductId = p2.Id, MachineBrand = "Komatsu", MachineModel = "PC200",
                MachineCategory = "industrial"
            },
            new MachineApplication
            {
                ProductId = p3.Id, MachineBrand = "Hitachi", MachineModel = "ZX200",
                MachineCategory = "commercial"
            },
            new MachineApplication
            {
                ProductId = p4.Id, MachineBrand = "Caterpillar", MachineModel = "CAT-320",
                MachineCategory = "construction"
            }
        );

        await db.SaveChangesAsync();
    }

    private sealed class ThrowingMeiliHandler(Exception exception) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
            => Task.FromException<HttpResponseMessage>(exception);
    }

    private sealed class CancelingMeiliHandler(CancellationTokenSource requestCancellation) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            requestCancellation.Cancel();
            return Task.FromException<HttpResponseMessage>(
                new MeilisearchCommunicationError("Meili request canceled", new HttpRequestException("connection closed")));
        }
    }

    private sealed class StaticMeiliHandler(string responseJson, string? broadQuery = null) : HttpMessageHandler
    {
        public string? Query { get; private set; }

        private readonly string _responseJson = responseJson;
        private readonly string? _broadQuery = broadQuery;

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Content is not null)
            {
                using var body = System.Text.Json.JsonDocument.Parse(
                    await request.Content.ReadAsStringAsync(cancellationToken));
                if (body.RootElement.TryGetProperty("q", out var query))
                    Query = query.GetString();
            }

            var responseJsonToSend = _broadQuery is not null
                ? string.Equals(Query, _broadQuery, StringComparison.Ordinal)
                    ? _responseJson
                    : """{"hits":[],"processingTimeMs":1,"limit":20,"offset":0,"estimatedTotalHits":0,"facetDistribution":{}}"""
                : _responseJson;

            return new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(responseJsonToSend, System.Text.Encoding.UTF8, "application/json")
            };
        }
    }
}
