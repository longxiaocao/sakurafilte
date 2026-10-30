using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.Entities;
using Xunit;

namespace SakuraFilter.Api.Tests.Integration;

[Collection("PgSequential")]
[Trait("Category", "Integration")]
public sealed class ProductDetailServiceOemNormalizationIntegrationTests : PgIntegrationTestBase
{
    [Fact]
    public async Task GetByOemAsync_HyphenatedInput_FindsSpaceSeparatedOem3()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        db.Products.Add(new Product
        {
            Id = 41700,
            OemNoDisplay = "INTERNAL-41700",
            Mr1 = null,
            Type = "oil",
            IsPublished = true,
            IsDiscontinued = false
        });
        db.CrossReferences.Add(new CrossReference
        {
            Id = 41700,
            ProductId = 41700,
            OemBrand = "TEST-BRAND",
            OemNo3 = "SH 56212",
            IsPublished = true,
            IsDiscontinued = false
        });
        await db.SaveChangesAsync();

        var adminService = CreateAdminProductService(db);
        var sut = new ProductDetailService(
            db,
            adminService,
            NullLogger<ProductDetailService>.Instance,
            new MemoryCache(new MemoryCacheOptions()));

        var result = await sut.GetByOemAsync("SH-56212");

        Assert.NotNull(result);
        Assert.Equal(41700, result.Id);
    }

    [Fact]
    public async Task GetByOemAsync_ExactPrimaryOem_TakesPrecedenceOverAnotherProductsCrossReference()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        db.Products.AddRange(
            new Product
            {
                Id = 41704,
                OemNoDisplay = "SH 56212",
                Type = "oil",
                IsPublished = true,
                IsDiscontinued = false
            },
            new Product
            {
                Id = 41705,
                OemNoDisplay = "INTERNAL-41705",
                Type = "oil",
                IsPublished = true,
                IsDiscontinued = false
            });
        db.CrossReferences.Add(new CrossReference
        {
            Id = 41705,
            ProductId = 41705,
            OemBrand = "TEST-BRAND",
            OemNo3 = "SH 56212",
            IsPublished = true,
            IsDiscontinued = false
        });
        await db.SaveChangesAsync();

        var sut = new ProductDetailService(
            db,
            CreateAdminProductService(db),
            NullLogger<ProductDetailService>.Instance,
            new MemoryCache(new MemoryCacheOptions()));

        var result = await sut.GetByOemAsync("SH 56212");

        Assert.NotNull(result);
        Assert.Equal(41704, result.Id);
    }

    [Fact]
    public async Task GetByOemAsync_NormalizedPrimaryOem_TakesPrecedenceOverAnotherProductsCrossReference()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        db.Products.AddRange(
            new Product
            {
                Id = 41706,
                OemNoDisplay = "SH 56212",
                Type = "oil",
                IsPublished = true,
                IsDiscontinued = false
            },
            new Product
            {
                Id = 41707,
                OemNoDisplay = "INTERNAL-41707",
                Type = "oil",
                IsPublished = true,
                IsDiscontinued = false
            });
        db.CrossReferences.Add(new CrossReference
        {
            Id = 41707,
            ProductId = 41707,
            OemBrand = "TEST-BRAND",
            OemNo3 = "SH-56212",
            IsPublished = true,
            IsDiscontinued = false
        });
        await db.SaveChangesAsync();

        var sut = new ProductDetailService(
            db,
            CreateAdminProductService(db),
            NullLogger<ProductDetailService>.Instance,
            new MemoryCache(new MemoryCacheOptions()));

        var result = await sut.GetByOemAsync("SH-56212");

        Assert.NotNull(result);
        Assert.Equal(41706, result.Id);
    }

    [Fact]
    public async Task GetByOemAsync_NormalizedInputMatchingMultipleProducts_ReturnsNull()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        db.Products.AddRange(
            new Product { Id = 41701, OemNoDisplay = "INTERNAL-41701", Type = "oil", IsPublished = true },
            new Product { Id = 41702, OemNoDisplay = "INTERNAL-41702", Type = "oil", IsPublished = true });
        db.CrossReferences.AddRange(
            new CrossReference { Id = 41701, ProductId = 41701, OemBrand = "TEST-A", OemNo3 = "SH 56212", IsPublished = true },
            new CrossReference { Id = 41702, ProductId = 41702, OemBrand = "TEST-B", OemNo3 = "SH-56212", IsPublished = true });
        await db.SaveChangesAsync();

        var sut = new ProductDetailService(
            db,
            CreateAdminProductService(db),
            NullLogger<ProductDetailService>.Instance,
            new MemoryCache(new MemoryCacheOptions()));

        var result = await sut.GetByOemAsync("SH56212");
        var exactResult = await sut.GetByOemAsync("SH 56212");

        Assert.Null(result);
        Assert.NotNull(exactResult);
        Assert.Equal(41701, exactResult.Id);
    }

    [Fact]
    public async Task GetByOemAsync_HidesDisabledBrandAliasAndCrossReference()
    {
        if (!IsEnabled) return;

        await using var db = CreateDbContext();
        db.Products.Add(new Product
        {
            Id = 41703, OemNoDisplay = "INTERNAL41703", Mr1 = null,
            Type = "oil", IsPublished = true, IsDiscontinued = false
        });
        db.CrossReferences.Add(new CrossReference
        {
            Id = 41703, ProductId = 41703, OemBrand = "TEST-DISABLED",
            OemNo3 = "HIDDEN-41703", IsPublished = true, IsDiscontinued = false
        });
        db.XrefOemBrands.Add(new XrefOemBrand { Brand = "TEST-DISABLED", DeletedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var sut = new ProductDetailService(
            db,
            CreateAdminProductService(db),
            NullLogger<ProductDetailService>.Instance,
            new MemoryCache(new MemoryCacheOptions()));

        Assert.Null(await sut.GetByOemAsync("HIDDEN-41703"));
        var visibleByOwnNumber = await sut.GetByOemAsync("INTERNAL41703");
        Assert.NotNull(visibleByOwnNumber);
        Assert.DoesNotContain(visibleByOwnNumber!.CrossReferences, x => x.OemBrand == "TEST-DISABLED");
    }
}
