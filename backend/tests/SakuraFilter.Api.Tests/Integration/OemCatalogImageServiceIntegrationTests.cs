using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Moq;
using Npgsql;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.Interfaces;
using Xunit;
using Xunit.Abstractions;

namespace SakuraFilter.Api.Tests.Integration;

[Trait("Category", "Integration")]
[Collection("PgSequential")]
public sealed class OemCatalogImageServiceIntegrationTests
{
    private readonly ITestOutputHelper _output;
    private readonly string? _connectionString;

    public OemCatalogImageServiceIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
        var configuredConnectionString = Environment.GetEnvironmentVariable("PG_TEST_CONNECTION_STRING");
        if (!string.IsNullOrWhiteSpace(configuredConnectionString))
        {
            var builder = new NpgsqlConnectionStringBuilder(configuredConnectionString);
            if (builder.Database == "sakurafilter_int_tests")
                _connectionString = configuredConnectionString;
        }
    }

    [Fact]
    public async Task UploadReplaceListAndDelete_UsesCatalogProductAnchoredByOemNo1()
    {
        if (_connectionString is null) { _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests"); return; }

        var oemNo1 = $"E2E{Guid.NewGuid():N}"[..16];
        var batchId = await CreateCatalogProductAsync(oemNo1);
        var storage = CreateStorageMock();
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        var sut = new OemCatalogImageService(
            dataSource, storage.Object, CreateConfig());

        try
        {
            await using var first = new MemoryStream(PngSignature());
            var uploaded = await sut.UploadAsync($"{oemNo1[..4]} {oemNo1[4..]}", 1, first, "image/png", "tester", default);
            uploaded.ImageKey.Should().StartWith($"catalog-products/{oemNo1.ToUpperInvariant()}/1.png");

            await using var replacement = new MemoryStream(PngSignature().Concat(new byte[] { 1, 2, 3 }).ToArray());
            var replaced = await sut.UploadAsync(oemNo1, 1, replacement, "image/png", "tester-2", default);
            replaced.SizeBytes.Should().Be(11);

            var listed = await sut.ListAsync(oemNo1, default);
            listed.Should().ContainSingle();
            listed[0].UploadedBy.Should().Be("tester-2");
            listed[0].ImageKey.Should().Be(replaced.ImageKey);
            listed[0].ImageUrl.Should().Be($"https://images.test/{replaced.ImageKey}");

            // 覆盖: 未配置公开直链（R2 无自定义域）时必须回退 API 代理路径，
            //   禁止返回带签名、1 小时过期的预签名地址（前端会长引用导致裂图）。
            var proxyStorage = new Mock<IObjectStorage>();
            proxyStorage.Setup(s => s.GetPublicUrl(It.IsAny<string>())).Returns((string?)null);
            var proxySut = new OemCatalogImageService(dataSource, proxyStorage.Object, CreateConfig());
            var proxied = await proxySut.ListAsync(oemNo1, default);
            proxied.Should().ContainSingle();
            proxied[0].ImageUrl.Should().Be($"/api/public/images/{replaced.ImageKey}");

            await sut.DeleteAsync(oemNo1, 1, default);
            (await sut.ListAsync(oemNo1, default)).Should().BeEmpty();
            storage.Verify(s => s.UploadAsync(It.IsAny<string>(), It.IsAny<Stream>(), "image/png", It.IsAny<CancellationToken>()), Times.Exactly(2));
            storage.Verify(s => s.DeleteAsync(replaced.ImageKey, It.IsAny<CancellationToken>()), Times.Once);
        }
        finally
        {
            await DeleteCatalogProductAsync(oemNo1, batchId);
        }
    }

    [Fact]
    public async Task UploadAsync_UnknownOemNo1_ThrowsNotFoundWithoutWritingObject()
    {
        if (_connectionString is null) { _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests"); return; }

        var storage = CreateStorageMock();
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        var sut = new OemCatalogImageService(
            dataSource, storage.Object, CreateConfig());
        await using var image = new MemoryStream(PngSignature());

        var act = () => sut.UploadAsync($"MISSING{Guid.NewGuid():N}", 1, image, "image/png", "tester", default);

        await act.Should().ThrowAsync<KeyNotFoundException>();
        storage.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ListAsync_UnknownOemNo1_ThrowsNotFound()
    {
        if (_connectionString is null) { _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests"); return; }

        var storage = CreateStorageMock();
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        var sut = new OemCatalogImageService(dataSource, storage.Object, CreateConfig());

        var act = () => sut.ListAsync($"MISSING{Guid.NewGuid():N}", default);

        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task UploadAsync_DatabaseWriteFails_CleansUpNewObjectAndKeepsExistingRecord()
    {
        // 覆盖: 阶段 5 失败一致性 — 对象已上传但数据库替换失败时, 新对象被清理且旧记录/旧对象不丢
        if (_connectionString is null) { _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests"); return; }

        var oemNo1 = $"E2E{Guid.NewGuid():N}"[..16];
        var batchId = await CreateCatalogProductAsync(oemNo1);
        var storage = CreateStorageMock();
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        var sut = new OemCatalogImageService(dataSource, storage.Object, CreateConfig());
        try
        {
            await using var original = new MemoryStream(PngSignature());
            var existing = await sut.UploadAsync(oemNo1, 1, original, "image/png", "tester", default);

            await CreateFailingImageWriteTriggerAsync();
            var newKey = $"catalog-products/{oemNo1.ToUpperInvariant()}/1.jpg";
            await using var replacement = new MemoryStream(JpegSignature());
            var act = () => sut.UploadAsync(oemNo1, 1, replacement, "image/jpeg", "tester", default);
            await act.Should().ThrowAsync<PostgresException>();

            storage.Verify(s => s.DeleteAsync(newKey, It.IsAny<CancellationToken>()), Times.Once);
            storage.Verify(s => s.DeleteAsync(existing.ImageKey, It.IsAny<CancellationToken>()), Times.Never);
            var listed = await sut.ListAsync(oemNo1, default);
            listed.Should().ContainSingle();
            listed[0].ImageKey.Should().Be(existing.ImageKey);
        }
        finally
        {
            await DropFailingImageWriteTriggerAsync();
            await DeleteCatalogProductAsync(oemNo1, batchId);
        }
    }

    [Fact]
    public async Task UploadAsync_DatabaseWriteFailsWithoutExistingRow_CleansUpUploadedObject()
    {
        // 覆盖: 阶段 5 失败一致性 — 首次上传数据库失败时不留下孤儿对象与孤儿记录
        if (_connectionString is null) { _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests"); return; }

        var oemNo1 = $"E2E{Guid.NewGuid():N}"[..16];
        var batchId = await CreateCatalogProductAsync(oemNo1);
        var storage = CreateStorageMock();
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        var sut = new OemCatalogImageService(dataSource, storage.Object, CreateConfig());
        try
        {
            await CreateFailingImageWriteTriggerAsync();
            var key = $"catalog-products/{oemNo1.ToUpperInvariant()}/1.png";
            await using var image = new MemoryStream(PngSignature());
            var act = () => sut.UploadAsync(oemNo1, 1, image, "image/png", "tester", default);
            await act.Should().ThrowAsync<PostgresException>();

            storage.Verify(s => s.DeleteAsync(key, It.IsAny<CancellationToken>()), Times.Once);
            (await sut.ListAsync(oemNo1, default)).Should().BeEmpty();
        }
        finally
        {
            await DropFailingImageWriteTriggerAsync();
            await DeleteCatalogProductAsync(oemNo1, batchId);
        }
    }

    [Fact]
    public async Task DeleteAsync_StorageFailure_RemovesDatabaseRecordWithoutThrowing()
    {
        // 覆盖: 阶段 5 失败一致性 — 对象删除失败不抛出, 数据库记录已删除且可重试语义明确
        if (_connectionString is null) { _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests"); return; }

        var oemNo1 = $"E2E{Guid.NewGuid():N}"[..16];
        var batchId = await CreateCatalogProductAsync(oemNo1);
        var storage = CreateStorageMock();
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        var sut = new OemCatalogImageService(dataSource, storage.Object, CreateConfig());
        try
        {
            await using var image = new MemoryStream(PngSignature());
            await sut.UploadAsync(oemNo1, 1, image, "image/png", "tester", default);
            storage.Setup(s => s.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new IOException("storage down"));

            await sut.Invoking(x => x.DeleteAsync(oemNo1, 1, default)).Should().NotThrowAsync();

            (await sut.ListAsync(oemNo1, default)).Should().BeEmpty();
        }
        finally
        {
            await DeleteCatalogProductAsync(oemNo1, batchId);
        }
    }

    [Fact]
    public async Task UploadAsync_ReplacingWithDifferentExtension_DeletesOldObjectNoOrphan()
    {
        // ADR #98 P6: png→jpg 换扩展名替换后, 旧键对象不再被引用, 必须同步删除 (无孤儿对象)
        if (_connectionString is null) { _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests"); return; }

        var oemNo1 = $"E2E{Guid.NewGuid():N}"[..16];
        var batchId = await CreateCatalogProductAsync(oemNo1);
        var storage = CreateStorageMock();
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        var sut = new OemCatalogImageService(dataSource, storage.Object, CreateConfig());
        var pngKey = $"catalog-products/{oemNo1.ToUpperInvariant()}/1.png";
        var jpgKey = $"catalog-products/{oemNo1.ToUpperInvariant()}/1.jpg";
        try
        {
            await using var png = new MemoryStream(PngSignature());
            var first = await sut.UploadAsync(oemNo1, 1, png, "image/png", "tester", default);
            first.ImageKey.Should().Be(pngKey);

            await using var jpg = new MemoryStream(JpegSignature());
            var replaced = await sut.UploadAsync(oemNo1, 1, jpg, "image/jpeg", "tester-2", default);
            replaced.ImageKey.Should().Be(jpgKey);

            // 数据库记录指向新键, 旧键对象被清理 (清理失败仅记日志, 不影响保存)
            storage.Verify(s => s.UploadAsync(jpgKey, It.IsAny<Stream>(), "image/jpeg", It.IsAny<CancellationToken>()), Times.Once);
            storage.Verify(s => s.DeleteAsync(pngKey, It.IsAny<CancellationToken>()), Times.Once);

            var listed = await sut.ListAsync(oemNo1, default);
            listed.Should().ContainSingle();
            listed[0].ImageKey.Should().Be(jpgKey);
        }
        finally
        {
            await DeleteCatalogProductAsync(oemNo1, batchId);
        }
    }

    private async Task CreateFailingImageWriteTriggerAsync()
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            CREATE OR REPLACE FUNCTION public.it_fail_catalog_image_write() RETURNS trigger
            LANGUAGE plpgsql AS $$ BEGIN RAISE EXCEPTION 'injected image write failure'; END $$;
            DROP TRIGGER IF EXISTS it_fail_catalog_image_write ON catalog.oem_product_images;
            CREATE TRIGGER it_fail_catalog_image_write BEFORE INSERT OR UPDATE ON catalog.oem_product_images
            FOR EACH ROW EXECUTE FUNCTION public.it_fail_catalog_image_write();
            """, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task DropFailingImageWriteTriggerAsync()
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            DROP TRIGGER IF EXISTS it_fail_catalog_image_write ON catalog.oem_product_images;
            DROP FUNCTION IF EXISTS public.it_fail_catalog_image_write();
            """, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static Mock<IObjectStorage> CreateStorageMock()
    {
        var storage = new Mock<IObjectStorage>();
        storage.Setup(s => s.UploadAsync(It.IsAny<string>(), It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string key, Stream _, string _, CancellationToken _) => key);
        storage.Setup(s => s.DeleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        storage.Setup(s => s.GetPublicUrl(It.IsAny<string>())).Returns((string key) => $"https://images.test/{key}");
        storage.Setup(s => s.GetUrl(It.IsAny<string>(), It.IsAny<int>())).Returns((string key, int _) => $"https://signed.test/{key}");
        return storage;
    }

    private static IConfiguration CreateConfig()
        => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>()).Build();

    private async Task<long> CreateCatalogProductAsync(string oemNo1)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var batch = new NpgsqlCommand("INSERT INTO staging.import_batches (status) VALUES ('completed') RETURNING id", connection, transaction);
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
        await using var product = new NpgsqlCommand("DELETE FROM catalog.oem_products WHERE oem_no_1_normalized = @oem", connection, transaction);
        product.Parameters.AddWithValue("oem", oemNo1);
        await product.ExecuteNonQueryAsync();
        await using var batch = new NpgsqlCommand("DELETE FROM staging.import_batches WHERE id = @id", connection, transaction);
        batch.Parameters.AddWithValue("id", batchId);
        await batch.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
    }

    private static byte[] PngSignature() => new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    private static byte[] JpegSignature() => new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
}
