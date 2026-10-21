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
}
