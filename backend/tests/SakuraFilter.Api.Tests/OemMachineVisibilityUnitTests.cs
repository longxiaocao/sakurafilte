using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using SakuraFilter.Api.Extensions;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.Entities;
using SakuraFilter.Infrastructure.Data;
using Xunit;

namespace SakuraFilter.Api.Tests;

/// <summary>
/// 阶段 4: OEM 机型启停核心逻辑单元测试 (InMemory)
///
/// 覆盖 (对应计划阶段 4 第 2/4/5 条):
///   - 停用写 is_enabled=false + disabled_at/disabled_by
///   - 启用清空审计字段
///   - 重复操作幂等 (不刷新 disabled_at)
///   - 机型不存在 → KeyNotFoundException (端点映射 404)
///   - 启停后主动清除机型树/公开目录缓存
/// </summary>
public class OemMachineVisibilityUnitTests
{
    private const string Brand = "CAT";
    private const string Model = "320D";

    /// <summary>
    /// InMemory 不支持 jsonb 列 (JsonDocument), 沿用 V24-F52 的 TestProductDbContext 忽略告警实体
    /// </summary>
    private sealed class TestProductDbContext : ProductDbContext
    {
        public TestProductDbContext(DbContextOptions<ProductDbContext> options) : base(options) { }

        protected override void OnModelCreating(ModelBuilder mb)
        {
            base.OnModelCreating(mb);
            mb.Ignore<AlertRule>();
            mb.Ignore<AlertHistory>();
            mb.Ignore<SecurityEvent>();
        }
    }

    private static (ProductDbContext Db, MachineDictService Svc, IMemoryCache Cache) CreateSut()
    {
        var options = new DbContextOptionsBuilder<ProductDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var db = new TestProductDbContext(options);
        var cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = 10_000 });
        var svc = new MachineDictService(db, NullLogger<MachineDictService>.Instance, cache);
        return (db, svc, cache);
    }

    private static async Task<OemMachineDictionary> SeedAsync(ProductDbContext db)
    {
        var entity = new OemMachineDictionary
        {
            SourceBatchId = 1,
            MachineBrand = Brand,
            MachineModel = Model,
            MachineName = "Excavator",
            MachineCategory = "Construction",
            OemProductCount = 5,
            ApplicationRowCount = 10,
            FirstSeenAt = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            LastSeenAt = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc),
        };
        db.OemMachineDictionaries.Add(entity);
        await db.SaveChangesAsync();
        return entity;
    }

    [Fact]
    public async Task Disable_ThenEnable_TogglesFlagsAndClearsAuditFields()
    {
        var (db, svc, _) = CreateSut();
        var entity = await SeedAsync(db);

        var disabled = await svc.SetOemMachineEnabledAsync(entity.Id, false, "tester");
        disabled.IsEnabled.Should().BeFalse();
        disabled.DisabledAt.Should().NotBeNull();
        disabled.DisabledBy.Should().Be("tester");

        var enabled = await svc.SetOemMachineEnabledAsync(entity.Id, true, "tester");
        enabled.IsEnabled.Should().BeTrue();
        enabled.DisabledAt.Should().BeNull();
        enabled.DisabledBy.Should().BeNull();
    }

    [Fact]
    public async Task Disable_Twice_IsIdempotent_AndKeepsOriginalTimestamp()
    {
        var (db, svc, _) = CreateSut();
        var entity = await SeedAsync(db);

        var first = await svc.SetOemMachineEnabledAsync(entity.Id, false, "tester");
        var firstDisabledAt = first.DisabledAt;

        var second = await svc.SetOemMachineEnabledAsync(entity.Id, false, "another");
        second.IsEnabled.Should().BeFalse();
        // 覆盖: 重复停用不刷新审计时间, 避免审计记录被无关操作改写
        second.DisabledAt.Should().Be(firstDisabledAt);
        second.DisabledBy.Should().Be("tester");
    }

    [Fact]
    public async Task MissingMachine_ThrowsKeyNotFound()
    {
        var (_, svc, _) = CreateSut();

        var act = () => svc.SetOemMachineEnabledAsync(999_999, false, "tester");

        await act.Should().ThrowAsync<KeyNotFoundException>()
            .WithMessage("*MACHINE_NOT_FOUND*");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Toggle_ClearsMachineTreeAndPublicCatalogCaches(bool enabled)
    {
        var (db, svc, cache) = CreateSut();
        var entity = await SeedAsync(db);
        // 覆盖: 停用/启用后前端无需重启服务即可看到变化 (计划阶段 4 第 4 条)
        cache.SetWithSize(OemCatalogCacheKeys.MachineTree, new List<MachineTreeNode>(), TimeSpan.FromMinutes(5), 100);
        cache.SetWithSize(OemCatalogCacheKeys.MachineTreeAll, new List<MachineTreeNode>(), TimeSpan.FromMinutes(5), 100);
        cache.SetWithSize(OemCatalogCacheKeys.PublicMachineCatalog, "stale", TimeSpan.FromMinutes(30));

        await svc.SetOemMachineEnabledAsync(entity.Id, enabled, "tester");

        cache.TryGetValue(OemCatalogCacheKeys.MachineTree, out _).Should().BeFalse();
        cache.TryGetValue(OemCatalogCacheKeys.MachineTreeAll, out _).Should().BeFalse();
        cache.TryGetValue(OemCatalogCacheKeys.PublicMachineCatalog, out _).Should().BeFalse();
    }
}
