using Microsoft.AspNetCore.Mvc;
using SakuraFilter.Api.DTOs;
using SakuraFilter.Api.Extensions;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.DTOs;

namespace SakuraFilter.Api.Endpoints;

/// <summary>
/// 后台产品管理只读兼容端点 (admin 角色)。
/// ADR #69（阶段 D-2）：旧版产品写端点（POST/PUT/DELETE/restore 及旧图片写端点）已下线，
/// 产品创建/编辑/图片统一走 catalog 接口（/api/admin/oem-catalog/*）。
/// 本文件只保留读端点（列表/搜索/对比/详情/历史/旧图片只读列表），供后台只读页与兼容调用方使用。
/// </summary>
public static class AdminProductEndpoints
{
    public static IEndpointRouteBuilder MapAdminProductEndpoints(this IEndpointRouteBuilder app)
    {
        // WHY: 权限细分 (user-manual.md: operator=产品增删改, viewer=只读浏览后台)。
        //      group 不设策略 (避免与端点级 RequireAuthorization AND 叠加导致 viewer 仍 403),
        //      各端点按角色单独声明: ReadOnly=admin/operator/viewer, Operator=admin/operator, Admin=仅 admin。
        // ADR #69：旧写端点（POST / PUT /{id} / DELETE /{id} / POST /{id}/restore 与全部旧图片写端点）已下线，
        //   产品创建统一走 POST /api/admin/oem-catalog/products，编辑走 /api/admin/oem-catalog/products/override/*。
        var group = app.MapGroup("/api/admin/products").WithTags("AdminProducts");

        // 列表
        group.MapGet("/", async (
            [FromQuery] int? page,
            [FromQuery] int? pageSize,
            [FromQuery] string? type,
            [FromQuery] string? keyword,
            [FromQuery] bool? includeDiscontinued,
            AdminProductService svc, CancellationToken ct) =>
        {
            var (items, total) = await svc.ListAsync(
                page ?? 1, pageSize ?? 50, type, keyword, includeDiscontinued ?? false, ct);
            return Results.Ok(new { total, page = page ?? 1, pageSize = pageSize ?? 50, items });
        })
        .WithSummary("后台产品列表 (支持搜索/筛选/排序/分页, 含 published/discontinued 状态)").WithName("AdminListProducts")
        .RequireAuthorization("ReadOnly");

        // 高级搜索
        group.MapGet("/search", async (
            [AsParameters] AdminProductSearchRequest req,
            AdminProductService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try
            {
                var (items, total, nextCursor, countModeUsed) = await svc.SearchAsync(req, ct);
                var page = req.Page ?? 1;
                var pageSize = req.PageSize ?? 50;
                var countMode = req.NormalizeCountMode();
                var pagingMode = req.NormalizePagingMode();
                bool hasMore = items.Count >= pageSize
                    && (countMode == "none" || total > (long)page * pageSize);
                return Results.Ok(new
                {
                    total,
                    countMode,
                    countModeUsed,
                    pagingMode,
                    hasMore,
                    nextCursor,
                    page,
                    pageSize,
                    sizeTolerance = req.SizeTolerance ?? 5m,
                    items
                });
            }
            catch (ArgumentException ex)
            {
                return ProblemDetailsFactory.FromException(ctx, ex);
            }
        })
        .WithSummary("后台产品搜索 (admin 用, 含下架, 8 字段)").WithName("AdminSearchProducts")
        .RequireAuthorization("ReadOnly");

        // 批量对比
        group.MapPost("/compare", async (
            CompareRequest body,
            AdminProductService svc, CancellationToken ct) =>
        {
            if (body?.Ids is null || body.Ids.Count == 0)
                return Results.BadRequest(new { error = "ids 不能为空" });
            if (body.Ids.Count > 6)
                return Results.BadRequest(new { error = "对比最多 6 个产品", given = body.Ids.Count });
            var items = await svc.CompareAsync(body.Ids, null, ct);
            return Results.Ok(new { count = items.Count, items });
        })
        .WithSummary("后台产品对比 (admin 用, 不排除下架, 上限 6 个)").WithName("AdminCompareProducts")
        .RequireAuthorization("ReadOnly");

        // 详情
        group.MapGet("/{id:long}", async (long id, AdminProductService svc, AdminProductImageService imgSvc, HttpContext ctx, CancellationToken ct) =>
        {
            try
            {
                var p = await svc.GetByIdAsync(id, ct);
                // MR.1 尚未确定编码时以 OEM NO 1 为产品锚点，详情页仍须返回已关联图片。
                var imageAnchor = string.IsNullOrWhiteSpace(p.Mr1) ? p.OemNoDisplay : p.Mr1;
                var imgs = string.IsNullOrWhiteSpace(imageAnchor)
                    ? new List<ProductImageInfo>()
                    : await imgSvc.ListAsync(imageAnchor, ct);
                return Results.Ok(p with { Images = imgs });
            }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        })
        .WithSummary("后台产品详情 (含全部字段, 不排除下架)").WithName("AdminGetProduct")
        .RequireAuthorization("ReadOnly");

        // ADR #69: 旧 PUT /{id} 写端点已下线；产品编辑统一走 /api/admin/oem-catalog/products/override/*


        group.MapGet("/{mr1}/images", async (string mr1, AdminProductImageService svc, CancellationToken ct) =>
            Results.Ok(await svc.ListAsync(mr1, ct)))
        .WithName("AdminListProductImages")
        .RequireAuthorization("ReadOnly");

        // 变更历史
        group.MapGet("/{id:long}/history", async (
            long id,
            [FromQuery] string? changeType,
            [FromQuery] string? since,
            [FromQuery] string? until,
            [FromQuery] int? limit,
            [FromQuery] string? cursor,
            AdminProductService svc,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            try
            {
                DateTime? sinceUtc = null, untilUtc = null;
                if (!string.IsNullOrEmpty(since))
                {
                    if (!DateTime.TryParse(since, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var ps))
                        return Results.BadRequest(new { error = "since 必须是 ISO8601", since });
                    sinceUtc = ps;
                }
                if (!string.IsNullOrEmpty(until))
                {
                    if (!DateTime.TryParse(until, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var pu))
                        return Results.BadRequest(new { error = "until 必须是 ISO8601", until });
                    untilUtc = pu;
                }
                var cap = Math.Clamp(limit ?? 50, 1, 200);
                var page = await svc.GetHistoryAsync(id, cap, changeType, sinceUtc, untilUtc, cursor, ct);
                return Results.Ok(page);
            }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        })
        .WithName("AdminGetProductHistory")
        .RequireAuthorization("ReadOnly")
        .RequireRateLimiting("global");

        return app;
    }
}
