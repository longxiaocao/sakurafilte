using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using SakuraFilter.Core.DTOs;
using SakuraFilter.Core.Entities;
using SakuraFilter.Infrastructure.Data;
using SakuraFilter.Search;

namespace SakuraFilter.Etl;

/// <summary>
/// ETL / 索引重建共享的 PG advisory lock 锁键常量。
/// WHY 独立常量类：legacy EtlImportService 已退役（ADR #71），
///   但 AdminProductService 与 IndexReplayWorker 仍复用同一全局锁键保持互斥语义。
/// </summary>
public static class EtlLockKeys
{
    /// <summary>全局 ETL/重建锁：管理写路径、Meili 重建、IndexReplayWorker 共用（7740000）。</summary>
    public const long Global = 7740000L;
}

/// <summary>Meili 索引重建状态快照（供 /api/admin/etl/reindex/status 返回）。</summary>
public record ReindexStatusSnapshot(
    bool InProgress,
    string Status,
    string Stage,
    string EntityType,
    long Indexed,
    long RowsTotal,
    double? ProgressPct,
    double? ElapsedSec,
    DateTime? StartedAt,
    DateTime? FinishedAt,
    string? LastError);

/// <summary>
/// Meilisearch 索引全量重建 / 断点续传服务（ADR #71：自 legacy EtlImportService 拆出的唯一保留能力）。
///
/// 职责:
///   1. ReindexAllAsync: 清空 Meili 文档 + 清空 search_index_pending + 全量分批重建
///   2. ReindexFromIdAsync: 不清空、按 Id keyset 从 fromId 之后续传重建
///   3. GetStatus: 暴露内存进度快照给运维页面轮询
///
/// 互斥:
///   - 进程内 _ctsLock 保证同一时刻仅一个重建任务
///   - PG 会话级 advisory lock（EtlLockKeys.Global = 7740000）与管理写路径 / IndexReplayWorker 互斥
///   - 不再提供 JSONL 导入 / 取消 / 暂停 / SSE 广播（legacy 入口已随 ADR #71 下线）
/// </summary>
public class MeiliReindexService
{
    private readonly string _pgConn;
    private readonly ILogger<MeiliReindexService> _logger;
    private readonly IServiceProvider _sp;

    private readonly object _ctsLock = new();
    private CancellationTokenSource? _activeCts;
    private string? _activeTaskEntity;

    private readonly object _stateLock = new();
    private string _status = "idle";
    private string _stage = "idle";
    private string _entityType = "";
    private long _indexed;
    private long _rowsTotal;
    private DateTime? _startedAt;
    private DateTime? _finishedAt;
    private string? _lastError;

    public MeiliReindexService(string pgConn, ILogger<MeiliReindexService> logger, IServiceProvider sp)
    {
        _pgConn = pgConn;
        _logger = logger;
        _sp = sp;
    }

    /// <summary>当前是否有重建任务在运行（供端点做快速 409 判定）。</summary>
    public bool IsRunning
    {
        get { lock (_stateLock) return _status == "running"; }
    }

    /// <summary>返回当前重建状态快照（线程安全，供前端轮询）。</summary>
    public ReindexStatusSnapshot GetStatus()
    {
        lock (_stateLock)
        {
            var end = _finishedAt ?? DateTime.UtcNow;
            double? elapsed = _startedAt.HasValue ? Math.Max(0, (end - _startedAt.Value).TotalSeconds) : null;
            double? pct = _rowsTotal > 0
                ? Math.Min(100.0, Math.Round(_indexed * 100.0 / _rowsTotal, 1))
                : null;
            return new ReindexStatusSnapshot(
                InProgress: _status == "running",
                Status: _status,
                Stage: _stage,
                EntityType: _entityType,
                Indexed: _indexed,
                RowsTotal: _rowsTotal,
                ProgressPct: pct,
                ElapsedSec: elapsed,
                StartedAt: _startedAt,
                FinishedAt: _finishedAt,
                LastError: _lastError);
        }
    }

    private CancellationTokenSource AcquireActiveCts(string entityType, CancellationToken externalCt)
    {
        lock (_ctsLock)
        {
            if (_activeCts != null)
                throw new InvalidOperationException("已有重建任务在运行, 请等待完成");
            _activeCts = CancellationTokenSource.CreateLinkedTokenSource(externalCt);
            _activeTaskEntity = entityType;
            return _activeCts;
        }
    }

    private void ReleaseActiveCts(CancellationTokenSource? cts)
    {
        lock (_ctsLock)
        {
            if (ReferenceEquals(_activeCts, cts))
            {
                _activeCts = null;
                _activeTaskEntity = null;
            }
        }
        cts?.Dispose();
    }

    private void MarkStarted(string entityType, string stage)
    {
        lock (_stateLock)
        {
            _status = "running";
            _stage = stage;
            _entityType = entityType;
            _indexed = 0;
            _rowsTotal = 0;
            _startedAt = DateTime.UtcNow;
            _finishedAt = null;
            _lastError = null;
        }
    }

    private void MarkFinished(string status, string? error = null)
    {
        lock (_stateLock)
        {
            _status = status;
            _finishedAt = DateTime.UtcNow;
            _lastError = error;
            if (status == "failed") _stage = "failed";
        }
    }

    private void SetRowsTotal(long total)
    {
        lock (_stateLock) _rowsTotal = Math.Max(0, total);
    }

    private void AddIndexed(int count)
    {
        lock (_stateLock) _indexed += Math.Max(0, count);
    }

    /// <summary>
    /// 全量重建 Meilisearch 索引:
    ///   1. 进程内互斥 + PG 全局锁（失败时返回 ReindexResult.Error，不抛）
    ///   2. DeleteAllDocumentsAsync 清空 Meili（保留 schema）
    ///   3. 清空 search_index_pending（旧 payload 可能不兼容）
    ///   4. SyncAllSearchIndexAsync 分批全量重建（每批 300，keyset 分页）
    /// </summary>
    public async Task<ReindexResult> ReindexAllAsync(CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var cts = AcquireActiveCts("reindex-all", ct);
        MarkStarted("reindex-all", "meili-sync");
        try
        {
            using var scope = _sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ProductDbContext>();
            var meili = scope.ServiceProvider.GetRequiredService<MeiliSearchProvider>();

            try
            {
                var totalProducts = await db.Products.AsNoTracking().LongCountAsync(ct);
                SetRowsTotal(totalProducts);
            }
            catch { /* 统计失败不阻塞重建 */ }

            await using var conn = new NpgsqlConnection(_pgConn);
            await conn.OpenAsync(ct);

            // 与 IndexReplayWorker / 管理写路径共享全局锁（会话级，跨事务持有，Dispose 时 unlock）
            await using var etlLock = await TryAcquireAdvisoryLockAsync(conn, EtlLockKeys.Global, ct);
            if (etlLock is null)
            {
                var busyMsg = "已有索引重建/ETL 任务在运行 (全局锁被占用)";
                _logger.LogWarning("ReindexAllAsync: {Message}", busyMsg);
                MarkFinished("failed", busyMsg);
                return new ReindexResult(busyMsg, 0, 0, sw.ElapsedMilliseconds, busyMsg);
            }

            await using var tx = await conn.BeginTransactionAsync(ct);

            await meili.DeleteAllDocumentsAsync(ct);
            await TruncateSearchIndexPendingAsync(db, ct);
            var (direct, queued) = await SyncAllSearchIndexAsync(meili, db, startId: null, limit: null, ct);

            await tx.CommitAsync(ct);

            sw.Stop();
            var msg = $"全量重建完成: 直接={direct}, 入队={queued}";
            _logger.LogInformation("ReindexAllAsync: {Message}, elapsed={ElapsedMs}ms", msg, sw.ElapsedMilliseconds);
            MarkFinished("completed");
            return new ReindexResult(msg, direct, queued, sw.ElapsedMilliseconds, null);
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            _logger.LogWarning("ReindexAllAsync 被取消, elapsed={ElapsedMs}ms", sw.ElapsedMilliseconds);
            MarkFinished("cancelled", "全量重建被取消");
            return new ReindexResult("全量重建被取消", 0, 0, sw.ElapsedMilliseconds, "CANCELLED");
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogError(ex, "ReindexAllAsync 异常, elapsed={ElapsedMs}ms", sw.ElapsedMilliseconds);
            MarkFinished("failed", $"全量重建失败: {ex.Message}");
            return new ReindexResult("全量重建失败", 0, 0, sw.ElapsedMilliseconds, ex.Message);
        }
        finally
        {
            ReleaseActiveCts(cts);
        }
    }

    /// <summary>
    /// 断点续传重建（掉盘/冻结恢复后不清空续传）: 从 fromId 之后 keyset 分页继续写入，
    /// 已提交 Meili 文档保留；limit 可分批触发防止硬件过载。
    /// </summary>
    public async Task<ReindexResult> ReindexFromIdAsync(long fromId, int? limit = null, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var cts = AcquireActiveCts("reindex-resume", ct);
        MarkStarted("reindex-resume", "meili-sync");
        try
        {
            using var scope = _sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ProductDbContext>();
            var meili = scope.ServiceProvider.GetRequiredService<MeiliSearchProvider>();

            try
            {
                var remain = await db.Products.AsNoTracking().LongCountAsync(p => p.Id > fromId, ct);
                SetRowsTotal(remain);
            }
            catch { /* 统计失败不阻塞 */ }

            await using var conn = new NpgsqlConnection(_pgConn);
            await conn.OpenAsync(ct);

            await using var etlLock = await TryAcquireAdvisoryLockAsync(conn, EtlLockKeys.Global, ct);
            if (etlLock is null)
            {
                var busyMsg = "已有索引重建/ETL 任务在运行 (全局锁被占用)";
                _logger.LogWarning("ReindexFromIdAsync: {Message}", busyMsg);
                MarkFinished("failed", busyMsg);
                return new ReindexResult(busyMsg, 0, 0, sw.ElapsedMilliseconds, busyMsg);
            }

            var (direct, queued) = await SyncAllSearchIndexAsync(meili, db, fromId, limit, ct);

            sw.Stop();
            var msg = $"续传重建完成 (fromId={fromId}, limit={limit}): 直接={direct}, 入队={queued}";
            _logger.LogInformation("ReindexFromIdAsync: {Message}, elapsed={ElapsedMs}ms", msg, sw.ElapsedMilliseconds);
            MarkFinished("completed");
            return new ReindexResult(msg, direct, queued, sw.ElapsedMilliseconds, null);
        }
        catch (OperationCanceledException)
        {
            sw.Stop();
            _logger.LogWarning("ReindexFromIdAsync 被取消, elapsed={ElapsedMs}ms", sw.ElapsedMilliseconds);
            MarkFinished("cancelled", "续传重建被取消");
            return new ReindexResult("续传重建被取消", 0, 0, sw.ElapsedMilliseconds, "CANCELLED");
        }
        catch (Exception ex)
        {
            sw.Stop();
            _logger.LogError(ex, "ReindexFromIdAsync 异常, elapsed={ElapsedMs}ms", sw.ElapsedMilliseconds);
            MarkFinished("failed", $"续传重建失败: {ex.Message}");
            return new ReindexResult("续传重建失败", 0, 0, sw.ElapsedMilliseconds, ex.Message);
        }
        finally
        {
            ReleaseActiveCts(cts);
        }
    }

    /// <summary>
    /// 全量同步搜索索引: 分批 300 + keyset 分页（按 Id 升序），避免一次性加载百万级数据。
    /// 单批 Meili 写入失败时入队 search_index_pending 由 IndexReplayWorker 补偿。
    /// </summary>
    private async Task<(long direct, long queued)> SyncAllSearchIndexAsync(
        MeiliSearchProvider meili, ProductDbContext db,
        long? startId = null, int? limit = null, CancellationToken ct = default)
    {
        const int batchSize = 300;
        long direct = 0, queued = 0;
        long? lastId = null;
        long processed = 0;

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var query = db.Products.AsNoTracking();
            if (startId.HasValue || lastId.HasValue)
                query = query.Where(p => p.Id > (lastId.HasValue ? lastId.Value : startId.GetValueOrDefault()));
            var batch = await query.OrderBy(p => p.Id).Take(batchSize).ToListAsync(ct);
            if (batch.Count == 0) break;
            lastId = batch[^1].Id;

            var docs = new List<Mr1IndexDoc>(batch.Count);
            foreach (var p in batch)
            {
                try
                {
                    docs.Add(await meili.BuildMr1DocumentAsync(p, ct));
                }
                catch (Exception docEx)
                {
                    _logger.LogWarning(docEx, "BuildMr1DocumentAsync 失败 mr1={Mr1},跳过", p.Mr1);
                }
            }
            if (docs.Count > 0) AddIndexed(docs.Count);

            try
            {
                await meili.IndexAsync(docs, ct);
                direct += docs.Count;
            }
            catch (Exception batchEx)
            {
                _logger.LogWarning(batchEx, "Meili 批次 (lastId={LastId}) 失败,入队", lastId);
                await EnqueuePendingBatchAsync(db, docs, ct);
                queued += docs.Count;
            }

            processed += batch.Count;
            if (limit.HasValue && processed >= limit.Value) break;
        }
        _logger.LogInformation("SyncAllSearchIndexAsync 完成: 直接={Direct}, 入队={Queued}, startId={StartId}, limit={Limit}", direct, queued, startId, limit);
        return (direct, queued);
    }

    /// <summary>清空 search_index_pending（全量重建前调用；每批 5000 避免单次事务过大）。</summary>
    private async Task TruncateSearchIndexPendingAsync(ProductDbContext db, CancellationToken ct)
    {
        var count = await db.SearchIndexPending.CountAsync(ct);
        if (count == 0) return;

        const int deleteBatchSize = 5000;
        int deletedTotal = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var batch = await db.SearchIndexPending.Take(deleteBatchSize).ToListAsync(ct);
            if (batch.Count == 0) break;
            db.SearchIndexPending.RemoveRange(batch);
            await db.SaveChangesAsync(ct);
            deletedTotal += batch.Count;
        }
        _logger.LogInformation("TruncateSearchIndexPendingAsync: 已清空 {Count} 条待补偿记录", deletedTotal);
    }

    /// <summary>Meili 不可用时批量入队 search_index_pending（1000/批）。</summary>
    private static async Task EnqueuePendingBatchAsync(ProductDbContext db, List<Mr1IndexDoc> docs, CancellationToken ct)
    {
        const int chunkSize = 1000;
        for (int i = 0; i < docs.Count; i += chunkSize)
        {
            var now = DateTime.UtcNow;
            var chunk = docs.Skip(i).Take(chunkSize).Select(d => new SearchIndexPending
            {
                Operation = "index",
                Payload = JsonSerializer.Serialize(d),
                CreatedAt = now,
                NextRetryAt = now,
                RetryCount = 0
            }).ToList();
            db.SearchIndexPending.AddRange(chunk);
            await db.SaveChangesAsync(ct);
        }
    }

    /// <summary>获取会话级全局 advisory lock（pg_try_advisory_lock，跨事务持有）。</summary>
    private async Task<AdvisoryLockHandle?> TryAcquireAdvisoryLockAsync(NpgsqlConnection conn, long lockKey, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT pg_try_advisory_lock(@k)", conn);
        cmd.Parameters.AddWithValue("k", lockKey);
        var result = await cmd.ExecuteScalarAsync(ct);
        if (result is not bool b || !b) return null;
        return new AdvisoryLockHandle(conn, lockKey, _logger);
    }

    /// <summary>会话级 advisory lock 句柄：DisposeAsync 显式 pg_advisory_unlock（连接池复用不会自动释放）。</summary>
    private sealed class AdvisoryLockHandle : IAsyncDisposable
    {
        private readonly NpgsqlConnection _conn;
        private readonly long _key;
        private readonly ILogger _logger;
        private int _released;

        public AdvisoryLockHandle(NpgsqlConnection conn, long key, ILogger logger)
        {
            _conn = conn;
            _key = key;
            _logger = logger;
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) == 1) return;
            try
            {
                await using var cmd = new NpgsqlCommand("SELECT pg_advisory_unlock(@k)", _conn);
                cmd.Parameters.AddWithValue("k", _key);
                await cmd.ExecuteNonQueryAsync();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "索引重建 advisory lock 释放失败 key={Key} — 锁可能残留, 建议重启 api 容器清空连接池", _key);
            }
        }
    }
}
