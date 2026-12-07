using Microsoft.Extensions.Caching.Memory;

namespace SakuraFilter.Api.Services;

/// <summary>
/// 公开聚合搜索「最终响应字节」缓存 (2026-12-08 性能修复)
///
/// WHY 需要这一层 (诊断结论, 详见 docs/perf-regression-gate.md §8):
///   c100 压测 197~268ms 的耗时拆解显示, 服务端自身只占 ~40ms (prometheus-net 直方图),
///   其余是「每次请求都要重做一遍的固定成本」:
///     1) 控制器把 provider 结果投影成公开 DTO (20 hits × 约 30 条 oem_list);
///     2) System.Text.Json 重新序列化整份响应 (单次约 90KB);
///     3) 为补 primaryImageKey 额外打 2 次 PG (products by mr_1 + product_images);
///     4) 响应体以 chunked 传输, 尾块单独成段写出, 在本机 Docker/WSL2 网关上会多等一个 40ms 延迟 ACK 窗口。
///   同一份查询在 30s 内重复命中时, 以上 4 项全部是纯浪费。
///
/// 设计:
///   - 缓存最终序列化好的 byte[], 命中时直接 ContentLength + 一次写出:
///     省掉投影/序列化/2 次 PG 查询, 同时用 Content-Length 取代 chunked, 消除尾块停顿;
///   - 键 = 完整请求签名 + 目录可见性代数 (visibility:{generation}), 与既有
///     SearchResponseCache / EnrichmentCache 的失效口径一致 (品牌/OEM 可见性变化会 bump generation);
///   - 容量按「字节」计 (SizeLimit = 字节数), 32MB 上限, 避免大响应把进程内存吃穿;
///   - TTL 30s, 与 SearchResponseCache 对齐: 目录数据低频变化, 公开搜索最多滞后一个 TTL;
///   - 降级: 未命中即走原逻辑 (重查 + 重新序列化), 缓存永不作为正确性依赖。
///
/// 一致性边界 (与既有缓存同口径, 不新增风险):
///   - 品牌/OEM 可见性变化 → OemBrandDictService.InvalidateVisibilityCaches 会 bump
///     EnrichmentCache.Generation, 本缓存键含该代数 → 立即失效;
///   - 产品主图 (primaryImageKey) 变更 → 不 bump 代数, 最多滞后一个 TTL (30s);
///   - 后台编辑/详情视图直读 PG, 不受本缓存影响。
/// </summary>
public sealed class PublicAggregateResponseCache
{
    /// <summary>默认总字节上限 (32MB)。</summary>
    public const long DefaultByteLimit = 32L * 1024 * 1024;

    /// <summary>默认存活时间 (秒), 与 SearchResponseCache 一致。</summary>
    public const int DefaultTtlSeconds = 30;

    private readonly TimeSpan _ttl;
    private readonly MemoryCache _cache;

    public PublicAggregateResponseCache(TimeSpan? ttl = null, long? byteLimit = null)
    {
        _ttl = ttl ?? TimeSpan.FromSeconds(DefaultTtlSeconds);
        var limit = byteLimit is > 0 ? byteLimit.Value : DefaultByteLimit;
        _cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = limit });
    }

    /// <summary>取缓存 (缺失返回 false)。缓存字节视为只读。</summary>
    public bool TryGet(string key, out byte[]? value) => _cache.TryGetValue(key, out value);

    /// <summary>写入缓存 (SizeLimit 按字节计, 必须显式 Size)。</summary>
    public void Set(string key, byte[] value) => _cache.Set(key, value,
        new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = _ttl,
            Size = value.Length
        });
}
