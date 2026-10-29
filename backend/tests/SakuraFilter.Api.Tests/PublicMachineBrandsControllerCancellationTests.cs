using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SakuraFilter.Api.Controllers;
using SakuraFilter.Api.Extensions;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.Entities;
using SakuraFilter.Core.DTOs;
using SakuraFilter.Infrastructure.Data;
using Xunit;

namespace SakuraFilter.Api.Tests;

public sealed class PublicMachineBrandsControllerCancellationTests
{
    private sealed class TestProductDbContext : ProductDbContext
    {
        public TestProductDbContext(DbContextOptions<ProductDbContext> options) : base(options) { }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Ignore<AlertRule>();
            modelBuilder.Ignore<AlertHistory>();
            modelBuilder.Ignore<SecurityEvent>();
        }
    }

    [Fact]
    public async Task Catalog_WhenCacheHitAndRequestCanceled_ThrowsOperationCanceledException()
    {
        var options = new DbContextOptionsBuilder<ProductDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new TestProductDbContext(options);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        cache.SetWithSize(
            OemCatalogCacheKeys.PublicMachineCatalog,
            new MachineCatalogDto([]),
            TimeSpan.FromMinutes(30));
        var controller = new PublicMachineBrandsController(
            db, NullLogger<PublicMachineBrandsController>.Instance, cache);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => controller.Catalog(cts.Token));
    }

    [Fact]
    public async Task ProductDetail_WhenCacheHitAndRequestCanceled_ThrowsOperationCanceledException()
    {
        var options = new DbContextOptionsBuilder<ProductDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new TestProductDbContext(options);
        using var cache = new MemoryCache(new MemoryCacheOptions());
        const string oem = "TEST-OEM";
        var cacheKey = $"product-detail:oem:v{OemCatalogCacheKeys.VisibilityGeneration}:{oem}";
        cache.Set<ProductDetailDto?>(cacheKey, null, TimeSpan.FromSeconds(30));
        var service = new ProductDetailService(
            db, adminService: null!, NullLogger<ProductDetailService>.Instance, cache);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.GetByOemAsync(oem, cts.Token));
    }
}
