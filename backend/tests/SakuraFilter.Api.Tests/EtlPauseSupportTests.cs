using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SakuraFilter.Etl;
using System.Text.Json;
using Xunit;

namespace SakuraFilter.Api.Tests;

public class EtlPauseSupportTests
{
    [Theory]
    [InlineData("products")]
    [InlineData("apps")]
    public void PauseActiveTask_RejectsEntitiesWithoutCheckpointSupport(string entity)
    {
        using var cts = new CancellationTokenSource();
        var service = CreateService();
        SetPrivateField(service, "_activeCts", cts);
        SetPrivateField(service, "_activeTaskEntity", entity);

        service.PauseActiveTask().Should().BeFalse();
    }

    [Fact]
    public void PauseActiveTask_AcceptsXrefsWithBatchCheckpointSupport()
    {
        using var cts = new CancellationTokenSource();
        var service = CreateService();
        SetPrivateField(service, "_activeCts", cts);
        SetPrivateField(service, "_activeTaskEntity", "xrefs");

        service.PauseActiveTask().Should().BeTrue();
        service.IsPausedRequested().Should().BeTrue();
    }

    [Fact]
    public void GetActiveTaskInfo_IncludesEntityTypeForPauseCapabilityUi()
    {
        using var cts = new CancellationTokenSource();
        var service = CreateService();
        SetPrivateField(service, "_activeCts", cts);
        SetPrivateField(service, "_activeTaskEntity", "xrefs");
        service.Progress.Start("fixture.jsonl");

        var payload = JsonSerializer.SerializeToElement(service.GetActiveTaskInfo());

        payload.GetProperty("activeTask").GetProperty("entityType").GetString().Should().Be("xrefs");
    }

    private static EtlImportService CreateService()
    {
        const string connectionString = "Host=localhost;Port=5432;Database=unused;Username=unused;Password=unused";
        return new EtlImportService(
            connectionString,
            NullLogger<EtlImportService>.Instance,
            new ServiceCollection().BuildServiceProvider(),
            Options.Create(new EtlOptions()));
    }

    private static void SetPrivateField<T>(EtlImportService service, string fieldName, T value)
    {
        typeof(EtlImportService)
            .GetField(fieldName, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(service, value);
    }
}
