using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Moq;
using Npgsql;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.Interfaces;
using Xunit;

namespace SakuraFilter.Api.Tests;

public sealed class OemCatalogImageServiceTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public async Task DeleteAsync_InvalidSlot_RejectsBeforeDatabaseAccess(short slot)
    {
        await using var dataSource = new NpgsqlDataSourceBuilder(
            "Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused;Timeout=1").Build();
        var storage = new Mock<IObjectStorage>(MockBehavior.Strict);
        var sut = new OemCatalogImageService(dataSource, storage.Object, new ConfigurationBuilder().Build());

        var act = () => sut.DeleteAsync("SH56212", slot, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("目录图片槽位必须在 1-6 之间");
        storage.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("image/png", "not-a-png")]
    [InlineData("image/jpeg", "not-a-jpeg")]
    [InlineData("image/webp", "not-a-webp")]
    public async Task UploadAsync_ContentTypeDoesNotMatchFileSignature_RejectsBeforeDatabaseAccess(string contentType, string payload)
    {
        await using var dataSource = new NpgsqlDataSourceBuilder(
            "Host=127.0.0.1;Port=1;Database=unused;Username=unused;Password=unused;Timeout=1").Build();
        var storage = new Mock<IObjectStorage>(MockBehavior.Strict);
        var sut = new OemCatalogImageService(dataSource, storage.Object, new ConfigurationBuilder().Build());
        await using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(payload));

        var act = () => sut.UploadAsync("SH56212", 1, stream, contentType, "tester", CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("图片内容与声明的类型不匹配");
        storage.VerifyNoOtherCalls();
    }
}
