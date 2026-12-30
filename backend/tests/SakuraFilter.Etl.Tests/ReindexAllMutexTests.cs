using System.Reflection;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SakuraFilter.Etl;
using Xunit;

namespace SakuraFilter.Etl.Tests;

/// <summary>
/// ADR #71: MeiliReindexService 互斥与状态快照测试。
/// WHY 反射: _activeCts 是 private 字段，通过预占用模拟「已有重建任务在运行」场景，
///   无需真实 DB / Meilisearch 连接；ReindexAllAsync 会在 AcquireActiveCts 阶段直接抛出。
/// </summary>
public class ReindexAllMutexTests
{
    private static readonly FieldInfo ActiveCtsField =
        typeof(MeiliReindexService).GetField("_activeCts", BindingFlags.NonPublic | BindingFlags.Instance)
        ?? throw new InvalidOperationException("MeiliReindexService._activeCts 字段未找到 (反射失败)");

    private static readonly FieldInfo ActiveTaskEntityField =
        typeof(MeiliReindexService).GetField("_activeTaskEntity", BindingFlags.NonPublic | BindingFlags.Instance)
        ?? throw new InvalidOperationException("MeiliReindexService._activeTaskEntity 字段未找到 (反射失败)");

    private static MeiliReindexService BuildService(string pgConn = "Host=localhost;Database=fake")
    {
        return new MeiliReindexService(
            pgConn,
            NullLogger<MeiliReindexService>.Instance,
            new ServiceCollection().BuildServiceProvider());
    }

    private static void PreOccupyActiveCts(MeiliReindexService svc, string entity = "reindex-all")
    {
        ActiveCtsField.SetValue(svc, new CancellationTokenSource());
        ActiveTaskEntityField.SetValue(svc, entity);
    }

    [Fact]
    public async Task ReindexAllAsync_WhenTaskAlreadyRunning_ThrowsInvalidOperationException()
    {
        var svc = BuildService();
        PreOccupyActiveCts(svc);

        Func<Task> act = () => svc.ReindexAllAsync();

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*已有重建任务在运行*");
    }

    [Fact]
    public async Task ReindexFromIdAsync_WhenTaskAlreadyRunning_ThrowsInvalidOperationException()
    {
        var svc = BuildService();
        PreOccupyActiveCts(svc, "reindex-resume");

        Func<Task> act = () => svc.ReindexFromIdAsync(100, 10);

        await act.Should().ThrowAsync<InvalidOperationException>()
            .WithMessage("*已有重建任务在运行*");
    }

    [Fact]
    public void GetStatus_InitialState_IsIdleSnapshot()
    {
        var svc = BuildService();

        var status = svc.GetStatus();

        status.InProgress.Should().BeFalse();
        status.Status.Should().Be("idle");
        status.Stage.Should().Be("idle");
        status.Indexed.Should().Be(0);
        status.RowsTotal.Should().Be(0);
        status.ProgressPct.Should().BeNull();
        status.ElapsedSec.Should().BeNull();
        status.LastError.Should().BeNull();
        svc.IsRunning.Should().BeFalse();
    }

    [Fact]
    public void GetStatus_ComputesProgressPctAndElapsedFromState()
    {
        var svc = BuildService();
        typeof(MeiliReindexService).GetField("_status", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(svc, "running");
        typeof(MeiliReindexService).GetField("_entityType", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(svc, "reindex-all");
        typeof(MeiliReindexService).GetField("_indexed", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(svc, 25L);
        typeof(MeiliReindexService).GetField("_rowsTotal", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(svc, 200L);
        typeof(MeiliReindexService).GetField("_startedAt", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(svc, DateTime.UtcNow.AddSeconds(-2));

        var status = svc.GetStatus();

        status.InProgress.Should().BeTrue();
        svc.IsRunning.Should().BeTrue();
        status.ProgressPct.Should().Be(12.5);
        status.ElapsedSec.Should().BeGreaterThanOrEqualTo(1.5);
        status.EntityType.Should().Be("reindex-all");
    }
}
