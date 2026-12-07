using FluentAssertions;
using SakuraFilter.Core.DTOs;
using SakuraFilter.Search;
using Xunit;

namespace SakuraFilter.Api.Tests;

/// <summary>
/// EnrichmentCache 单元测试 (2026-08 富化缓存性能优化)
/// 覆盖: 写入读取 / 缺失 / 主动移除 / TTL 过期
/// </summary>
public class EnrichmentCacheTests
{
    [Fact]
    public void SetThenGet_ReturnsSameLists()
    {
        var cache = new EnrichmentCache();
        var oem = new List<AggregateOemItem>
        {
            new("BOSCH", "F000000001", "F000000001", 1, null, true, null)
        };
        var machine = new List<AggregateMachineItem>
        {
            new("CAT", "320D", "construction", "CAT")
        };

        cache.Set("MR1", oem, machine);

        cache.TryGet("MR1", out var value).Should().BeTrue();
        value!.OemList.Should().BeEquivalentTo(oem);
        value.MachineList.Should().BeEquivalentTo(machine);
    }

    [Fact]
    public void MissingKey_ReturnsFalse()
    {
        var cache = new EnrichmentCache();

        cache.TryGet("nope", out var value).Should().BeFalse();
        value.Should().BeNull();
    }

    [Fact]
    public void Remove_InvalidatesEntry()
    {
        var cache = new EnrichmentCache();
        cache.Set("MR1", new List<AggregateOemItem>(), new List<AggregateMachineItem>());

        cache.Remove("MR1");

        cache.TryGet("MR1", out _).Should().BeFalse();
    }

    [Fact]
    public void ExpiredEntry_ReturnsFalse()
    {
        // 构造 1ms TTL: 过期的条目 TryGet 应返回 false (触发 PG 兜底路径)
        var cache = new EnrichmentCache(TimeSpan.FromMilliseconds(1));
        cache.Set("MR1", new List<AggregateOemItem>(), new List<AggregateMachineItem>());

        Thread.Sleep(20);

        cache.TryGet("MR1", out _).Should().BeFalse();
    }

    /// <summary>
    /// 2026-12-07 百万行容量规划: SizeLimit 必须可按数据规模配置。
    /// WHY: 缓存按 mr1 存单条富化结果, 覆盖率 = SizeLimit / 产品数。
    ///   22,229 产品时默认 50000 覆盖率 225% (几乎全命中); 100 万产品时仅 5%
    ///   → 绝大多数搜索请求要回 PG 富化, 高并发退化且无报错 (静默劣化)。
    ///   故容量必须能随规模调整, 而不是硬编码常量。
    /// </summary>
    [Fact]
    public void SizeLimit_IsConfigurable_DefaultsToHistoricalValue()
    {
        // 缺省行为与历史硬编码一致 (单机小规模无需改配置)
        var byDefault = new EnrichmentCache();
        byDefault.SizeLimit.Should().Be(EnrichmentCache.DefaultSizeLimit);
        EnrichmentCache.DefaultSizeLimit.Should().Be(50_000);

        // 显式指定容量生效 (百万行时按产品数上调)
        var scaled = new EnrichmentCache(sizeLimit: 1_000_000);
        scaled.SizeLimit.Should().Be(1_000_000);
    }

    /// <summary>
    /// 非法容量取值必须回退到默认值, 不能让 MemoryCache 因 SizeLimit&lt;=0 抛异常导致启动失败。
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void InvalidSizeLimit_FallsBackToDefault(int invalid)
    {
        var cache = new EnrichmentCache(sizeLimit: invalid);

        cache.SizeLimit.Should().Be(EnrichmentCache.DefaultSizeLimit);
        // 缓存仍可正常工作 (写入读取)
        cache.Set("MR1", new List<AggregateOemItem>(), new List<AggregateMachineItem>());
        cache.TryGet("MR1", out _).Should().BeTrue();
    }
}
