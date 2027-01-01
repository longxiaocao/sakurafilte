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

    /// <summary>生成真实可读的最小 .xlsx 工作簿 (ADR #98: 上传阶段会校验工作簿可读且含 OEM NO 1 列)。</summary>
    private static IFormFile FakeXlsx(string name = "data.xlsx", long length = 1024, string header = "OEM NO 1")
    {
        using var workbook = new ClosedXML.Excel.XLWorkbook();
        var sheet = workbook.Worksheets.Add("Sheet1");
        sheet.Cell(1, 1).Value = header;
        sheet.Cell(2, 1).Value = "TEST-1";
        using var buffer = new MemoryStream();
        workbook.SaveAs(buffer);
        var stream = new MemoryStream(buffer.ToArray());
        return new FormFile(stream, 0, stream.Length, "file", name);
    }

    private static IFormFile GarbageXlsx(string name = "broken.xlsx")
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes("this is definitely not a zip archive");
        var stream = new MemoryStream(bytes);
        return new FormFile(stream, 0, stream.Length, "file", name);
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
        result.SizeBytes.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task SaveUploadAsync_CorruptXlsxContent_RejectsWithFriendlyMessageAndCleansTempDir()
    {
        // ADR #98 E4: 上传阶段即拦截损坏/伪造 .xlsx (此前上传成功, 创建任务后才以 ClosedXML 原始英文异常失败)
        var service = CreateService();
        var uploadRoot = Path.Combine(Path.GetTempPath(), "sakurafilter-oem-import");
        Directory.CreateDirectory(uploadRoot);
        var dirsBefore = Directory.GetDirectories(uploadRoot).Length;

        var act = () => service.SaveUploadAsync("specs", GarbageXlsx(), CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("*不是有效的 .xlsx 工作簿*");
        // 校验失败后临时目录必须清理, 不留垃圾目录
        Directory.GetDirectories(uploadRoot).Length.Should().Be(dirsBefore);
    }

    [Fact]
    public async Task SaveUploadAsync_WorkbookWithoutOemNo1Column_RejectsWithFriendlyMessage()
    {
        // 缺 OEM NO 1 列 → 上传即拒绝, 提示用模板重填
        var service = CreateService();

        var act = () => service.SaveUploadAsync("specs", FakeXlsx("no-oem.xlsx", header: "FOO"), CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>()
            .WithMessage("*缺少 OEM NO 1 列*");
    }

    [Fact]
    public async Task SaveUploadAsync_ValidWorkbookWithOemNo1Header_Succeeds()
    {
        var service = CreateService();
        var result = await service.SaveUploadAsync("specs", FakeXlsx("valid.xlsx"), CancellationToken.None);

        result.Kind.Should().Be("specs");
        var dir = Path.Combine(Path.GetTempPath(), "sakurafilter-oem-import", result.UploadId);
        Directory.Exists(dir).Should().BeTrue();
        Directory.GetFiles(dir).Should().Contain(f => f.EndsWith("valid.xlsx", StringComparison.Ordinal));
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
