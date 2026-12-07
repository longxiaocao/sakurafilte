using Microsoft.Extensions.Caching.Memory;
using SakuraFilter.Core.DTOs;

namespace SakuraFilter.Search;

/// <summary>
/// 富化结果缓存 (EnrichFromPgAsync 专用, 2026-08 性能优化)
///
/// WHY 独立实例而非全局 IMemoryCache: 全局 SizeLimit=10000 已被 typeahead/字典/sitemap 共享,
///   聚合搜索每请求最多 100 个 mr1 的富化条目会瞬间挤爆共享预算, 反噬其他缓存命中率。
///
/// 设计:
///   - 按 mr1 缓存解析后的 oem_list/machine_list 对象列表 (免二次 JSON 解析)
///   - TTL 默认 3 分钟: 目录数据(oem/机型)低频变化; 搜索热数据由流量自然刷新, 冷数据过期淘汰
///   - 一致性说明: 后台编辑/详情视图始终直读 PG, 不受本缓存影响; 公开搜索最多滞后一个 TTL
///   - 扩展点: Remove(mr1) 已预留, 供后续在产品变更点 (search_index_pending 写入处) 做即时失效
///   - 降级: 缓存 miss → 查 PG (原逻辑), 缓存永不作为正确性依赖
///   - 容量: SizeLimit 默认 50000 条目 + MemoryCache 周期压缩 (超限按新旧程度淘汰, 只保热点)
///
/// 2026-12-07 容量可配置化 (百万行容量规划):
///   WHY: SizeLimit 原为硬编码常量, 但它的合理值随数据规模变化 —— 缓存按 mr1 存单条富化结果,
///   覆盖率 = SizeLimit / 产品数。实测 22,229 产品时 50000 覆盖率 225% (几乎全命中),
///   而 100 万产品时覆盖率仅 5% → 绝大多数搜索请求要回 PG 富化, 即代码注释所述
///   「高并发 c50/c100 瓶颈 = 每次搜索回 PG 富化」。数据涨上去后这个参数必须能跟着调,
///   否则会静默退化 (性能劣化但无报错), 而等到客户反馈才发现代价很高。
///   改法: 抽为配置项 Search:EnrichmentCache:SizeLimit / :TtlSeconds, 保持默认值与原行为一致,
///   这样单机小规模无需改配置, 扩容时改一行配置即可。
/// </summary>
public sealed class EnrichmentCache
{
    /// <summary>默认容量条目数 (与历史硬编码值一致)。</summary>
    public const int DefaultSizeLimit = 50_000;

    /// <summary>默认存活时间 (分钟)。</summary>
    public const int DefaultTtlMinutes = 3;

    private readonly int _sizeLimit;
    private readonly TimeSpan _ttl;
    private readonly MemoryCache _cache;
    private int _generation;

    /// <summary>品牌/机型可见性变化代数，用于让依赖旧目录状态的缓存键立即失效。</summary>
    public int Generation => Volatile.Read(ref _generation);

    /// <summary>当前生效的容量上限 (条目数), 供运维观测与告警。</summary>
    public int SizeLimit => _sizeLimit;

    public void BumpGeneration() => Interlocked.Increment(ref _generation);

    /// <param name="ttl">缓存存活时间, null 时用默认 3 分钟。</param>
    /// <param name="sizeLimit">容量上限条目数, null 时用默认 50000。调用方应按产品规模设置
    /// (覆盖率目标 ≥100%, 即不小于产品总数), 否则高并发下会退化为每次回 PG 富化。</param>
    public EnrichmentCache(TimeSpan? ttl = null, int? sizeLimit = null)
    {
        _ttl = ttl ?? TimeSpan.FromMinutes(DefaultTtlMinutes);
        _sizeLimit = sizeLimit is > 0 ? sizeLimit.Value : DefaultSizeLimit;
        _cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = _sizeLimit });
    }

    /// <summary>按 mr1 取缓存 (过期/缺失返回 false)。缓存内 List 视为只读, 调用方不得修改。</summary>
    public bool TryGet(string mr1, out EnrichedLists? value)
        => _cache.TryGetValue(CacheKey(mr1), out value);

    /// <summary>写入 mr1 的富化结果</summary>
    public void Set(string mr1, List<AggregateOemItem> oemList, List<AggregateMachineItem> machineList)
        => _cache.Set(CacheKey(mr1), new EnrichedLists(oemList, machineList),
            new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = _ttl,
                Size = 1   // SizeLimit 已设置, 每个条目必须显式声明 Size
            });

    /// <summary>产品数据变更时清除 (预留接入点; 当前版本仅 TTL 兜底)</summary>
    public void Remove(string mr1) => _cache.Remove(CacheKey(mr1));

    private static string CacheKey(string mr1) => "enrich:" + mr1;
}

/// <summary>富化缓存条目 (oem_list + machine_list, 解析后对象; 内部 List 视为只读)</summary>
public sealed record EnrichedLists(
    List<AggregateOemItem> OemList,
    List<AggregateMachineItem> MachineList);
