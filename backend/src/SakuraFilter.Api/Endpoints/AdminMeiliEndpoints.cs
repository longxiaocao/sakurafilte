using SakuraFilter.Etl;

namespace SakuraFilter.Api.Endpoints;

/// <summary>
/// Meilisearch 全量/续传重建运维端点（ADR #71：legacy JSONL ETL /api/admin/etl/* 退役后仅保留运维重建能力）。
///
/// 保留 URL 前缀 /api/admin/etl 以兼容既有运维脚本与监控告警；组内只允许以下三个端点:
///   - POST /api/admin/etl/reindex-all     全量清空重建（Operator）
///   - POST /api/admin/etl/reindex-resume  按 fromId 断点续传（Operator）
///   - GET  /api/admin/etl/reindex/status  重建进度快照（ReadOnly，前端轮询）
///
/// 导入 / 模板 / 上传 / 触发 / 取消 / 暂停 / 恢复 / 进度 SSE / 历史审计端点已全部下线（404），
/// 正式数据导入统一走 /api/admin/oem-import/*（staging -> clean -> catalog）。
/// </summary>
public static class AdminMeiliEndpoints
{
    public static IEndpointRouteBuilder MapAdminMeiliEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/etl")
            .WithTags("AdminMeili")
            .RequireRateLimiting("etl");

        // V2 Task V17-3.2: 全量重建 Meilisearch 索引（清空重建，危险操作）
        group.MapPost("/reindex-all", (
            MeiliReindexService reindex,
            ILogger<Program> logger) =>
        {
            if (reindex.IsRunning)
                return Results.Conflict(new { error = "已有重建任务在运行, 请等待完成" });

            logger.LogInformation("手动触发 Meilisearch 全量重建");
            // WHY Task.Run + CancellationToken.None: 全量重建耗时数十分钟，
            //   不能绑定 HTTP 请求生命周期（请求超时会中止索引写入）
            _ = Task.Run(async () =>
            {
                try { await reindex.ReindexAllAsync(CancellationToken.None); }
                catch (Exception ex) { logger.LogError(ex, "后台 ReindexAllAsync 失败"); }
            });
            return Results.Ok(new
            {
                message = "Meilisearch 全量重建已触发 (后台执行)",
                hint = "通过 GET /api/admin/etl/reindex/status 查询进度"
            });
        })
        .WithSummary("全量重建 Meilisearch 索引 (后台执行)")
        .WithName("AdminReindexAll")
        .RequireAuthorization("Operator");

        // V3(2026-08-24): 断点续传重建（掉盘/冻结恢复后不清空续传）
        group.MapPost("/reindex-resume", (
            MeiliReindexService reindex,
            ILogger<Program> logger,
            long fromId,
            int? limit) =>
        {
            if (reindex.IsRunning)
                return Results.Conflict(new { error = "已有重建任务在运行, 请等待完成" });

            logger.LogInformation("触发 Meilisearch 续传重建 fromId={FromId} limit={Limit}", fromId, limit);
            _ = Task.Run(async () =>
            {
                try { await reindex.ReindexFromIdAsync(fromId, limit, CancellationToken.None); }
                catch (Exception ex) { logger.LogError(ex, "后台 ReindexFromIdAsync 失败"); }
            });
            return Results.Ok(new
            {
                message = $"Meilisearch 续传重建已触发 (fromId={fromId}, limit={limit}, 后台执行)",
                hint = "通过 GET /api/admin/etl/reindex/status 查询进度"
            });
        })
        .WithSummary("按 fromId 续传重建 Meilisearch 索引 (后台执行)")
        .WithName("AdminReindexResume")
        .RequireAuthorization("Operator");

        // 重建进度查询（替代已下线的 SSE /progress/stream 与 /progress）
        group.MapGet("/reindex/status", (MeiliReindexService reindex) => Results.Ok(reindex.GetStatus()))
        .WithSummary("Meilisearch 重建状态快照")
        .WithName("AdminReindexStatus")
        .Produces<ReindexStatusSnapshot>(StatusCodes.Status200OK)
        .RequireAuthorization("ReadOnly");

        return app;
    }
}
