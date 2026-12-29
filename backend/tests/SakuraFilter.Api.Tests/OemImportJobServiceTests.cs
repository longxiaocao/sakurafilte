using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SakuraFilter.Api.Services;
using Xunit;

namespace SakuraFilter.Api.Tests;

public class OemImportJobServiceTests
{
    private static OemImportJobService CreateService()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = "Host=localhost;Port=5432;Database=unused;Username=postgres;Password=unused"
            })
            .Build();
        return new OemImportJobService(config, NullLogger<OemImportJobService>.Instance);
    }

    private static IFormFile FakeXlsx(string name = "data.xlsx", long length = 1024)
    {
        var bytes = new byte[Math.Min(length, 1024)];
        var stream = new MemoryStream(bytes);
        return new FormFile(stream, 0, length, "file", name);
    }

    [Fact]
    public async Task SaveUpload_RejectsInvalidKindExtensionAndEmptyFile()
    {
        var service = CreateService();
        Func<Task> badKind = () => service.SaveUploadAsync("products", FakeXlsx(), CancellationToken.None);
        await badKind.Should().ThrowAsync<ArgumentException>().WithMessage("*kind*");

        Func<Task> badExt = () => service.SaveUploadAsync("specs", FakeXlsx("data.jsonl"), CancellationToken.None);
        await badExt.Should().ThrowAsync<ArgumentException>().WithMessage("*.xlsx*");

        Func<Task> empty = () => service.SaveUploadAsync("specs", new FormFile(new MemoryStream(), 0, 0, "file", "empty.xlsx"), CancellationToken.None);
        await empty.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task SaveUpload_ReturnsIdAndPreservesSanitizedFileName()
    {
        var service = CreateService();
        var result = await service.SaveUploadAsync("specs", FakeXlsx("data0827 - 副本.xlsx"), CancellationToken.None);

        result.Kind.Should().Be("specs");
        result.FileName.Should().Be("data0827 - 副本.xlsx");
        result.UploadId.Should().MatchRegex("^[a-f0-9]{32}$");
        result.SizeBytes.Should().Be(1024);
    }

    [Fact]
    public async Task CreateJob_RejectsMalformedIdsWrongKindMappingAndMissingUploads()
    {
        var service = CreateService();
        var specs = await service.SaveUploadAsync("specs", FakeXlsx("specs.xlsx"), CancellationToken.None);
        var oem = await service.SaveUploadAsync("oem-numbers", FakeXlsx("oem.xlsx"), CancellationToken.None);
        var apps = await service.SaveUploadAsync("applications", FakeXlsx("apps.xlsx"), CancellationToken.None);

        var malformed = service.CreateJob(new OemImportJobRequest("not-a-guid", oem.UploadId, apps.UploadId));
        malformed.Job.Should().BeNull();
        malformed.Conflict.Should().BeFalse();
        malformed.Error.Should().NotBeNullOrWhiteSpace();

        // 类型对不上：把 specs 的上传标识填到 oem-numbers 位置
        var swapped = service.CreateJob(new OemImportJobRequest(specs.UploadId, specs.UploadId, apps.UploadId));
        swapped.Job.Should().BeNull();
        swapped.Error.Should().Contain("类型不匹配");

        // 三个上传尚未全部完成时不得启动任务
        var partial = service.CreateJob(new OemImportJobRequest(specs.UploadId, oem.UploadId, ""));
        partial.Job.Should().BeNull();
        partial.Error.Should().NotBeNullOrWhiteSpace();
        service.GetLatestJob().Should().BeNull();
        service.GetJob("nonexistent").Should().BeNull();
    }
}
