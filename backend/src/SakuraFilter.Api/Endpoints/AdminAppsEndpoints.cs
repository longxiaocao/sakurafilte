using Microsoft.EntityFrameworkCore;
using SakuraFilter.Core.Entities;
using SakuraFilter.Infrastructure.Data;

namespace SakuraFilter.Api.Endpoints;

/// <summary>
/// 孤儿机型记录管理（product_id=NULL 的 MachineApplication）：分页查询 + 关联到目标产品。
/// ADR #71：原挂在 AdminEtlEndpoints.cs 内，legacy ETL 退役时原样迁出，行为不变。
/// </summary>
public static class AdminAppsEndpoints
{
    public static IEndpointRouteBuilder MapAdminAppsEndpoints(this IEndpointRouteBuilder app)
    {
        // ===== V25: 孤儿机型管理 (product_id=NULL 的 MachineApplication 记录) =====
        //   GET /api/admin/apps/orphans  — 分页列出孤儿记录 (按机型关键字搜索)
        //   PATCH /api/admin/apps/orphan/{id}/link  — 将孤儿关联到指定产品 (touch 产品 UpdatedAt 触发 Meili 同步)
        app.MapGet("/api/admin/apps/orphans", async (
            ProductDbContext db,
            CancellationToken ct,
            int page = 1,
            int pageSize = 20,
            string? keyword = null) =>
        {
            var skip = Math.Max(0, (page - 1) * pageSize);
            var cap = Math.Clamp(pageSize, 1, 100);

            IQueryable<MachineApplication> q = db.MachineApplications
                .AsNoTracking()
                .Where(m => m.ProductId == null)
                .OrderByDescending(m => m.Id);

            if (!string.IsNullOrWhiteSpace(keyword))
                q = q.Where(m =>
                    m.MachineBrand != null && m.MachineBrand!.Contains(keyword) ||
                    m.MachineModel != null && m.MachineModel!.Contains(keyword) ||
                    m.ModelName != null && m.ModelName!.Contains(keyword));

            var total = await q.CountAsync(ct);
            var items = await q
                .Select(m => new { m.Id, m.MachineBrand, m.MachineModel, m.ModelName, m.MachineCategory, m.CreatedAt })
                .Skip(skip).Take(cap)
                .ToListAsync(ct);

            return Results.Ok(new { total, page, pageSize, items });
        })
        .WithName("AdminAppsOrphans")
        .RequireAuthorization("ReadOnly");

        app.MapPatch("/api/admin/apps/orphan/{id}/link", async (
            long id,
            LinkOrphanRequest req,
            ProductDbContext db,
            ILogger<Program> logger,
            CancellationToken ct) =>
        {
            var prodId = req.ProductId;
            if (prodId <= 0)
                return Results.BadRequest(new { error = "productId 必须 > 0" });

            var appRow = await db.MachineApplications
                .AsNoTracking()
                .FirstOrDefaultAsync(m => m.Id == id && m.ProductId == null, ct);
            if (appRow == null)
                return Results.NotFound(new { error = "孤儿记录不存在或已关联" });

            var product = await db.Products
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == prodId, ct);
            if (product == null)
                return Results.NotFound(new { error = "产品不存在" });

            // 拦截重复行: 目标产品已含同品牌+机型（忽略大小写）时避免生成重复记录
            if (!string.IsNullOrWhiteSpace(appRow.MachineBrand) && !string.IsNullOrWhiteSpace(appRow.MachineModel))
            {
                var dup = await db.MachineApplications.AsNoTracking().AnyAsync(
                    m => m.ProductId == prodId
                        && m.MachineBrand != null && m.MachineBrand.ToLower() == appRow.MachineBrand!.ToLower()
                        && m.MachineModel != null && m.MachineModel.ToLower() == appRow.MachineModel!.ToLower(),
                    ct);
                if (dup)
                    return Results.Conflict(new
                    {
                        error = $"产品已包含机型 {appRow.MachineBrand} {appRow.MachineModel}, 已跳过 (避免重复)"
                    });
            }

            db.MachineApplications.Update(new MachineApplication
            {
                Id = appRow.Id,
                ProductId = prodId,
                MachineBrand = appRow.MachineBrand,
                MachineModel = appRow.MachineModel,
                ModelName = appRow.ModelName,
                MachineCategory = appRow.MachineCategory,
                CreatedAt = appRow.CreatedAt
            });
            await db.SaveChangesAsync(ct);

            // touch 产品 UpdatedAt → 触发 Meili 增量同步 (IndexReplayWorker)
            var now = DateTime.UtcNow;
            await db.Products
                .Where(p => p.Id == prodId)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.UpdatedAt, now), ct);

            logger.LogInformation("[V25] 孤儿 {Id} 已关联到产品 {ProdId} (Mr1={Mr1})", id, prodId, product.Mr1);
            return Results.Ok(new { linked = true, orphanId = id, productId = prodId, mr1 = product.Mr1 });
        })
        .WithName("AdminAppsOrphanLink")
        .RequireAuthorization("Operator");

        return app;
    }

    private record LinkOrphanRequest(long ProductId);
}
