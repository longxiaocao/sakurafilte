using Microsoft.AspNetCore.Mvc;
using SakuraFilter.Api.Services;
using SakuraFilter.Etl.Staging;

namespace SakuraFilter.Api.Endpoints;

/// <summary>
/// 正式 OEM 目录导入端点（staging -> clean -> catalog）。
/// 与旧版 legacy JSONL ETL（/api/admin/etl/*）隔离：本端点只调用 StagingImportService /
/// StagingCleanService / OemCatalogPublishService，不引用 EtlImportService，不直接写 public 表。
/// 上传与任务创建同步返回，实际导入在后台单例中执行，前端轮询任务快照。
/// </summary>
public static class AdminOemImportEndpoints
{
    private const long MaxRequestBodyBytes = 110L * 1024 * 1024;

    public static IEndpointRouteBuilder MapAdminOemImportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/oem-import").WithTags("AdminOemImport")
            .RequireRateLimiting("etl");

        group.MapGet("/template", ([FromQuery] string? kind) =>
            {
                var key = (kind ?? OemImportTemplateGenerator.SpecsKind).Trim().ToLowerInvariant();
                if (!OemImportTemplateGenerator.IsValidKind(key))
                    return Results.BadRequest(new { error = "kind 必须是 specs / oem-numbers / applications" });
                try
                {
                    var bytes = OemImportTemplateGenerator.Build(key);
                    return Results.File(
                        bytes,
                        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                        OemImportTemplateGenerator.GetFileName(key));
                }
                catch (Exception ex)
                {
                    return Results.Problem(detail: $"模板生成失败: {ex.Message}", statusCode: 500, title: "Template Generation Failed");
                }
            })
            .WithName("AdminOemImportTemplate")
            .RequireAuthorization("ReadOnly");

        group.MapPost("/upload", async (
                IFormFile? file,
                [FromQuery] string? kind,
                OemImportJobService service,
                CancellationToken ct) =>
            {
                var key = (kind ?? string.Empty).Trim().ToLowerInvariant();
                if (!OemImportTemplateGenerator.IsValidKind(key))
                    return Results.BadRequest(new { error = "kind 必须是 specs / oem-numbers / applications" });
                if (file is null || file.Length <= 0)
                    return Results.BadRequest(new { error = "请选择要上传的 .xlsx 文件" });
                try
                {
                    var result = await service.SaveUploadAsync(key, file, ct);
                    return Results.Ok(result);
                }
                catch (ArgumentException ex)
                {
                    return Results.BadRequest(new { error = ex.Message });
                }
            })
            .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBodyBytes))
            .DisableAntiforgery()
            .Accepts<IFormFile>("multipart/form-data")
            .WithName("AdminOemImportUpload")
            .RequireAuthorization("Operator");

        group.MapPost("/jobs", (OemImportJobRequest request, OemImportJobService service) =>
            {
                var result = service.CreateJob(request);
                if (result.Conflict)
                {
                    return Results.Problem(
                        detail: result.Error,
                        statusCode: StatusCodes.Status409Conflict,
                        title: "导入任务进行中");
                }
                if (result.Job is null)
                    return Results.BadRequest(new { error = result.Error ?? "无法创建导入任务" });
                return Results.Accepted($"/api/admin/oem-import/jobs/{result.Job.JobId}", result.Job);
            })
            .WithName("AdminOemImportCreateJob")
            .RequireAuthorization("Operator");

        group.MapGet("/jobs/latest", (OemImportJobService service) =>
            {
                var job = service.GetLatestJob();
                return Results.Ok(new { job });
            })
            .WithName("AdminOemImportLatestJob")
            .RequireAuthorization("ReadOnly");

        group.MapGet("/jobs/{jobId}", (string jobId, OemImportJobService service) =>
            {
                var job = service.GetJob(jobId);
                return job is null
                    ? Results.Problem(detail: "导入任务不存在或服务已重启", statusCode: StatusCodes.Status404NotFound, title: "Job Not Found")
                    : Results.Ok(job);
            })
            .WithName("AdminOemImportGetJob")
            .RequireAuthorization("ReadOnly");

        return app;
    }
}
