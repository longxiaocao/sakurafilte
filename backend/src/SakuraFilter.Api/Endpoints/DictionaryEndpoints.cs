using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SakuraFilter.Api.Extensions;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.Interfaces;
using SakuraFilter.Core.Entities;
using SakuraFilter.Infrastructure.Data;
using System.Text;
using ClosedXML.Excel;

namespace SakuraFilter.Api.Endpoints;

// OEM 品牌 DTO（其他 7 类字典 DTO 已存在 SakuraFilter.Api.Services 命名空间下）
// 之所以单独声明：原 Program.cs 中作为顶级 record 存在，迁移到 Endpoints 命名空间下。
public record OemBrandCreateRequest(string Brand, int? SortOrder);
public record OemBrandUpdateRequest(string? Brand, int? SortOrder);
public record ImportCsvRequest(string Csv);

/// <summary>
/// 字典管理端点：admin 角色鉴权 + global 限流。
/// 8 类字典: OemBrand / ProductName1 / ProductName2 / Type / OemNo3 / Media / Machine / Engine + schema 契约。
/// </summary>
public static class DictionaryEndpoints
{
    public static IEndpointRouteBuilder MapDictionaryEndpoints(this IEndpointRouteBuilder app)
    {
        // WHY: 权限细分 (user-manual.md: operator=字典维护, viewer=只读浏览)。
        //      group 不设策略 (避免端点级 AND 叠加), 各端点按角色单独声明。
        var group = app.MapGroup("/api/admin/dict").WithTags("AdminDict")
            .RequireRateLimiting("global");

        MapOemBrandEndpoints(group);
        MapProductName1Endpoints(group);
        MapProductName2Endpoints(group);
        MapTypeEndpoints(group);
        MapOemNo3Endpoints(group);
        MapMediaEndpoints(group);
        MapMachineEndpoints(group);
        MapEngineEndpoints(group);
        MapSchemaEndpoint(group);

        return app;
    }

    // -------------------- OEM 品牌 --------------------

    private static void MapOemBrandEndpoints(IEndpointRouteBuilder group)
    {
        var g = group.MapGroup("/oem-brands");

        g.MapGet("/", async (
            [FromQuery] string? q, [FromQuery] bool? includeDeleted, [FromQuery] int? limit,
            OemBrandDictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListOemBrandsAsync(q, includeDeleted ?? false, limit, ct);
            var total = await svc.CountAsync(q, includeDeleted ?? false, ct);
            // 列表仅返回前 limit 条 (默认 500), 页脚"启用/软删"计数不能由前端对已加载项 filter,
            // 否则大字典 (如 dict_oem_no3 14 万条) 会把未加载的启用项误算成软删。
            var activeTotal = await svc.CountAsync(q, false, ct);
            return Results.Ok(new { total, activeTotal, count = items.Count, items });
        }).WithName("AdminListOemBrands").RequireAuthorization("ReadOnly");

        g.MapGet("/typeahead", async (
            [FromQuery] string? q, [FromQuery] int? limit,
            OemBrandDictService svc, CancellationToken ct) =>
        {
            var items = await svc.TypeaheadOemBrandsAsync(q, limit, ct);
            return Results.Ok(new { count = items.Count, items });
        }).WithName("AdminTypeaheadOemBrands").RequireAuthorization("ReadOnly");

        g.MapPost("/", async (
            OemBrandCreateRequest body, OemBrandDictService svc, IMemoryCache cache, HttpContext ctx, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Brand))
                return Results.BadRequest(new { error = "brand 不能为空" });
            try
            {
                var item = await svc.CreateOemBrandAsync(body.Brand, body.SortOrder, ct);
                InvalidateOemBrandListCache(cache);
                return Results.Created($"/api/admin/dict/oem-brands/{item.Id}", item);
            }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminCreateOemBrand").RequireAuthorization("Operator");

        // 🔧 fix(审查): 批量导出 CSV — 用户反馈: 无数据导入导出入口, 只能逐个添加
        g.MapGet("/export", async (OemBrandDictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListOemBrandsAsync(null, true, 100000, ct);
            var sb = new StringBuilder("brand,sortOrder,deleted\n");
            foreach (var it in items)
            {
                // 🔧 fix(审查): CSV 数据安全 — 纯数字品牌名用 ="..." 公式包裹 (Excel 打开不转数字/丢前导零)
                string brand;
                if (it.Brand.Length > 1 && it.Brand.All(char.IsDigit)) brand = $"=\"{it.Brand}\"";
                else if (it.Brand.Contains(',') || it.Brand.Contains('"')) brand = $"\"{it.Brand.Replace("\"", "\"\"")}\"";
                else brand = it.Brand;
                sb.AppendLine($"{brand},{it.SortOrder},{(it.DeletedAt == null ? 0 : 1)}");
            }
            return Results.Text(sb.ToString(), "text/csv; charset=utf-8");
        }).WithName("AdminExportOemBrands").RequireAuthorization("ReadOnly");
        // 🔧 fix(审查): XLSX 导出 (双格式 — ClosedXML, 前导零/长数字零风险)
        g.MapGet("/export-xlsx", async (OemBrandDictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListOemBrandsAsync(null, true, 100000, ct);
            return ExportDictXlsx(items, new[] { "brand", "sortOrder", "deleted" },
                x => new object?[] { x.Brand, x.SortOrder, x.DeletedAt == null ? 0 : 1 });
        }).WithName("AdminExportOemBrandsXlsx").RequireAuthorization("ReadOnly");

        // 🔧 fix(审查): 批量导入 CSV — 格式: brand[,sortOrder[,deleted]] 每行一个品牌
        //   deleted=1 时软删该品牌 (不硬删, 与现有字典删除策略一致)
        g.MapPost("/import", async (
            ImportCsvRequest body, OemBrandDictService svc, IMemoryCache cache, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Csv))
                return Results.BadRequest(new { error = "csv 不能为空" });
            var rows = body.Csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(l => l.Split(',')).ToList();
            var result = await ImportOemBrandRows(rows, svc, ct);
            InvalidateOemBrandListCache(cache);
            return result;
        }).WithName("AdminImportOemBrands").RequireAuthorization("Operator");
        // 🔧 fix(审查): XLSX 批量导入 (双格式 — 复用行级处理, 解析后与 CSV 同逻辑)
        g.MapPost("/import-xlsx", async (IFormFile file, OemBrandDictService svc, IMemoryCache cache, CancellationToken ct) =>
        {
            var result = await ImportXlsxSafeAsync(file, rows => ImportOemBrandRows(rows, svc, ct));
            InvalidateOemBrandListCache(cache);
            return result;
        }).DisableAntiforgery().WithName("AdminImportOemBrandsXlsx").RequireAuthorization("Operator");

        g.MapPut("/{id:long}", async (
            long id, OemBrandUpdateRequest body, OemBrandDictService svc, IMemoryCache cache, HttpContext ctx, CancellationToken ct) =>
        {
            try
            {
                var updated = await svc.UpdateOemBrandAsync(id, body.Brand, body.SortOrder, ct);
                InvalidateOemBrandListCache(cache);
                return Results.Ok(updated);
            }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminUpdateOemBrand").RequireAuthorization("Operator");

        g.MapDelete("/{id:long}", async (long id, OemBrandDictService svc, IMemoryCache cache, HttpContext ctx, CancellationToken ct) =>
        {
            try
            {
                await svc.DeleteOemBrandAsync(id, ct);
                InvalidateOemBrandListCache(cache);
                return Results.Ok(new { id, deleted = true });
            }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminDeleteOemBrand").RequireAuthorization("Operator");

        g.MapPost("/{id:long}/restore", async (long id, OemBrandDictService svc, IMemoryCache cache, HttpContext ctx, CancellationToken ct) =>
        {
            try
            {
                var restored = await svc.RestoreOemBrandAsync(id, ct);
                InvalidateOemBrandListCache(cache);
                return Results.Ok(restored);
            }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminRestoreOemBrand").RequireAuthorization("Operator");

        g.MapPost("/reorder", async (
            OemBrandReorderRequest body, OemBrandDictService svc, IMemoryCache cache, HttpContext ctx, CancellationToken ct) =>
        {
            try
            {
                await svc.ReorderOemBrandsAsync(body.Items, ct);
                // 🔧 fix(2026-12-07 走查): 品牌顺序变更后清 OEM 白名单页的品牌列表缓存 (5 分钟 TTL),
                //   否则管理员拖完顺序, 刷新页面仍看到旧次序 (cache key 见 AdminXrefReorderEndpoints)。
                InvalidateOemBrandListCache(cache);
                return Results.Ok(new { updated = body.Items?.Count ?? 0 });
            }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminReorderOemBrands").RequireAuthorization("Operator");
    }

    /// <summary>
    /// 清「OEM 3 排序」页品牌列表缓存（5 分钟 TTL，读写在 AdminXrefReorderEndpoints）。
    /// WHY: 字典新增/改名/软删/恢复/导入后若不失效，排序页最长 5 分钟看不到最新品牌。
    /// </summary>
    private static void InvalidateOemBrandListCache(IMemoryCache cache) => cache.Remove("xref.brands.list");

    // -------------------- Product Name 1 --------------------

    // 🔧 fix(审查): 批量导入导出泛型辅助 — OEM 品牌先例 → 6 类单字段字典复用
    //   CSV 格式: value,sortOrder,deleted (deleted=1 软删; 大小写不敏感匹配 upsert)
    private static async Task<IResult> ExportDictCsv<TItem>(
        IDictService<TItem> svc,
        Func<TItem, string> getValue,
        Func<TItem, int?> getSort,
        Func<TItem, DateTime?> getDeleted,
        CancellationToken ct)
        where TItem : class
    {
        var items = await svc.ListAsync(null, true, 100000, ct);
        var sb = new StringBuilder("value,sortOrder,deleted\n");
        foreach (var it in items)
        {
            var v = getValue(it);
            // 🔧 fix(审查): CSV 数据安全 — 纯数字文本用 ="..." 公式包裹 (Excel 打开时不转数字/丢前导零/科学计数法)
            //   sortOrder 等数字语义字段保持数字, 不加公式
            string vv;
            if (v.Length > 1 && v.All(char.IsDigit)) vv = $"=\"{v}\"";
            else if (v.Contains(',') || v.Contains('"')) vv = $"\"{v.Replace("\"", "\"\"")}\"";
            else vv = v;
            sb.AppendLine($"{vv},{getSort(it)},{(getDeleted(it) == null ? 0 : 1)}");
        }
        return Results.Text(sb.ToString(), "text/csv; charset=utf-8");
    }

    private static string CsvSafe(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        if (s.Length > 1 && s.All(char.IsDigit)) return $"=\"{s.Replace("\"", "\"\"")}\"";
        if (s.Contains(',') || s.Contains('"')) return $"\"{s.Replace("\"", "\"\"")}\"";
        return s;
    }

    /// <summary>待裁决原因的对外说明 (导出 CSV 用; 后台 JSON 仍返回枚举值, 由前端 i18n 渲染)。</summary>
    private static string ReasonLabelZh(string? reason) => reason switch
    {
        "name_missing" => "三源皆无产品名",
        "name_generic" => "名称不含品类词",
        _ => "未归类",
    };

    /// <summary>按原因给出补录动作 —— 让清单可执行, 而不是只罗列问题。</summary>
    private static string NextActionZh(string? reason) => reason switch
    {
        "name_missing" => "补产品名(含品类), 或确认该号是否应保留在目录",
        "name_generic" => "把名称改为具体品类(如 Air Filter / Hydraulic Filter), 或手工指定产品分类",
        _ => "人工裁决",
    };

    // 🔧 fix(审查): CSV 字段导入解析 — 剥离 ="..." 公式 (导出端数字安全) 与 ' 前缀, 再 Trim
    private static string CsvUnwrap(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var v = s.Trim();
        if (v.StartsWith("=\"") && v.EndsWith("\"") && v.Length >= 4) v = v.Substring(2, v.Length - 3);
        else if (v.StartsWith("'") && v.Length > 1) v = v.Substring(1);
        return v.Trim().Trim('"');
    }

    // 🔧 fix(审查): OEM 品牌行级导入 (CSV/XLSX 共用) — 格式: brand[,sortOrder[,deleted]]
    private static async Task<IResult> ImportOemBrandRows(IEnumerable<string[]> rows, OemBrandDictService svc, CancellationToken ct)
    {
        int created = 0, updated = 0, deleted = 0, skipped = 0;
        var errors = new List<string>();
        foreach (var parts in rows)
        {
            if (parts.Length >= 1 && parts[0].Trim().ToLowerInvariant() == "brand") continue;  // 表头
            var brand = CsvUnwrap(parts.Length > 0 ? parts[0] : "");
            if (string.IsNullOrWhiteSpace(brand)) { skipped++; continue; }
            int? sort = parts.Length > 1 && int.TryParse(CsvUnwrap(parts[1]), out var s) ? s : null;
            var wantDeleted = parts.Length > 2 && CsvUnwrap(parts[2]) == "1";
            try
            {
                var existing = (await svc.ListOemBrandsAsync(brand, true, 5, ct))
                    .FirstOrDefault(x => x.Brand.Equals(brand, StringComparison.OrdinalIgnoreCase));
                if (wantDeleted)
                {
                    if (existing != null && existing.DeletedAt == null) { await svc.DeleteOemBrandAsync(existing.Id, ct); deleted++; }
                    else { skipped++; }
                    continue;
                }
                if (existing != null)
                {
                    if (existing.DeletedAt != null) { await svc.RestoreOemBrandAsync(existing.Id, ct); await svc.UpdateOemBrandAsync(existing.Id, brand, sort, ct); }
                    else { await svc.UpdateOemBrandAsync(existing.Id, brand, sort, ct); }
                    updated++;
                }
                else { await svc.CreateOemBrandAsync(brand, sort, ct); created++; }
            }
            catch (Exception ex) { errors.Add($"{brand}: {ex.GetBaseException().Message}"); }
        }
        return Results.Ok(new { created, updated, deleted, skipped, errors });
    }

    // 🔧 fix(审查): 机型字典行级导入 (CSV/XLSX 共用) — 6 列: brand,model,name,category,sortOrder,deleted
    private static async Task<IResult> ImportMachineRows(IEnumerable<string[]> rows, MachineDictService svc, CancellationToken ct)
    {
        int created = 0, updated = 0, deleted = 0, skipped = 0;
        var errors = new List<string>();
        foreach (var p in rows)
        {
            if (p.Length >= 1 && p[0].Trim().ToLowerInvariant() == "brand") continue;  // 表头
            var brand = CsvUnwrap(p.Length > 0 ? p[0] : "");
            var model = CsvUnwrap(p.Length > 1 ? p[1] : "");
            var name = CsvUnwrap(p.Length > 2 ? p[2] : "");
            var category = CsvUnwrap(p.Length > 3 ? p[3] : "");
            if (string.IsNullOrWhiteSpace(brand)) { skipped++; continue; }
            int? sort = p.Length > 4 && int.TryParse(CsvUnwrap(p[4]), out var s) ? s : null;
            var wantDeleted = p.Length > 5 && CsvUnwrap(p[5]) == "1";
            try
            {
                var existing = (await svc.ListMachinesAsync(brand, true, 5, ct))
                    .FirstOrDefault(m => m.MachineBrand.Equals(brand, StringComparison.OrdinalIgnoreCase));
                if (wantDeleted)
                {
                    if (existing != null && existing.DeletedAt == null) { await svc.DeleteMachineAsync(existing.Id, ct); deleted++; }
                    else { skipped++; }
                    continue;
                }
                if (existing != null)
                {
                    if (existing.DeletedAt != null) { await svc.RestoreMachineAsync(existing.Id, ct); }
                    await svc.UpdateMachineAsync(existing.Id, brand, string.IsNullOrEmpty(model) ? null : model,
                        string.IsNullOrEmpty(name) ? null : name, sort, string.IsNullOrEmpty(category) ? "others" : category, ct);
                    updated++;
                }
                else
                {
                    await svc.CreateMachineAsync(brand, string.IsNullOrEmpty(model) ? null : model,
                        string.IsNullOrEmpty(name) ? null : name, sort, string.IsNullOrEmpty(category) ? "others" : category, ct);
                    created++;
                }
            }
            catch (Exception ex) { errors.Add($"{brand}/{model}: {ex.GetBaseException().Message}"); }
        }
        return Results.Ok(new { created, updated, deleted, skipped, errors });
    }

    // 🔧 fix(审查): CSV/XLSX 共用行级导入处理 (双格式: XLSX 解析成行列后走同一 upsert 逻辑)
    /// <summary>
    /// 🔧 fix(ADR #99): XLSX 解析安全包装 — 损坏/伪造 .xlsx 返回 400 可读中文错误, 而非 500 裸异常。
    ///   (此前 ClosedXML FileFormatException 直接冒泡 → 500「服务内部错误」, 客户无法理解。)
    /// </summary>
    private static async Task<IResult> ImportXlsxSafeAsync(IFormFile file, Func<List<string[]>, Task<IResult>> handler)
    {
        List<string[]> rows;
        try
        {
            rows = ParseXlsxRows(file);
        }
        catch (Exception ex)
        {
            return Results.BadRequest(new
            {
                error = $"无法解析 XLSX 文件, 请确认上传的是有效的 .xlsx 工作簿 (原因: {ex.GetBaseException().Message})"
            });
        }
        return await handler(rows);
    }

    /// <summary>字典行级导入 — 通用 3 列: value[,sortOrder[,deleted]]</summary>
    private static async Task<IResult> ImportDictRows<TItem>(
        IEnumerable<string[]> rows,
        IDictService<TItem> svc,
        Func<TItem, string> getValue,
        Func<TItem, DateTime?> getDeleted,
        Func<TItem, long> getId,
        CancellationToken ct)
        where TItem : class
    {
        int created = 0, updated = 0, deleted = 0, skipped = 0;
        var errors = new List<string>();
        foreach (var parts in rows)
        {
            // 表头行跳过 (value / brand 为首列)
            if (parts.Length >= 1 && (parts[0].Trim().ToLowerInvariant() is "value" or "brand"))
                continue;
            var value = CsvUnwrap(parts.Length > 0 ? parts[0] : "");
            if (string.IsNullOrWhiteSpace(value)) { skipped++; continue; }
            int? sort = parts.Length > 1 && int.TryParse(CsvUnwrap(parts[1]), out var s) ? s : null;
            var wantDeleted = parts.Length > 2 && CsvUnwrap(parts[2]) == "1";
            try
            {
                var existing = (await svc.ListAsync(value, true, 5, ct))
                    .FirstOrDefault(x => getValue(x).Equals(value, StringComparison.OrdinalIgnoreCase));
                if (wantDeleted)
                {
                    if (existing != null && getDeleted(existing) == null) { await svc.DeleteAsync(getId(existing), ct); deleted++; }
                    else { skipped++; }
                    continue;
                }
                if (existing != null)
                {
                    if (getDeleted(existing) != null) { await svc.RestoreAsync(getId(existing), ct); await svc.UpdateAsync(getId(existing), value, sort, ct); }
                    else { await svc.UpdateAsync(getId(existing), value, sort, ct); }
                    updated++;
                }
                else { await svc.CreateAsync(value, sort, ct); created++; }
            }
            catch (Exception ex) { errors.Add($"{value}: {ex.GetBaseException().Message}"); }
        }
        return Results.Ok(new { created, updated, deleted, skipped, errors });
    }

    private static async Task<IResult> ImportDictCsv<TItem>(
        string csv,
        IDictService<TItem> svc,
        Func<TItem, string> getValue,
        Func<TItem, DateTime?> getDeleted,
        Func<TItem, long> getId,
        CancellationToken ct)
        where TItem : class
    {
        if (string.IsNullOrWhiteSpace(csv))
            return Results.BadRequest(new { error = "csv 不能为空" });
        var rows = csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => l.Split(',')).ToList();
        return await ImportDictRows(rows, svc, getValue, getDeleted, getId, ct);
    }

    // 🔧 fix(审查): XLSX 导出 (双格式 — ClosedXML 复用 ETL 已有依赖, 无新增包)
    //   XLSX 天然文本格式: 前导零/长数字零风险 (用户 Excel 直接编辑)
    private static IResult ExportDictXlsx<TItem>(
        IEnumerable<TItem> items,
        string[] headers,
        Func<TItem, object?[]> getRow)
    {
        using var wb = new XLWorkbook();
        var ws = wb.AddWorksheet("data");
        for (int c = 0; c < headers.Length; c++) ws.Cell(1, c + 1).Value = headers[c];
        int r = 2;
        foreach (var it in items)
        {
            var row = getRow(it);
            for (int c = 0; c < row.Length; c++)
            {
                var v = row[c];
                ws.Cell(r, c + 1).Value = v switch
                {
                    null => "",
                    int i => i,
                    DateTime dt => dt,
                    _ => v.ToString() ?? ""
                };
            }
            r++;
        }
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return Results.File(ms.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "dict-export.xlsx");
    }

    // 🔧 fix(审查): XLSX 导入解析 — 首个工作表, 前 20 列, 单元格转字符串
    private static List<string[]> ParseXlsxRows(IFormFile file)
    {
        using var ms = new MemoryStream();
        file.CopyTo(ms);
        ms.Position = 0;
        using var wb = new XLWorkbook(ms);
        var ws = wb.Worksheets.First();
        var rows = new List<string[]>();
        var lastRow = ws.LastRowUsed()?.RowNumber() ?? 0;
        for (int r = 1; r <= lastRow; r++)
        {
            var cells = new List<string>();
            for (int c = 1; c <= 20; c++)
            {
                var cell = ws.Cell(r, c);
                cells.Add(cell.IsEmpty() ? "" : cell.GetString());
            }
            rows.Add(cells.ToArray());
        }
        return rows;
    }

    private static void MapProductName1Endpoints(IEndpointRouteBuilder group)
    {
        var g = group.MapGroup("/product-name1s");
        g.MapGet("/", async (
            [FromQuery] string? q, [FromQuery] bool? includeDeleted, [FromQuery] int? limit,
            ProductName1DictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListProductName1sAsync(q, includeDeleted ?? false, limit, ct);
            var total = await svc.CountAsync(q, includeDeleted ?? false, ct);
            // 列表仅返回前 limit 条 (默认 500), 页脚"启用/软删"计数不能由前端对已加载项 filter,
            // 否则大字典 (如 dict_oem_no3 14 万条) 会把未加载的启用项误算成软删。
            var activeTotal = await svc.CountAsync(q, false, ct);
            return Results.Ok(new { total, activeTotal, count = items.Count, items });
        }).WithName("AdminListProductName1s").RequireAuthorization("ReadOnly");

        g.MapGet("/typeahead", async (
            [FromQuery] string? q, [FromQuery] int? limit,
            ProductName1DictService svc, CancellationToken ct) =>
        {
            var items = await svc.TypeaheadProductName1sAsync(q, limit, ct);
            return Results.Ok(new { count = items.Count, items });
        }).WithName("AdminTypeaheadProductName1s").RequireAuthorization("ReadOnly");

        g.MapPost("/", async (
            ProductName1CreateRequest body, ProductName1DictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.ProductName1)) return Results.BadRequest(new { error = "productName1 不能为空" });
            try { var item = await svc.CreateProductName1Async(body.ProductName1, body.SortOrder, ct);
                return Results.Created($"/api/admin/dict/product-name1s/{item.Id}", item); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminCreateProductName1").RequireAuthorization("Operator");
        g.MapGet("/export", async (ProductName1DictService svc, CancellationToken ct) =>
            await ExportDictCsv(svc, x => x.ProductName1, x => x.SortOrder, x => x.DeletedAt, ct)).WithName("AdminExportProductName1s").RequireAuthorization("ReadOnly");
        g.MapGet("/export-xlsx", async (ProductName1DictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListAsync(null, true, 100000, ct);
            return ExportDictXlsx(items, new[] { "value", "sortOrder", "deleted" }, x => new object?[] { x.ProductName1, x.SortOrder, x.DeletedAt == null ? 0 : 1 });
        }).WithName("AdminExportProductName1sXlsx").RequireAuthorization("ReadOnly");
        g.MapPost("/import", async (ImportCsvRequest body, ProductName1DictService svc, CancellationToken ct) =>
            await ImportDictCsv<DictProductName1>(body.Csv, svc, x => x.ProductName1, x => x.DeletedAt, x => x.Id, ct)).WithName("AdminImportProductName1s").RequireAuthorization("Operator");
        g.MapPost("/import-xlsx", async (IFormFile file, ProductName1DictService svc, CancellationToken ct) =>
            await ImportXlsxSafeAsync(file, rows => ImportDictRows(rows, svc, x => x.ProductName1, x => x.DeletedAt, x => x.Id, ct))).DisableAntiforgery().WithName("AdminImportProductName1sXlsx").RequireAuthorization("Operator");

        g.MapPut("/{id:long}", async (
            long id, ProductName1UpdateRequest body, ProductName1DictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.UpdateProductName1Async(id, body.ProductName1, body.SortOrder, ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminUpdateProductName1").RequireAuthorization("Operator");

        g.MapDelete("/{id:long}", async (long id, ProductName1DictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { await svc.DeleteProductName1Async(id, ct); return Results.Ok(new { id, deleted = true }); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminDeleteProductName1").RequireAuthorization("Operator");

        g.MapPost("/{id:long}/restore", async (long id, ProductName1DictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.RestoreProductName1Async(id, ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminRestoreProductName1").RequireAuthorization("Operator");

        g.MapPost("/reorder", async (
            ProductName1ReorderRequest body, ProductName1DictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { await svc.ReorderProductName1sAsync(body.Items, ct); return Results.Ok(new { updated = body.Items?.Count ?? 0 }); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminReorderProductName1s").RequireAuthorization("Operator");
    }

    // -------------------- Product Name 2 --------------------

    private static void MapProductName2Endpoints(IEndpointRouteBuilder group)
    {
        var g = group.MapGroup("/product-name2s");
        g.MapGet("/", async (
            [FromQuery] string? q, [FromQuery] bool? includeDeleted, [FromQuery] int? limit,
            ProductName2DictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListProductName2sAsync(q, includeDeleted ?? false, limit, ct);
            var total = await svc.CountAsync(q, includeDeleted ?? false, ct);
            // 列表仅返回前 limit 条 (默认 500), 页脚"启用/软删"计数不能由前端对已加载项 filter,
            // 否则大字典 (如 dict_oem_no3 14 万条) 会把未加载的启用项误算成软删。
            var activeTotal = await svc.CountAsync(q, false, ct);
            return Results.Ok(new { total, activeTotal, count = items.Count, items });
        }).WithName("AdminListProductName2s").RequireAuthorization("ReadOnly");

        g.MapGet("/typeahead", async (
            [FromQuery] string? q, [FromQuery] int? limit,
            ProductName2DictService svc, CancellationToken ct) =>
        {
            var items = await svc.TypeaheadProductName2sAsync(q, limit, ct);
            return Results.Ok(new { count = items.Count, items });
        }).WithName("AdminTypeaheadProductName2s").RequireAuthorization("ReadOnly");

        g.MapPost("/", async (
            ProductName2CreateRequest body, ProductName2DictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.ProductName2)) return Results.BadRequest(new { error = "productName2 不能为空" });
            try { var item = await svc.CreateProductName2Async(body.ProductName2, body.SortOrder, ct);
                return Results.Created($"/api/admin/dict/product-name2s/{item.Id}", item); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminCreateProductName2").RequireAuthorization("Operator");
        g.MapGet("/export", async (ProductName2DictService svc, CancellationToken ct) =>
            await ExportDictCsv(svc, x => x.ProductName2, x => x.SortOrder, x => x.DeletedAt, ct)).WithName("AdminExportProductName2s").RequireAuthorization("ReadOnly");
        g.MapGet("/export-xlsx", async (ProductName2DictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListAsync(null, true, 100000, ct);
            return ExportDictXlsx(items, new[] { "value", "sortOrder", "deleted" }, x => new object?[] { x.ProductName2, x.SortOrder, x.DeletedAt == null ? 0 : 1 });
        }).WithName("AdminExportProductName2sXlsx").RequireAuthorization("ReadOnly");
        g.MapPost("/import", async (ImportCsvRequest body, ProductName2DictService svc, CancellationToken ct) =>
            await ImportDictCsv<DictProductName2>(body.Csv, svc, x => x.ProductName2, x => x.DeletedAt, x => x.Id, ct)).WithName("AdminImportProductName2s").RequireAuthorization("Operator");
        g.MapPost("/import-xlsx", async (IFormFile file, ProductName2DictService svc, CancellationToken ct) =>
            await ImportXlsxSafeAsync(file, rows => ImportDictRows(rows, svc, x => x.ProductName2, x => x.DeletedAt, x => x.Id, ct))).DisableAntiforgery().WithName("AdminImportProductName2sXlsx").RequireAuthorization("Operator");

        g.MapPut("/{id:long}", async (
            long id, ProductName2UpdateRequest body, ProductName2DictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.UpdateProductName2Async(id, body.ProductName2, body.SortOrder, ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminUpdateProductName2").RequireAuthorization("Operator");

        g.MapDelete("/{id:long}", async (long id, ProductName2DictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { await svc.DeleteProductName2Async(id, ct); return Results.Ok(new { id, deleted = true }); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminDeleteProductName2").RequireAuthorization("Operator");

        g.MapPost("/{id:long}/restore", async (long id, ProductName2DictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.RestoreProductName2Async(id, ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminRestoreProductName2").RequireAuthorization("Operator");

        g.MapPost("/reorder", async (
            ProductName2ReorderRequest body, ProductName2DictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { await svc.ReorderProductName2sAsync(body.Items, ct); return Results.Ok(new { updated = body.Items?.Count ?? 0 }); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminReorderProductName2s").RequireAuthorization("Operator");
    }

    // -------------------- Type --------------------

    private static void MapTypeEndpoints(IEndpointRouteBuilder group)
    {
        var g = group.MapGroup("/types");
        g.MapGet("/", async (
            [FromQuery] string? q, [FromQuery] bool? includeDeleted, [FromQuery] int? limit,
            TypeDictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListTypesAsync(q, includeDeleted ?? false, limit, ct);
            var total = await svc.CountAsync(q, includeDeleted ?? false, ct);
            // 列表仅返回前 limit 条 (默认 500), 页脚"启用/软删"计数不能由前端对已加载项 filter,
            // 否则大字典 (如 dict_oem_no3 14 万条) 会把未加载的启用项误算成软删。
            var activeTotal = await svc.CountAsync(q, false, ct);
            return Results.Ok(new { total, activeTotal, count = items.Count, items });
        }).WithName("AdminListTypes").RequireAuthorization("ReadOnly");

        g.MapGet("/typeahead", async (
            [FromQuery] string? q, [FromQuery] int? limit,
            TypeDictService svc, CancellationToken ct) =>
        {
            var items = await svc.TypeaheadTypesAsync(q, limit, ct);
            return Results.Ok(new { count = items.Count, items });
        }).WithName("AdminTypeaheadTypes").RequireAuthorization("ReadOnly");

        // 分类依据可观测 (迁移 059): 有多少靠名称表 / 正则 / 前缀推断, 多少完全无信息。
        g.MapGet("/family-summary", async (TypeDictService svc, CancellationToken ct) =>
        {
            var items = await svc.GetFamilySummaryAsync(ct);
            var total = items.Sum(x => x.Products);
            var unclassified = items.Where(x => x.Source == "unclassified").Sum(x => x.Products);
            return Results.Ok(new { total, unclassified, items });
        }).WithName("AdminTypeFamilySummary").RequireAuthorization("ReadOnly");

        // 待裁决队列: 三级派生后仍无类型证据的产品 + 缺口原因分布 (迁移 060)。
        // WHY 合并返回 reasons: 后台首屏就要显示"缺什么、缺多少", 再打一次请求没必要。
        g.MapGet("/unclassified", async (
            [FromQuery] int? limit, TypeDictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListUnclassifiedAsync(limit ?? 200, ct);
            var reasons = await svc.GetUnclassifiedSummaryAsync(ct);
            return Results.Ok(new { count = items.Count, items, reasons });
        }).WithName("AdminListUnclassifiedProducts").RequireAuthorization("ReadOnly");

        // 待裁决清单导出 (迁移 060): 交给数据方按源表行号补录类型, 补完重跑派生即可自动归类。
        // WHY 服务器端导出而不是前端拼: 清单需要完整 38 条 (前端只取前 200/500 用于展示),
        //   且 oem_no 含纯数字号, 必须做 CSV 防科学计数法处理。
        g.MapGet("/unclassified/export", async (TypeDictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListUnclassifiedAsync(500, ct);
            var sb = new StringBuilder();
            sb.Append('\uFEFF'); // BOM: 中文表头在 Excel 直接打开不乱码
            sb.AppendLine("OEM号,产品名,缺失原因,涉及品牌,交叉引用行数,品牌数,机型适配行数,规格,源表行号,建议动作");
            foreach (var it in items)
            {
                var reason = ReasonLabelZh(it.UnclassifiedReason);
                sb.AppendLine(string.Join(",",
                    CsvSafe(it.OemNo),
                    CsvSafe(it.ProductName),
                    reason,
                    CsvSafe(it.Brands),
                    it.XrefRows,
                    it.BrandCount,
                    it.AppRows,
                    it.SpecMissing ? "缺失" : "有",
                    it.SourceRow?.ToString() ?? "",
                    NextActionZh(it.UnclassifiedReason)));
            }
            return Results.Text(sb.ToString(), "text/csv; charset=utf-8");
        }).WithName("AdminExportUnclassifiedProducts").RequireAuthorization("ReadOnly");

        // 重跑产品族派生 (迁移 061): 补录/改名后点一次就把产品归位, 不必等下一次发版。
        // WHY 需要显式入口: 派生函数在此之前只在迁移里跑过, 补录完没有收敛路径。
        g.MapPost("/refresh-families", async (TypeDictService svc, CancellationToken ct) =>
        {
            var changed = await svc.RefreshProductFamiliesAsync(ct);
            return Results.Ok(new { changed });
        }).WithName("AdminRefreshProductFamilies").RequireAuthorization("Operator");

        g.MapPost("/", async (
            TypeCreateRequest body, TypeDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Type)) return Results.BadRequest(new { error = "type 不能为空" });
            try { var item = await svc.CreateTypeAsync(body.Type, body.SortOrder, ct);
                return Results.Created($"/api/admin/dict/types/{item.Id}", item); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminCreateType").RequireAuthorization("Operator");
        g.MapGet("/export", async (TypeDictService svc, CancellationToken ct) =>
            await ExportDictCsv(svc, x => x.Type, x => x.SortOrder, x => x.DeletedAt, ct)).WithName("AdminExportTypes").RequireAuthorization("ReadOnly");
        g.MapGet("/export-xlsx", async (TypeDictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListAsync(null, true, 100000, ct);
            return ExportDictXlsx(items, new[] { "value", "sortOrder", "deleted" }, x => new object?[] { x.Type, x.SortOrder, x.DeletedAt == null ? 0 : 1 });
        }).WithName("AdminExportTypesXlsx").RequireAuthorization("ReadOnly");
        g.MapPost("/import", async (ImportCsvRequest body, TypeDictService svc, CancellationToken ct) =>
            await ImportDictCsv<DictType>(body.Csv, svc, x => x.Type, x => x.DeletedAt, x => x.Id, ct)).WithName("AdminImportTypes").RequireAuthorization("Operator");
        g.MapPost("/import-xlsx", async (IFormFile file, TypeDictService svc, CancellationToken ct) =>
            await ImportXlsxSafeAsync(file, rows => ImportDictRows(rows, svc, x => x.Type, x => x.DeletedAt, x => x.Id, ct))).DisableAntiforgery().WithName("AdminImportTypesXlsx").RequireAuthorization("Operator");

        g.MapPut("/{id:long}", async (
            long id, TypeUpdateRequest body, TypeDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.UpdateTypeAsync(id, body.Type, body.SortOrder, ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminUpdateType").RequireAuthorization("Operator");

        g.MapDelete("/{id:long}", async (long id, TypeDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { await svc.DeleteTypeAsync(id, ct); return Results.Ok(new { id, deleted = true }); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminDeleteType").RequireAuthorization("Operator");

        g.MapPost("/{id:long}/restore", async (long id, TypeDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.RestoreTypeAsync(id, ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminRestoreType").RequireAuthorization("Operator");

        g.MapPost("/reorder", async (
            TypeReorderRequest body, TypeDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { await svc.ReorderTypesAsync(body.Items, ct); return Results.Ok(new { updated = body.Items?.Count ?? 0 }); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminReorderTypes").RequireAuthorization("Operator");
    }

    // -------------------- OEM No3 --------------------

    private static void MapOemNo3Endpoints(IEndpointRouteBuilder group)
    {
        var g = group.MapGroup("/oem-no3s");
        g.MapGet("/", async (
            [FromQuery] string? q, [FromQuery] bool? includeDeleted, [FromQuery] int? limit,
            OemNo3DictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListOemNo3sAsync(q, includeDeleted ?? false, limit, ct);
            var total = await svc.CountAsync(q, includeDeleted ?? false, ct);
            // 列表仅返回前 limit 条 (默认 500), 页脚"启用/软删"计数不能由前端对已加载项 filter,
            // 否则大字典 (如 dict_oem_no3 14 万条) 会把未加载的启用项误算成软删。
            var activeTotal = await svc.CountAsync(q, false, ct);
            return Results.Ok(new { total, activeTotal, count = items.Count, items });
        }).WithName("AdminListOemNo3s").RequireAuthorization("ReadOnly");

        g.MapGet("/typeahead", async (
            [FromQuery] string? q, [FromQuery] int? limit,
            OemNo3DictService svc, CancellationToken ct) =>
        {
            var items = await svc.TypeaheadOemNo3sAsync(q, limit, ct);
            return Results.Ok(new { count = items.Count, items });
        }).WithName("AdminTypeaheadOemNo3s").RequireAuthorization("ReadOnly");

        g.MapPost("/", async (
            OemNo3CreateRequest body, OemNo3DictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.OemNo3)) return Results.BadRequest(new { error = "oemNo3 不能为空" });
            try { var item = await svc.CreateOemNo3Async(body.OemNo3, body.SortOrder, ct);
                return Results.Created($"/api/admin/dict/oem-no3s/{item.Id}", item); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminCreateOemNo3").RequireAuthorization("Operator");
        g.MapGet("/export", async (OemNo3DictService svc, CancellationToken ct) =>
            await ExportDictCsv(svc, x => x.OemNo3, x => x.SortOrder, x => x.DeletedAt, ct)).WithName("AdminExportOemNo3s").RequireAuthorization("ReadOnly");
        g.MapGet("/export-xlsx", async (OemNo3DictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListAsync(null, true, 100000, ct);
            return ExportDictXlsx(items, new[] { "value", "sortOrder", "deleted" }, x => new object?[] { x.OemNo3, x.SortOrder, x.DeletedAt == null ? 0 : 1 });
        }).WithName("AdminExportOemNo3sXlsx").RequireAuthorization("ReadOnly");
        g.MapPost("/import", async (ImportCsvRequest body, OemNo3DictService svc, CancellationToken ct) =>
            await ImportDictCsv<DictOemNo3>(body.Csv, svc, x => x.OemNo3, x => x.DeletedAt, x => x.Id, ct)).WithName("AdminImportOemNo3s").RequireAuthorization("Operator");
        g.MapPost("/import-xlsx", async (IFormFile file, OemNo3DictService svc, CancellationToken ct) =>
            await ImportXlsxSafeAsync(file, rows => ImportDictRows(rows, svc, x => x.OemNo3, x => x.DeletedAt, x => x.Id, ct))).DisableAntiforgery().WithName("AdminImportOemNo3sXlsx").RequireAuthorization("Operator");

        g.MapPut("/{id:long}", async (
            long id, OemNo3UpdateRequest body, OemNo3DictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.UpdateOemNo3Async(id, body.OemNo3, body.SortOrder, ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminUpdateOemNo3").RequireAuthorization("Operator");

        g.MapDelete("/{id:long}", async (long id, OemNo3DictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { await svc.DeleteOemNo3Async(id, ct); return Results.Ok(new { id, deleted = true }); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminDeleteOemNo3").RequireAuthorization("Operator");

        g.MapPost("/{id:long}/restore", async (long id, OemNo3DictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.RestoreOemNo3Async(id, ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminRestoreOemNo3").RequireAuthorization("Operator");

        g.MapPost("/reorder", async (
            OemNo3ReorderRequest body, OemNo3DictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { await svc.ReorderOemNo3sAsync(body.Items, ct); return Results.Ok(new { updated = body.Items?.Count ?? 0 }); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminReorderOemNo3s").RequireAuthorization("Operator");
    }

    // -------------------- Media (2 字段) --------------------

    private static void MapMediaEndpoints(IEndpointRouteBuilder group)
    {
        var g = group.MapGroup("/medias");
        g.MapGet("/", async (
            [FromQuery] string? q, [FromQuery] bool? includeDeleted, [FromQuery] int? limit,
            MediaDictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListMediasAsync(q, includeDeleted ?? false, limit, ct);
            var total = await svc.CountAsync(q, includeDeleted ?? false, ct);
            // 列表仅返回前 limit 条 (默认 500), 页脚"启用/软删"计数不能由前端对已加载项 filter,
            // 否则大字典 (如 dict_oem_no3 14 万条) 会把未加载的启用项误算成软删。
            var activeTotal = await svc.CountAsync(q, false, ct);
            return Results.Ok(new { total, activeTotal, count = items.Count, items });
        }).WithName("AdminListMedias").RequireAuthorization("ReadOnly");
        g.MapGet("/typeahead", async (
            [FromQuery] string? q, [FromQuery] int? limit,
            MediaDictService svc, CancellationToken ct) =>
        {
            var items = await svc.TypeaheadMediasAsync(q, limit, ct);
            return Results.Ok(new { count = items.Count, items });
        }).WithName("AdminTypeaheadMedias").RequireAuthorization("ReadOnly");
        g.MapPost("/", async (
            MediaCreateRequest body, MediaDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.MediaName)) return Results.BadRequest(new { error = "mediaName 不能为空" });
            try { var item = await svc.CreateMediaAsync(body.MediaName, body.MediaModel, body.SortOrder, ct);
                return Results.Created($"/api/admin/dict/medias/{item.Id}", item); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminCreateMedia").RequireAuthorization("Operator");
        g.MapGet("/export", async (MediaDictService svc, CancellationToken ct) =>
            await ExportDictCsv(svc, x => x.MediaName, x => x.SortOrder, x => x.DeletedAt, ct)).WithName("AdminExportMedias").RequireAuthorization("ReadOnly");
        g.MapGet("/export-xlsx", async (MediaDictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListAsync(null, true, 100000, ct);
            return ExportDictXlsx(items, new[] { "value", "sortOrder", "deleted" }, x => new object?[] { x.MediaName, x.SortOrder, x.DeletedAt == null ? 0 : 1 });
        }).WithName("AdminExportMediasXlsx").RequireAuthorization("ReadOnly");
        g.MapPost("/import", async (ImportCsvRequest body, MediaDictService svc, CancellationToken ct) =>
            await ImportDictCsv<DictMedia>(body.Csv, svc, x => x.MediaName, x => x.DeletedAt, x => x.Id, ct)).WithName("AdminImportMedias").RequireAuthorization("Operator");
        g.MapPost("/import-xlsx", async (IFormFile file, MediaDictService svc, CancellationToken ct) =>
            await ImportXlsxSafeAsync(file, rows => ImportDictRows(rows, svc, x => x.MediaName, x => x.DeletedAt, x => x.Id, ct))).DisableAntiforgery().WithName("AdminImportMediasXlsx").RequireAuthorization("Operator");
        g.MapPut("/{id:long}", async (
            long id, MediaUpdateRequest body, MediaDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.UpdateMediaAsync(id, body.MediaName, body.MediaModel, body.SortOrder, ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminUpdateMedia").RequireAuthorization("Operator");
        g.MapDelete("/{id:long}", async (long id, MediaDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { await svc.DeleteMediaAsync(id, ct); return Results.Ok(new { id, deleted = true }); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminDeleteMedia").RequireAuthorization("Operator");
        g.MapPost("/{id:long}/restore", async (long id, MediaDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.RestoreMediaAsync(id, ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminRestoreMedia").RequireAuthorization("Operator");
        g.MapPost("/reorder", async (
            MediaReorderRequest body, MediaDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { await svc.ReorderMediasAsync(body.Items, ct); return Results.Ok(new { updated = body.Items?.Count ?? 0 }); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminReorderMedias").RequireAuthorization("Operator");
    }

    // -------------------- Machine (3 字段) --------------------

    /// <summary>取当前操作者标识用于审计字段 (JWT NameIdentifier / sub, 兜底 admin)</summary>
    private static string GetOperator(HttpContext ctx) =>
        ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
        ?? ctx.User.FindFirst("sub")?.Value
        ?? "admin";

    private static void MapMachineEndpoints(IEndpointRouteBuilder group)
    {
        var g = group.MapGroup("/machines");
        g.MapGet("/", async (
            [FromQuery] string? q, [FromQuery] bool? includeDeleted, [FromQuery] int? limit,
            [FromQuery] bool? includeDisabled, MachineDictService svc, CancellationToken ct) =>
        {
            // 阶段 4: 管理列表默认包含停用项并返回 isEnabled 状态, 便于查看/恢复; 公开入口默认过滤。
            var include = includeDisabled ?? true;
            var items = await svc.ListMachinesAsync(q, includeDeleted ?? false, limit, ct, include);
            var total = await svc.CountMachinesAsync(q, includeDeleted ?? false, ct, include);
            // 同其他字典: 启用数走后端统计, 不依赖前端已加载的 500 条
            var activeTotal = await svc.CountMachinesAsync(q, false, ct, include);
            return Results.Ok(new { total, activeTotal, count = items.Count, items });
        }).WithName("AdminListMachines").RequireAuthorization("ReadOnly");
        g.MapGet("/typeahead", async (
            [FromQuery] string? q, [FromQuery] int? limit,
            MachineDictService svc, CancellationToken ct) =>
        {
            var items = await svc.TypeaheadMachinesAsync(q, limit, ct);
            return Results.Ok(new { count = items.Count, items });
        }).WithName("AdminTypeaheadMachines").RequireAuthorization("ReadOnly");
        g.MapPost("/", async (
            MachineCreateRequest body, MachineDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.MachineBrand)) return Results.BadRequest(new { error = "machineBrand 不能为空" });
            try { var item = await svc.CreateMachineAsync(body.MachineBrand, body.MachineModel, body.MachineName, body.SortOrder, body.MachineCategory, ct);
                return Results.Created($"/api/admin/dict/machines/{item.Id}", item); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminCreateMachine").RequireAuthorization("Operator");
        // 🔧 fix(审查): 机型字典批量导入导出 (用户反馈: 需要扩展) — CSV 6 列: brand,model,name,category,sortOrder,deleted
        //   数字安全: 纯数字字段 ="..." 包裹 (Excel 防前导零丢失), 导入剥离 (同 OemBrand/泛型)
        g.MapGet("/export", async (MachineDictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListMachinesAsync(null, true, 100000, ct, includeDisabled: true);
            var sb = new StringBuilder("brand,model,name,category,sortOrder,deleted\n");
            foreach (var it in items)
            {
                sb.AppendLine($"{CsvSafe(it.MachineBrand)},{CsvSafe(it.MachineModel)},{CsvSafe(it.MachineName)},{CsvSafe(it.MachineCategory)},{it.SortOrder},{(it.DeletedAt == null ? 0 : 1)}");
            }
            return Results.Text(sb.ToString(), "text/csv; charset=utf-8");
        }).WithName("AdminExportMachines").RequireAuthorization("ReadOnly");
        // 🔧 fix(审查): 机型字典 XLSX 导出 (双格式)
        g.MapGet("/export-xlsx", async (MachineDictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListMachinesAsync(null, true, 100000, ct, includeDisabled: true);
            return ExportDictXlsx(items, new[] { "brand", "model", "name", "category", "sortOrder", "deleted" },
                x => new object?[] { x.MachineBrand, x.MachineModel, x.MachineName, x.MachineCategory, x.SortOrder, x.DeletedAt == null ? 0 : 1 });
        }).WithName("AdminExportMachinesXlsx").RequireAuthorization("ReadOnly");
        g.MapPost("/import", async (
            ImportCsvRequest body, MachineDictService svc, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.Csv))
                return Results.BadRequest(new { error = "csv 不能为空" });
            var rows = body.Csv.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(l => l.Split(',')).ToList();
            return await ImportMachineRows(rows, svc, ct);
        }).WithName("AdminImportMachines").RequireAuthorization("Operator");
        // 🔧 fix(审查): 机型字典 XLSX 导入 (双格式)
        g.MapPost("/import-xlsx", async (IFormFile file, MachineDictService svc, CancellationToken ct) =>
            await ImportXlsxSafeAsync(file, rows => ImportMachineRows(rows, svc, ct))).DisableAntiforgery().WithName("AdminImportMachinesXlsx").RequireAuthorization("Operator");
        g.MapPut("/{id:long}", async (
            long id, MachineUpdateRequest body, MachineDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.UpdateMachineAsync(id, body.MachineBrand, body.MachineModel, body.MachineName, body.SortOrder, body.MachineCategory, ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminUpdateMachine").RequireAuthorization("Operator");
        g.MapDelete("/{id:long}", async (long id, MachineDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { await svc.DeleteMachineAsync(id, ct); return Results.Ok(new { id, deleted = true }); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminDeleteMachine").RequireAuthorization("Operator");
        g.MapPost("/{id:long}/restore", async (long id, MachineDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.RestoreMachineAsync(id, ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminRestoreMachine").RequireAuthorization("Operator");
        // 阶段 4: 正式 OEM 机型启停 (可逆, 不删除历史记录; 停用后公开树/联想/目录不再展示)
        g.MapPost("/{id:long}/disable", async (long id, MachineDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.SetOemMachineEnabledAsync(id, false, GetOperator(ctx), ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminDisableOemMachine").RequireAuthorization("Operator");
        g.MapPost("/{id:long}/enable", async (long id, MachineDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.SetOemMachineEnabledAsync(id, true, GetOperator(ctx), ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminEnableOemMachine").RequireAuthorization("Operator");
        g.MapPost("/reorder", async (
            MachineReorderRequest body, MachineDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { await svc.ReorderMachinesAsync(body.Items, ct); return Results.Ok(new { updated = body.Items?.Count ?? 0 }); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminReorderMachines").RequireAuthorization("Operator");
    }

    // -------------------- Engine (2 字段) --------------------

    private static void MapEngineEndpoints(IEndpointRouteBuilder group)
    {
        var g = group.MapGroup("/engines");
        g.MapGet("/", async (
            [FromQuery] string? q, [FromQuery] bool? includeDeleted, [FromQuery] int? limit,
            EngineDictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListEnginesAsync(q, includeDeleted ?? false, limit, ct);
            var total = await svc.CountAsync(q, includeDeleted ?? false, ct);
            // 列表仅返回前 limit 条 (默认 500), 页脚"启用/软删"计数不能由前端对已加载项 filter,
            // 否则大字典 (如 dict_oem_no3 14 万条) 会把未加载的启用项误算成软删。
            var activeTotal = await svc.CountAsync(q, false, ct);
            return Results.Ok(new { total, activeTotal, count = items.Count, items });
        }).WithName("AdminListEngines").RequireAuthorization("ReadOnly");
        g.MapGet("/typeahead", async (
            [FromQuery] string? q, [FromQuery] int? limit,
            EngineDictService svc, CancellationToken ct) =>
        {
            var items = await svc.TypeaheadEnginesAsync(q, limit, ct);
            return Results.Ok(new { count = items.Count, items });
        }).WithName("AdminTypeaheadEngines").RequireAuthorization("ReadOnly");
        g.MapPost("/", async (
            EngineCreateRequest body, EngineDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(body.EngineBrand)) return Results.BadRequest(new { error = "engineBrand 不能为空" });
            try { var item = await svc.CreateEngineAsync(body.EngineBrand, body.EngineType, body.SortOrder, ct);
                return Results.Created($"/api/admin/dict/engines/{item.Id}", item); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminCreateEngine").RequireAuthorization("Operator");
        g.MapGet("/export", async (EngineDictService svc, CancellationToken ct) =>
            await ExportDictCsv(svc, x => x.EngineBrand, x => x.SortOrder, x => x.DeletedAt, ct)).WithName("AdminExportEngines").RequireAuthorization("ReadOnly");
        g.MapGet("/export-xlsx", async (EngineDictService svc, CancellationToken ct) =>
        {
            var items = await svc.ListAsync(null, true, 100000, ct);
            return ExportDictXlsx(items, new[] { "value", "sortOrder", "deleted" }, x => new object?[] { x.EngineBrand, x.SortOrder, x.DeletedAt == null ? 0 : 1 });
        }).WithName("AdminExportEnginesXlsx").RequireAuthorization("ReadOnly");
        g.MapPost("/import", async (ImportCsvRequest body, EngineDictService svc, CancellationToken ct) =>
            await ImportDictCsv<DictEngine>(body.Csv, svc, x => x.EngineBrand, x => x.DeletedAt, x => x.Id, ct)).WithName("AdminImportEngines").RequireAuthorization("Operator");
        g.MapPost("/import-xlsx", async (IFormFile file, EngineDictService svc, CancellationToken ct) =>
            await ImportXlsxSafeAsync(file, rows => ImportDictRows(rows, svc, x => x.EngineBrand, x => x.DeletedAt, x => x.Id, ct))).DisableAntiforgery().WithName("AdminImportEnginesXlsx").RequireAuthorization("Operator");
        g.MapPut("/{id:long}", async (
            long id, EngineUpdateRequest body, EngineDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.UpdateEngineAsync(id, body.EngineBrand, body.EngineType, body.SortOrder, ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminUpdateEngine").RequireAuthorization("Operator");
        g.MapDelete("/{id:long}", async (long id, EngineDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { await svc.DeleteEngineAsync(id, ct); return Results.Ok(new { id, deleted = true }); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminDeleteEngine").RequireAuthorization("Operator");
        g.MapPost("/{id:long}/restore", async (long id, EngineDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { return Results.Ok(await svc.RestoreEngineAsync(id, ct)); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (InvalidOperationException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminRestoreEngine").RequireAuthorization("Operator");
        g.MapPost("/reorder", async (
            EngineReorderRequest body, EngineDictService svc, HttpContext ctx, CancellationToken ct) =>
        {
            try { await svc.ReorderEnginesAsync(body.Items, ct); return Results.Ok(new { updated = body.Items?.Count ?? 0 }); }
            catch (ArgumentException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
            catch (KeyNotFoundException ex) { return ProblemDetailsFactory.FromException(ctx, ex); }
        }).WithName("AdminReorderEngines").RequireAuthorization("Operator");
    }

    // -------------------- schema 契约端点 --------------------

    private static void MapSchemaEndpoint(IEndpointRouteBuilder group)
    {
        // V24-F13: nullable 字段改用 EF Core metadata 判断 (而非纯反射)
        //   WHY: ReflectionExtensions.IsNullable() 对所有引用类型一律返回 true,
        //        无法识别 DictMachine.MachineCategory 配置了 .IsRequired() (DB 列 NOT NULL)
        //   方案: 从 ProductDbContext.Model 取 IEntityType.FindProperty().IsNullable,
        //        它综合 CLR 类型 + Fluent API 配置, 与 DB 列实际 NOT NULL 一致
        //   兜底: 若属性未在 EF metadata 中注册 (如导航属性), 回退到反射判断
        group.MapGet("/_schema", (ProductDbContext db) =>
        {
            var dictTypes = new[]
            {
                typeof(SakuraFilter.Core.Entities.XrefOemBrand),
                typeof(SakuraFilter.Core.Entities.DictProductName1),
                typeof(SakuraFilter.Core.Entities.DictProductName2),
                typeof(SakuraFilter.Core.Entities.DictType),
                typeof(SakuraFilter.Core.Entities.DictOemNo3),
                typeof(SakuraFilter.Core.Entities.DictMedia),
                typeof(SakuraFilter.Core.Entities.DictMachine),
                typeof(SakuraFilter.Core.Entities.DictEngine)
            };
            var schema = dictTypes.Select(t =>
            {
                var et = db.Model.FindEntityType(t);
                return new
                {
                    Entity = t.Name,
                    Table = SakuraFilter.Api.Extensions.TableNameMapper.GetPgTableName(t),
                    Fields = t.GetProperties()
                        .Select(p =>
                        {
                            var efProp = et?.FindProperty(p.Name);
                            return new
                            {
                                Name = p.Name,
                                CSharpType = p.PropertyType.ToCSharpTypeName(),
                                Nullable = efProp?.IsNullable ?? p.IsNullable(),
                                HasColumn = p.GetCustomAttributes(typeof(System.ComponentModel.DataAnnotations.Schema.ColumnAttribute), false).Any()
                            };
                        })
                        .ToArray()
                };
            });
            return Results.Ok(new
            {
                generatedAt = DateTime.UtcNow.ToString("O"),
                count = dictTypes.Length,
                dictionaries = schema
            });
        })
        .WithName("AdminDictSchema").RequireAuthorization("ReadOnly");
    }
}
