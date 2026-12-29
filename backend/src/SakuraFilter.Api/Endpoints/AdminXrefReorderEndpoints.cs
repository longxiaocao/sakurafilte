using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;
using NpgsqlTypes;
using SakuraFilter.Api.Extensions;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.Entities;
using SakuraFilter.Infrastructure.Data;

namespace SakuraFilter.Api.Endpoints;

/// <summary>
/// V2 Task 2.1: OEM 3 排序管理端点 (修复漏洞 13)
/// 用途: 后台管理"OEM 3 优先展示"(类竞价排名),拖拽排序后批量保存
/// 设计:
///   - 路由组 /api/admin/xrefs/reorder (admin 角色要求, 由 Program.cs 全局 AddPolicy 兜底)
///   - 单条更新走 xmin 乐观锁 (修复漏洞 13: 防止两个管理员同时改同一 OEM 3 互相覆盖)
///   - 批量更新用事务 (全成功或全回滚,避免部分写入导致排序错乱)
///   - 冲突返回 409 XREF_CONFLICT, 前端提示"刷新重试"
/// </summary>
public static class AdminXrefReorderEndpoints
{
    public static IEndpointRouteBuilder MapAdminXrefReorderEndpoints(this IEndpointRouteBuilder app)
    {
        // WHY: 权限细分 — OEM 排序查看 viewer 可读, 修改属数据维护 (operator 职责)
        var group = app.MapGroup("/api/admin/xrefs/reorder").WithTags("AdminXrefReorder");

        // ===== Task 2.1.2: GET /brands — 返回 Brand 列表 (brand / sortOrder / oem3Count) =====
        //   改进 2.1: IMemoryCache 5 分钟缓存 (brand 字典变更频率低, 避免每次聚合查询)
        //   失效时机: POST / 排序更新后自动清缓存 (见下方 POST 端点)
        group.MapGet("/brands", async (
            ProductDbContext db,
            IMemoryCache cache,
            CancellationToken ct) =>
        {
            const string cacheKey = "xref.brands.list";
            if (cache.TryGetValue(cacheKey, out List<object>? cached) && cached != null)
                return Results.Ok(new { brands = cached });

            // 取 XrefOemBrand 字典 (仅未软删除),LEFT JOIN cross_references 统计白名单内 OEM 3 数量
            // WHY LEFT JOIN: 即使 brand 下白名单为空, 字典仍展示 (count=0),便于管理员清理
            // WHY 字典始终展示: 品牌字典独立于白名单数据, 不应因白名单为空而隐藏品牌
            //   上一版 where x != null && x.SortOrder > 0 导致白名单清空后品牌列表为空,
            //   用户无法选择品牌新增白名单 (用户反馈: "品牌列表为空, 没办法直接维护")
            // 🔧 P0 fix: 之前 where x == null || (!x.IsDiscontinued && x.SortOrder > 0) 仍有 bug:
            //   当品牌有关联产品但 sort_order=0 (白名单清空) 时, x != null 且不满足 sort_order>0,
            //   品牌被错误过滤掉, 只剩 1 条记录; 正确做法是 WHERE 不过滤关联产品, 改在 COUNT 用条件聚合
            // oem3Count 用条件聚合: 仅统计白名单内 (x != null && !x.IsDiscontinued && x.SortOrder > 0)
            var brands = await (
                from b in db.XrefOemBrands.AsNoTracking()
                where b.DeletedAt == null
                join x in db.CrossReferences.AsNoTracking()
                    on b.Brand equals x.OemBrand into bx
                from x in bx.DefaultIfEmpty()
                group x by new { b.Id, b.Brand, b.SortOrder } into g
                orderby g.Key.SortOrder, g.Key.Brand
                select new
                {
                    // 🔧 fix(2026-12-07 走查): 返回字典 id — 品牌列表需要支持拖拽调整展示顺序,
                    //   重排接口按 id 定位 (brand 大小写/空格历史上不唯一, 不能用 name 作主键)。
                    id = g.Key.Id,
                    brand = g.Key.Brand,
                    sortOrder = g.Key.SortOrder,
                    oem3Count = g.Count(x => x != null && !x.IsDiscontinued && x.IsWhitelisted),
                    // 🔧 fix(2026-12-07 走查): 同时给出该品牌全部 OEM 3 条数。
                    //   白名单默认为空时整列都是 0, 看起来像"这个品牌没数据",
                    //   而实际上 SF 有 22,018 条候选 — 两个数一起展示才能区分"没数据"和"还没加白名单"。
                    totalCount = g.Count(x => x != null && !x.IsDiscontinued)
                }).ToListAsync(ct);

            var result = brands.Cast<object>().ToList();
            // V24-F85: 用 SetWithSize 替代手写 MemoryCacheEntryOptions (避免再次遗漏 Size 声明)
            cache.SetWithSize(cacheKey, result, TimeSpan.FromMinutes(5));
            return Results.Ok(new { brands = result });
        })
        .WithSummary("获取 OEM 品牌列表 (含 sortOrder + oem3Count, 按 sortOrder 排序)")
        .WithName("AdminXrefReorder_ListBrands").RequireAuthorization("ReadOnly");

        // ===== 白名单改造: POST /brands — 新增品牌到 xref_oem_brand 字典 =====
        //   用户需求: 品牌应可独立新增, 新增后即可在该品牌下添加白名单
        //   幂等性: 若品牌已存在 (未软删) 返 409; 若曾软删则恢复 (DeletedAt = null)
        //   sort_order: 新增时 = max(sort_order) + 1, 排到字典末尾 (便于管理员后续拖拽调整)
        //   安全: trim + 非空校验, 防止空白品牌名入库
        group.MapPost("/brands", async (
            XrefBrandCreatePayload req,
            ProductDbContext db,
            IMemoryCache cache,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var logger = loggerFactory.CreateLogger("AdminXrefReorder");
            if (req == null || string.IsNullOrWhiteSpace(req.Brand))
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "缺少参数", Status = StatusCodes.Status400BadRequest, Detail = "brand 必填"
                });

            var brand = req.Brand.Trim();
            if (brand.Length > 100)
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "参数过长", Status = StatusCodes.Status400BadRequest,
                    Detail = "brand 长度不能超过 100 字符"
                });

            // 检查是否已存在 (含软删除记录, 用于判断是新增还是恢复)
            var existing = await db.XrefOemBrands
                .Where(b => b.Brand == brand)
                .FirstOrDefaultAsync(ct);

            if (existing != null && existing.DeletedAt == null)
                return Results.Conflict(new ProblemDetails
                {
                    Type = "https://sakurafilter.com/errors/brand-exists",
                    Title = "品牌已存在",
                    Status = StatusCodes.Status409Conflict,
                    Detail = $"品牌 '{brand}' 已存在于字典中, 无法重复新增",
                    Extensions = { ["errorCode"] = "BRAND_EXISTS" }
                });

            if (existing != null)
            {
                // 恢复软删除记录 (保留原 sort_order, 避免重新计算末尾位置)
                existing.DeletedAt = null;
                existing.UpdatedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                cache.Remove("xref.brands.list");
                logger.LogInformation("品牌字典恢复 (软删恢复): brand={Brand} sortOrder={SortOrder}", brand, existing.SortOrder);
                return Results.Created($"/api/admin/xrefs/reorder/brands/{Uri.EscapeDataString(brand)}", new
                {
                    brand = existing.Brand,
                    sortOrder = existing.SortOrder,
                    oem3Count = 0,
                    restored = true
                });
            }

            // 新增: sort_order = max(sort_order) + 1, 排到字典末尾
            //   边界: 字典为空时 max 为 null → sort_order = 1
            var maxSortOrder = await db.XrefOemBrands
                .Where(b => b.DeletedAt == null)
                .Select(b => (int?)b.SortOrder)
                .MaxAsync(ct) ?? 0;

            var entity = new XrefOemBrand
            {
                Brand = brand,
                SortOrder = maxSortOrder + 1,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            db.XrefOemBrands.Add(entity);
            await db.SaveChangesAsync(ct);
            cache.Remove("xref.brands.list");

            logger.LogInformation("品牌字典新增: brand={Brand} sortOrder={SortOrder}", brand, entity.SortOrder);
            return Results.Created($"/api/admin/xrefs/reorder/brands/{Uri.EscapeDataString(brand)}", new
            {
                brand = entity.Brand,
                sortOrder = entity.SortOrder,
                oem3Count = 0,
                restored = false
            });
        })
        .WithSummary("新增品牌到 xref_oem_brand 字典 (sort_order=max+1, 软删可恢复)")
        .WithName("AdminXrefReorder_CreateBrand").RequireAuthorization("Operator");

        // ===== V3(2026-08-24): DELETE /brands/{brand} — 软删品牌 (从列表移除, 数据保留) =====
        //   用户需求: "需要白名单的品牌只能新增, 不能减少" → 增加软删能力
        //   WHY 软删而非物理删: 品牌关联的 cross_references 仍保留 (产品数据不破坏)
        //   恢复: 同名"新增品牌" (POST /brands) 自动恢复 (已有 restored 逻辑)
        //   幂等: 品牌不存在或已软删均返回 404 提示 (前端刷新列表)
        group.MapDelete("/brands/{brand}", async (
            string brand,
            ProductDbContext db,
            IMemoryCache cache,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var logger = loggerFactory.CreateLogger("AdminXrefReorder");
            if (string.IsNullOrWhiteSpace(brand))
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "缺少参数", Status = StatusCodes.Status400BadRequest, Detail = "brand 必填"
                });

            var existing = await db.XrefOemBrands
                .Where(b => b.Brand == brand)
                .FirstOrDefaultAsync(ct);
            if (existing == null || existing.DeletedAt != null)
                return Results.NotFound(new ProblemDetails
                {
                    Type = "https://sakurafilter.com/errors/brand-not-found",
                    Title = "品牌不存在",
                    Status = StatusCodes.Status404NotFound,
                    Detail = $"品牌 '{brand}' 不存在或已被移除, 无需重复操作"
                });

            existing.DeletedAt = DateTime.UtcNow;
            existing.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            cache.Remove("xref.brands.list");

            logger.LogInformation("品牌软删: brand={Brand}", brand);
            return Results.Ok(new { brand, removed = true, hint = "同名'新增品牌'可恢复" });
        })
        .WithSummary("软删品牌 (xref_oem_brand.deleted_at=now, 数据保留; 同名新增可恢复)")
        .WithName("AdminXrefReorder_DeleteBrand");

        // ===== Task 2.1.3: GET /?oemBrand=BOSCH — 返回某 Brand 下白名单内 OEM 3 列表 =====
        //   V24-F86: 加分页 (page/pageSize) + 搜索 (q, oemNo3 模糊匹配), 解决全量加载卡顿
        //   WHY 分页: 单 Brand 下 OEM 3 可达数千条, 全量加载导致前端渲染卡顿
        //   边界: pageSize 上限 200, 防止恶意大页请求; 拖拽排序仅在当前页内生效
        //   白名单改造: WHERE 加 x.SortOrder > 0, 仅返回白名单内产品 (sort_order = 0 视为未维护排末尾, 不在此列表)
        //     白名单通常不超过几十条, 分页主要用于边界情况
        // 🔧 fix(2026-12-07 走查): 加 includeNotWhitelisted — 「添加白名单」弹窗要展示"该品牌有什么",
        //   而白名单默认是空的 (实测 529,491 条 cross_references 里 is_whitelisted 全为 false),
        //   只查白名单等于永远给不出候选, 用户反馈"添加界面应该展示这个品牌的东西"就是这个原因。
        group.MapGet("/", async (
            [FromQuery(Name = "oemBrand")] string oemBrand,
            [FromQuery(Name = "page")] int? page,
            [FromQuery(Name = "pageSize")] int? pageSize,
            [FromQuery(Name = "q")] string? q,
            [FromQuery(Name = "includeNotWhitelisted")] bool? includeNotWhitelisted,
            ProductDbContext db,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(oemBrand))
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "缺少参数",
                    Status = StatusCodes.Status400BadRequest,
                    Detail = "oemBrand 参数必填"
                });

            // 分页参数归一化 (默认 page=1, pageSize=50; 上限 200 防止大页攻击)
            var pageNum = page ?? 1;
            var pageSizeNum = pageSize ?? 50;
            if (pageNum < 1) pageNum = 1;
            if (pageSizeNum < 1) pageSizeNum = 50;
            if (pageSizeNum > 200) pageSizeNum = 200;

            // P1-5: 查询 xref_oem_brand 表获取 brandSortOrder (spec L729-770 要求顶层返回)
            //   WHY 顶层暴露: 前端拖拽排序时需显示该 brand 在字典中的排序位次
            var brandSortOrder = await db.XrefOemBrands
                .AsNoTracking()
                .Where(b => b.Brand == oemBrand && b.DeletedAt == null)
                .Select(b => (int?)b.SortOrder)
                .FirstOrDefaultAsync(ct);

            // 基础查询: join products 取 mr1, 过滤未软删 + 仅白名单内 (sort_order > 0)
            //   q 模糊匹配 oemNo3 (PostgreSQL ILike 不区分大小写)
            //   includeNotWhitelisted=true 时放开白名单限制 (仅供「添加白名单」挑选用)
            var onlyWhitelisted = includeNotWhitelisted != true;
            var query = from x in db.CrossReferences.AsNoTracking()
                        where x.OemBrand == oemBrand && !x.IsDiscontinued && (!onlyWhitelisted || x.IsWhitelisted)
                        join p in db.Products.AsNoTracking() on x.ProductId equals p.Id
                        where string.IsNullOrWhiteSpace(q)
                              || (x.OemNo3 != null && EF.Functions.ILike(x.OemNo3, "%" + q + "%"))
                        orderby x.SortOrder, x.OemNo3
                        select new
                        {
                            id = x.Id,  // 🔧 fix: 联调发现 oemNo3 不唯一, 必须用 Id 主键定位
                            // 🔧 fix(2026-12-07 走查): 暴露 productId — 添加白名单弹窗要能从"本品牌已有产品"里选,
                            //   选中后直接带出 productId, 不必再到全库产品搜索里二次查找。
                            productId = x.ProductId,
                            oemNo3 = x.OemNo3,
                            sortOrder = x.SortOrder,
                            mr1 = p.Mr1,
                            isPublished = x.IsPublished,
                            // 🔧 fix(2026-12-07 走查): 一并回传白名单标记, 弹窗里对"已在白名单"的条目给出提示
                            isWhitelisted = x.IsWhitelisted,
                            rowVersion = x.RowVersion  // xmin 乐观锁令牌, 透传给前端
                        };

            var total = await query.CountAsync(ct);
            var items = await query
                .Skip((pageNum - 1) * pageSizeNum)
                .Take(pageSizeNum)
                .ToListAsync(ct);

            var totalPages = pageSizeNum == 0 ? 0 : (int)Math.Ceiling(total / (double)pageSizeNum);

            return Results.Ok(new
            {
                oemBrand,
                brandSortOrder,
                items,
                total,
                page = pageNum,
                pageSize = pageSizeNum,
                totalPages
            });
        })
        .WithSummary("获取指定 Brand 下白名单内 OEM 3 列表 (sort_order > 0, 分页 + oemNo3 搜索, 含 rowVersion 乐观锁令牌)")
        .WithName("AdminXrefReorder_ListByBrand").RequireAuthorization("ReadOnly");

        // ===== V24-F86: GET /items/{id} — 取单条 cross_reference 详情 (编辑回填用) =====
        group.MapGet("/items/{id:long}", async (
            long id,
            ProductDbContext db,
            CancellationToken ct) =>
        {
            var item = await (
                from x in db.CrossReferences.AsNoTracking()
                where x.Id == id
                join p in db.Products.AsNoTracking() on x.ProductId equals p.Id
                select new
                {
                    id = x.Id,
                    productId = x.ProductId,
                    productName1 = x.ProductName1,
                    oemBrand = x.OemBrand,
                    oemNo3 = x.OemNo3,
                    oem2 = x.Oem2,
                    sortOrder = x.SortOrder,
                    machineType = x.MachineType,
                    isPublished = x.IsPublished,
                    isDiscontinued = x.IsDiscontinued,
                    mr1 = p.Mr1,
                    rowVersion = x.RowVersion
                }).FirstOrDefaultAsync(ct);

            if (item == null)
                return Results.NotFound(new ProblemDetails
                {
                    Title = "OEM 3 不存在",
                    Status = StatusCodes.Status404NotFound,
                    Detail = $"id={id} 未找到或已删除"
                });

            return Results.Ok(item);
        })
        .WithSummary("获取单条 cross_reference 详情 (编辑回填用, 含 rowVersion)")
        .WithName("AdminXrefReorder_GetItem").RequireAuthorization("ReadOnly");

        // ===== V24-F86: POST /items — 新增单条 cross_reference (白名单改造: 新增即入白名单) =====
        //   校验: productId 必须存在于 products 表
        //   触发: search_index_pending 重建该产品 Meili 文档 (OEM 3 列表变化)
        //   白名单改造: SortOrder = max(sort_order) + 1, 新增即视为白名单内 (sort_order > 0)
        group.MapPost("/items", async (
            XrefItemCreatePayload req,
            ProductDbContext db,
            NpgsqlDataSource dataSource,
            IMemoryCache cache,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var logger = loggerFactory.CreateLogger("AdminXrefReorder");
            // 参数校验 (与原实现一致)
            if (req.ProductId <= 0)
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "缺少参数", Status = StatusCodes.Status400BadRequest, Detail = "productId 必填"
                });
            if (string.IsNullOrWhiteSpace(req.OemBrand))
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "缺少参数", Status = StatusCodes.Status400BadRequest, Detail = "oemBrand 必填"
                });
            if (string.IsNullOrWhiteSpace(req.OemNo3))
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "缺少参数", Status = StatusCodes.Status400BadRequest, Detail = "oemNo3 必填"
                });

            // 校验 product_id 存在于 public 投影 (同时取 ProductName1 回填响应, 保持数据一致)
            var product = await db.Products.AsNoTracking()
                .Where(p => p.Id == req.ProductId)
                .Select(p => new { p.Id, p.ProductName1 })
                .FirstOrDefaultAsync(ct);
            if (product == null)
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "产品不存在",
                    Status = StatusCodes.Status400BadRequest,
                    Detail = $"productId={req.ProductId} 在 products 表中未找到"
                });

            // 阶段 C-1: 写路径收敛到 catalog：
            //   catalog.whitelist_admin_xref 在同一事务内把既有投影行收编为 catalog 交叉号
            //   (或按产品+品牌+OEM3 新建目录交叉号) → 写 catalog.oem_cross_reference_admin →
            //   派生同步 public.cross_references 投影并返回最新 id/rowVersion。
            await using var conn = await dataSource.OpenConnectionAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);
            try
            {
                // 既有实现按 (oem_brand, oem_no_3) 找已有行升级为白名单；保持相同匹配语义
                long? existingLegacyId = null;
                await using (var findCmd = new NpgsqlCommand(
                    "SELECT id FROM public.cross_references WHERE oem_brand = @brand AND oem_no_3 = @no3 ORDER BY id LIMIT 1;",
                    conn, tx))
                {
                    findCmd.Parameters.AddWithValue("brand", req.OemBrand);
                    findCmd.Parameters.AddWithValue("no3", req.OemNo3);
                    if (await findCmd.ExecuteScalarAsync(ct) is long foundId)
                        existingLegacyId = foundId;
                }

                long newId;
                uint newRowVersion;
                int newSortOrder;
                await using (var cmd = new NpgsqlCommand(
                    "SELECT legacy_xref_id, row_version, sort_order FROM catalog.whitelist_admin_xref(@pid, @existing, @brand, @no3, @oem2, @mt, @pub);",
                    conn, tx))
                {
                    cmd.Parameters.AddWithValue("pid", req.ProductId);
                    cmd.Parameters.AddWithValue("existing", NpgsqlDbType.Bigint,
                        (object?)existingLegacyId ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("brand", req.OemBrand);
                    cmd.Parameters.AddWithValue("no3", req.OemNo3);
                    cmd.Parameters.AddWithValue("oem2", NpgsqlDbType.Text,
                        (object?)(string.IsNullOrWhiteSpace(req.Oem2) ? null : req.Oem2) ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("mt", NpgsqlDbType.Text,
                        (object?)(string.IsNullOrWhiteSpace(req.MachineType) ? null : req.MachineType) ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("pub", req.IsPublished);
                    await using var reader = await cmd.ExecuteReaderAsync(ct);
                    if (!await reader.ReadAsync(ct))
                        throw new InvalidOperationException("whitelist_admin_xref 未返回结果");
                    newId = reader.GetInt64(0);
                    newRowVersion = uint.Parse(reader.GetString(1), CultureInfo.InvariantCulture);
                    newSortOrder = reader.GetInt32(2);
                }

                // V24-F51: 触发 search_index_pending 重建该产品 Meili 文档
                await EnqueueIndexRebuildAsync(conn, tx, req.ProductId, logger, ct);

                await tx.CommitAsync(ct);
                // 清 brand 列表缓存 (oem3Count 变化)
                cache.Remove("xref.brands.list");

                logger.LogInformation("OEM 3 新增到白名单成功(catalog): id={Id} brand={Brand} oemNo3={OemNo3} productId={ProductId} sortOrder={SortOrder}",
                    newId, req.OemBrand, req.OemNo3, req.ProductId, newSortOrder);

                return Results.Created($"/api/admin/xrefs/reorder/items/{newId}", new
                {
                    id = newId,
                    productId = req.ProductId,
                    productName1 = product.ProductName1,
                    oemBrand = req.OemBrand,
                    oemNo3 = req.OemNo3,
                    oem2 = req.Oem2,
                    sortOrder = newSortOrder,
                    machineType = string.IsNullOrWhiteSpace(req.MachineType) ? "others" : req.MachineType,
                    isPublished = req.IsPublished,
                    isDiscontinued = false,
                    rowVersion = newRowVersion
                });
            }
            catch (PostgresException ex) when (ex.SqlState == "P0002")
            {
                await tx.RollbackAsync(ct);
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "产品未进入目录层",
                    Status = StatusCodes.Status400BadRequest,
                    Detail = $"productId={req.ProductId} 尚未映射到 catalog 目录产品，无法维护 OEM 3 白名单"
                });
            }
            catch (PostgresException ex) when (ex.SqlState == "23505")
            {
                await tx.RollbackAsync(ct);
                return Results.Conflict(new ProblemDetails
                {
                    Type = "https://sakurafilter.com/errors/xref-conflict",
                    Title = "OEM 3 已存在",
                    Status = StatusCodes.Status409Conflict,
                    Detail = $"品牌 '{req.OemBrand}' 下的 OEM 3 '{req.OemNo3}' 在该产品目录中已存在或冲突",
                    Extensions = { ["errorCode"] = "XREF_CONFLICT" }
                });
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync(ct);
                logger.LogError(ex, "OEM 3 新增失败: brand={Brand} oemNo3={OemNo3}", req.OemBrand, req.OemNo3);
                throw;
            }
        })
        .WithSummary("新增单条 cross_reference (校验 productId 存在, sort_order=max+1 入白名单, 触发索引重建)")
        .WithName("AdminXrefReorder_CreateItem").RequireAuthorization("Operator");

        // ===== V24-F86: PUT /items/{id} — 编辑单条 (oemNo3 / isPublished / machineType), xmin 乐观锁 =====
        group.MapPut("/items/{id:long}", async (
            long id,
            XrefItemUpdatePayload req,
            ProductDbContext db,
            NpgsqlDataSource dataSource,
            IMemoryCache cache,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var logger = loggerFactory.CreateLogger("AdminXrefReorder");
            if (string.IsNullOrWhiteSpace(req.OemNo3))
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "缺少参数", Status = StatusCodes.Status400BadRequest, Detail = "oemNo3 必填"
                });

            // 先取 productId (用于 404 判断与触发索引重建, 不受乐观锁影响)
            var productId = await db.CrossReferences.AsNoTracking()
                .Where(x => x.Id == id)
                .Select(x => (long?)x.ProductId)
                .FirstOrDefaultAsync(ct);
            if (productId == null)
                return Results.NotFound(new ProblemDetails
                {
                    Title = "OEM 3 不存在", Status = StatusCodes.Status404NotFound, Detail = $"id={id} 未找到"
                });

            await using var conn = await dataSource.OpenConnectionAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);
            try
            {
                // 阶段 C-1: xmin 乐观锁校验与 catalog 写入/投影同步在同一个 catalog 函数事务内完成。
                //   UPDATE catalog.oem_cross_references.oem_no_3 / admin.is_published,machine_type
                //   → sync_public_xref 派生更新 public 投影并返回新 xmin。
                bool ok;
                string rowVersionText;
                long legacyProductId;
                await using (var cmd = new NpgsqlCommand(
                    "SELECT ok, row_version, legacy_product_id FROM catalog.update_admin_xref(@id, @rv, @no3, @pub, @mt);",
                    conn, tx))
                {
                    cmd.Parameters.AddWithValue("id", id);
                    cmd.Parameters.AddWithValue("rv", req.RowVersion.ToString(CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("no3", req.OemNo3);
                    cmd.Parameters.AddWithValue("pub", req.IsPublished);
                    cmd.Parameters.AddWithValue("mt", NpgsqlDbType.Text,
                        (object?)(string.IsNullOrWhiteSpace(req.MachineType) ? null : req.MachineType) ?? DBNull.Value);
                    await using var reader = await cmd.ExecuteReaderAsync(ct);
                    if (!await reader.ReadAsync(ct))
                        throw new InvalidOperationException("update_admin_xref 未返回结果");
                    ok = reader.GetBoolean(0);
                    rowVersionText = reader.IsDBNull(1) ? "" : reader.GetString(1);
                    legacyProductId = reader.IsDBNull(2) ? productId.Value : reader.GetInt64(2);
                }

                if (!ok)
                {
                    await tx.RollbackAsync(ct);
                    return Results.Conflict(new ProblemDetails
                    {
                        Type = "https://sakurafilter.com/errors/xref-conflict",
                        Title = "OEM 3 编辑冲突",
                        Status = StatusCodes.Status409Conflict,
                        Detail = $"id={id} 已被其他用户修改, 请刷新重试",
                        Extensions = { ["errorCode"] = "XREF_CONFLICT" }
                    });
                }

                // V24-F51: 触发索引重建 (oemNo3 / isPublished / machineType 变化影响搜索文档)
                await EnqueueIndexRebuildAsync(conn, tx, legacyProductId, logger, ct);

                await tx.CommitAsync(ct);
                cache.Remove("xref.brands.list");

                var newRowVersion = uint.Parse(rowVersionText, CultureInfo.InvariantCulture);
                logger.LogInformation("OEM 3 编辑成功(catalog): id={Id} oemNo3={OemNo3}", id, req.OemNo3);
                return Results.Ok(new { id, rowVersion = newRowVersion });
            }
            catch (PostgresException ex) when (ex.SqlState == "23505")
            {
                await tx.RollbackAsync(ct);
                return Results.Conflict(new ProblemDetails
                {
                    Type = "https://sakurafilter.com/errors/xref-conflict",
                    Title = "OEM 3 编辑冲突",
                    Status = StatusCodes.Status409Conflict,
                    Detail = $"目标 OEM 3 '{req.OemNo3}' 在该产品目录中已存在, 无法重复编辑",
                    Extensions = { ["errorCode"] = "XREF_CONFLICT" }
                });
            }
            catch (PostgresException ex) when (ex.SqlState == "P0002")
            {
                await tx.RollbackAsync(ct);
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "产品未进入目录层",
                    Status = StatusCodes.Status400BadRequest,
                    Detail = $"id={id} 关联产品尚未映射到 catalog 目录产品，无法编辑 OEM 3"
                });
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync(ct);
                logger.LogError(ex, "OEM 3 编辑失败: id={Id}", id);
                throw;
            }
        })
        .WithSummary("编辑单条 cross_reference (oemNo3/isPublished/machineType, 含 xmin 乐观锁)")
        .WithName("AdminXrefReorder_UpdateItem").RequireAuthorization("Operator");

        // ===== V24-F86: DELETE /items/{id} — 从白名单移除 (置 sort_order=0, 不删产品本身) =====
        //   白名单改造: 原"软删 is_discontinued=true" 改为"从白名单移除 sort_order=0"
        //   WHY 不软删: 产品本身仍可被搜索 (PostgresSearchProvider 兜底), 仅不再优先展示
        //   WHY 触发索引重建: sort_order 变化影响 Meili 文档的排序权重, 需重建
        //   rowVersion 通过 query 传递 (DELETE 通常无 body)
        group.MapDelete("/items/{id:long}", async (
            long id,
            [FromQuery(Name = "rowVersion")] uint? rowVersion,
            ProductDbContext db,
            NpgsqlDataSource dataSource,
            IMemoryCache cache,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var logger = loggerFactory.CreateLogger("AdminXrefReorder");

            // 先取 productId + 当前状态 (用于 404/400 校验 + 触发索引重建)
            var info = await db.CrossReferences.AsNoTracking()
                .Where(x => x.Id == id)
                .Select(x => new { x.ProductId, x.SortOrder, x.IsDiscontinued, x.IsWhitelisted })
                .FirstOrDefaultAsync(ct);
            if (info == null)
                return Results.NotFound(new ProblemDetails
                {
                    Title = "OEM 3 不存在", Status = StatusCodes.Status404NotFound, Detail = $"id={id} 未找到"
                });
            if (info.IsDiscontinued)
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "已软删", Status = StatusCodes.Status400BadRequest,
                    Detail = $"id={id} 已是软删状态, 无法操作白名单"
                });
            if (!info.IsWhitelisted)
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "不在白名单内", Status = StatusCodes.Status400BadRequest,
                    Detail = $"id={id} 当前未在白名单内 (is_whitelisted=false), 无需移除"
                });

            await using var conn = await dataSource.OpenConnectionAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);
            try
            {
                // 阶段 C-1: 白名单移除先写 catalog 管理字段 (is_whitelisted=false, sort_order=0)
                //   → sync_public_xref 派生同步 public 投影；可选 xmin 由 catalog 函数校验。
                bool ok;
                long legacyProductId;
                await using (var cmd = new NpgsqlCommand(
                    "SELECT ok, legacy_product_id FROM catalog.remove_admin_xref(@id, @rv);", conn, tx))
                {
                    cmd.Parameters.AddWithValue("id", id);
                    cmd.Parameters.AddWithValue("rv", NpgsqlDbType.Text,
                        (object?)(rowVersion.HasValue ? rowVersion.Value.ToString(CultureInfo.InvariantCulture) : null) ?? DBNull.Value);
                    await using var reader = await cmd.ExecuteReaderAsync(ct);
                    if (!await reader.ReadAsync(ct))
                        throw new InvalidOperationException("remove_admin_xref 未返回结果");
                    ok = reader.GetBoolean(0);
                    legacyProductId = reader.IsDBNull(1) ? info.ProductId : reader.GetInt64(1);
                }

                if (!ok)
                {
                    await tx.RollbackAsync(ct);
                    return Results.Conflict(new ProblemDetails
                    {
                        Type = "https://sakurafilter.com/errors/xref-conflict",
                        Title = "OEM 3 移除冲突",
                        Status = StatusCodes.Status409Conflict,
                        Detail = $"id={id} 已被其他用户修改, 请刷新重试",
                        Extensions = { ["errorCode"] = "XREF_CONFLICT" }
                    });
                }

                // V24-F51: 触发索引重建 (sort_order 变化影响 Meili 排序权重)
                await EnqueueIndexRebuildAsync(conn, tx, legacyProductId, logger, ct);

                await tx.CommitAsync(ct);
                cache.Remove("xref.brands.list");

                logger.LogInformation("OEM 3 从白名单移除成功(catalog): id={Id} productId={ProductId} (sort_order 置 0, 产品未删除)",
                    id, legacyProductId);
                return Results.Ok(new { id, sortOrder = 0, removedFromWhitelist = true });
            }
            catch (PostgresException ex) when (ex.SqlState == "P0002")
            {
                await tx.RollbackAsync(ct);
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "产品未进入目录层",
                    Status = StatusCodes.Status400BadRequest,
                    Detail = $"id={id} 关联产品尚未映射到 catalog 目录产品，无法移除白名单"
                });
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync(ct);
                logger.LogError(ex, "OEM 3 从白名单移除失败: id={Id}", id);
                throw;
            }
        })
        .WithSummary("从白名单移除单条 cross_reference (置 sort_order=0, 不删产品本身, 含可选 xmin 乐观锁)")
        .WithName("AdminXrefReorder_DeleteItem").RequireAuthorization("Operator");

        // ===== Task 2.1.4/2.1.5/2.1.6: POST / — 批量更新 sort_order (含乐观锁 + 事务) =====
        group.MapPost("/", async (
            XrefReorderRequest req,
            NpgsqlDataSource dataSource,
            IMemoryCache cache,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            var logger = loggerFactory.CreateLogger("AdminXrefReorder");
            if (string.IsNullOrWhiteSpace(req.OemBrand))
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "缺少参数",
                    Status = StatusCodes.Status400BadRequest,
                    Detail = "oemBrand 必填"
                });
            if (req.Items == null || req.Items.Count == 0)
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "缺少参数",
                    Status = StatusCodes.Status400BadRequest,
                    Detail = "items 不能为空"
                });

            // 事务: 全成功或全回滚 (避免部分写入导致排序错乱)
            await using var conn = await dataSource.OpenConnectionAsync(ct);
            await using var tx = await conn.BeginTransactionAsync(ct);
            try
            {
                // 阶段 C-1: 每条经 catalog.set_admin_xref_sort_order 完成
                //   xmin 乐观锁校验(FOR UPDATE + xmin 文本比对) → 写 catalog 管理字段 →
                //   sync_public_xref 派生更新 public 投影并返回受影响 legacy productId。
                var productIds = new HashSet<long>();
                foreach (var item in req.Items)
                {
                    bool ok;
                    long legacyProductId;
                    await using (var cmd = new NpgsqlCommand(
                        "SELECT ok, legacy_product_id FROM catalog.set_admin_xref_sort_order(@id, @sort, @rv);",
                        conn, tx))
                    {
                        cmd.Parameters.AddWithValue("id", item.Id);
                        cmd.Parameters.AddWithValue("sort", item.SortOrder);
                        cmd.Parameters.AddWithValue("rv", item.RowVersion.ToString(CultureInfo.InvariantCulture));
                        await using var reader = await cmd.ExecuteReaderAsync(ct);
                        if (!await reader.ReadAsync(ct))
                            throw new InvalidOperationException(
                                $"XREF_CONFLICT: OEM 3 '{item.OemNo3}' 排序更新冲突 (已被其他用户修改或已删除), 请刷新重试");
                        ok = reader.GetBoolean(0);
                        legacyProductId = reader.IsDBNull(1) ? 0 : reader.GetInt64(1);
                    }
                    if (!ok)
                    {
                        // xmin 不匹配 (其他人改过) 或 OEM 3 不存在 → 回滚并返回 409 XREF_CONFLICT
                        throw new InvalidOperationException(
                            $"XREF_CONFLICT: OEM 3 '{item.OemNo3}' 排序更新冲突 (已被其他用户修改或已删除), 请刷新重试");
                    }
                    if (legacyProductId > 0)
                        productIds.Add(legacyProductId);
                }

                // WHY 触发索引重建: sort_order 变化影响 Meili 文档的 oem_list_sort_order_min 排序权重
                foreach (var pid in productIds)
                {
                    await EnqueueIndexRebuildAsync(conn, tx, pid, logger, ct);
                }

                await tx.CommitAsync(ct);
                // 改进 2.1: 排序更新成功后清 brand 列表缓存 (oem3Count 可能变化)
                cache.Remove("xref.brands.list");
                logger.LogInformation("OEM 3 批量排序更新成功(catalog): brand={Brand} count={Count} 索引重建入队 {IndexCount} 条",
                    req.OemBrand, req.Items.Count, productIds.Count);
                return Results.Ok(new { updated = req.Items.Count, oemBrand = req.OemBrand, indexRebuildEnqueued = productIds.Count });
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("XREF_CONFLICT"))
            {
                await tx.RollbackAsync(ct);
                return Results.Conflict(new ProblemDetails
                {
                    Type = "https://sakurafilter.com/errors/xref-conflict",
                    Title = "OEM 3 排序冲突",
                    Status = StatusCodes.Status409Conflict,
                    Detail = ex.Message,
                    Extensions = { ["errorCode"] = "XREF_CONFLICT" }
                });
            }
            catch (PostgresException ex) when (ex.SqlState == "P0002")
            {
                await tx.RollbackAsync(ct);
                return Results.BadRequest(new ProblemDetails
                {
                    Title = "产品未进入目录层",
                    Status = StatusCodes.Status400BadRequest,
                    Detail = "待排序 OEM 3 关联产品尚未映射到 catalog 目录产品，无法更新排序"
                });
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync(ct);
                logger.LogError(ex, "OEM 3 批量排序更新失败: brand={Brand}", req.OemBrand);
                throw;
            }
        })
        .WithSummary("批量更新某 Brand 下 OEM 3 的 sort_order (catalog 管理字段 + public 派生同步, xmin 乐观锁)")
        .WithName("AdminXrefReorder_Update").RequireAuthorization("Operator");

        return app;
    }

    // ===== V24-F86: 单条 CRUD 触发 search_index_pending 重建 (复用 OemBrandDictService.ApplyChangeAsync 模式) =====
    //
    /// <summary>
    /// 单条 cross_reference 变更后, 为对应产品写入 search_index_pending 重建信号
    ///   - IndexReplayWorker 后台消费, 调 BuildMr1DocumentAsync 重建 Meili 文档
    ///   - oemNo3 / isPublished / machineType / isDiscontinued 变更都会影响搜索文档, 需触发重建
    ///   - 与 OemBrandDictService.ApplyChangeAsync 区别: 本方法针对单产品, 不按 brand 聚合
    /// </summary>
    private static async Task EnqueueIndexRebuildAsync(
        NpgsqlConnection conn, NpgsqlTransaction tx, long productId, ILogger logger, CancellationToken ct)
    {
        // 查询产品 Mr1 (用于 payload, IndexReplayWorker 重建时用)
        string? mr1;
        await using (var query = new NpgsqlCommand("SELECT mr_1 FROM public.products WHERE id = @pid;", conn, tx))
        {
            query.Parameters.AddWithValue("pid", productId);
            await using var reader = await query.ExecuteReaderAsync(ct);
            if (!await reader.ReadAsync(ct))
            {
                logger.LogWarning("xref 变更触发索引重建: productId={ProductId} 未找到, 跳过", productId);
                return;
            }
            mr1 = reader.IsDBNull(0) ? null : reader.GetString(0);
        }

        // 写入 search_index_pending (Operation="index", 由 IndexReplayWorker 消费重建)
        //   payload 格式与 OemBrandDictService.ApplyChangeAsync 保持一致, trigger 区分来源
        var now = DateTime.UtcNow;
        await using (var insert = new NpgsqlCommand("""
            INSERT INTO public.search_index_pending (operation, payload, retry_count, created_at, next_retry_at)
            VALUES ('index', @payload::jsonb, 0, @now, @now);
            """, conn, tx))
        {
            insert.Parameters.AddWithValue("payload",
                JsonSerializer.Serialize(new { product_id = productId, mr1, trigger = "xref_item_change" }));
            insert.Parameters.AddWithValue("now", now);
            await insert.ExecuteNonQueryAsync(ct);
        }
        logger.LogInformation("xref 变更触发产品 {ProductId} 索引重建", productId);
    }
}

/// <summary>
/// V2 Task 2.1.4: OEM 3 批量排序请求体
/// </summary>
/// <param name="OemBrand">品牌名 (与 XrefOemBrand.Brand 一致)</param>
/// <param name="Items">OEM 3 列表 (含 sortOrder + rowVersion 乐观锁令牌)</param>
public record XrefReorderRequest(
    string OemBrand,
    List<XrefReorderItem> Items
);

/// <summary>
/// V2 Task 2.1.4: OEM 3 排序单项
/// </summary>
/// <param name="Id">cross_references 表主键 (联调发现 oemNo3 不唯一, 必须用 Id 主键定位)</param>
/// <param name="OemNo3">OEM 3 号 (仅前端展示用, 不参与 UPDATE WHERE)</param>
/// <param name="SortOrder">新排序值 (类竞价排名, 数值越小越靠前)</param>
/// <param name="RowVersion">xmin 乐观锁令牌 (GET 接口返回的 rowVersion, 透传回来比对)</param>
public record XrefReorderItem(
    long Id,
    string OemNo3,
    int SortOrder,
    uint RowVersion
);

/// <summary>
/// V24-F86: OEM 3 新增请求体 (POST /items)
/// </summary>
/// <param name="ProductId">关联产品 ID (必须存在于 products 表)</param>
/// <param name="OemBrand">OEM 品牌名 (与 XrefOemBrand.Brand 一致)</param>
/// <param name="OemNo3">OEM 3 号 (对外展示主键)</param>
/// <param name="Oem2">OEM 2 号 (可空)</param>
/// <param name="MachineType">机型类型 (缺省 "others")</param>
/// <param name="IsPublished">是否发布 (默认 true)</param>
public record XrefItemCreatePayload(
    long ProductId,
    string OemBrand,
    string OemNo3,
    string? Oem2,
    string? MachineType,
    bool IsPublished
);

/// <summary>
/// V24-F86: OEM 3 编辑请求体 (PUT /items/{id}), 含 xmin 乐观锁令牌
/// </summary>
/// <param name="OemNo3">OEM 3 号</param>
/// <param name="MachineType">机型类型</param>
/// <param name="IsPublished">是否发布</param>
/// <param name="RowVersion">xmin 乐观锁令牌 (GET 接口返回, 透传回来比对)</param>
public record XrefItemUpdatePayload(
    string OemNo3,
    string? MachineType,
    bool IsPublished,
    uint RowVersion
);

/// <summary>
/// 白名单改造: 新增品牌请求体 (POST /brands)
/// </summary>
/// <param name="Brand">品牌名 (与 XrefOemBrand.Brand 一致, 会 trim)</param>
public record XrefBrandCreatePayload(string Brand);
