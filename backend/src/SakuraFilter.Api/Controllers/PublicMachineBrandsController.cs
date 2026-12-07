using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;
using SakuraFilter.Api.Services;
using SakuraFilter.Infrastructure.Data;

namespace SakuraFilter.Api.Controllers;

/// <summary>
/// P2.3 (Task 8.4): 公开机型品牌聚合端点 (无需 token)
/// 用途: 前台按 5 大类 (Agriculture/Commercial/Construction/Industrial/others) 展示活跃 brand
/// 设计:
///   - 仅含 active (deleted_at IS NULL) 的 dict_machine
///   - 去重: 同 brand 多次出现 (因 model/name 不同) 只返一次
///   - 4 大类一定有 key, 即使空列表也返 (前端不用判空)
///   - brand 按 sort_order 升序, 再按字母序
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/public/machine-brands")]
public class PublicMachineBrandsController : ControllerBase
{
    private readonly ProductDbContext _db;
    private readonly ILogger<PublicMachineBrandsController> _logger;
    private readonly IMemoryCache _cache;

    public PublicMachineBrandsController(ProductDbContext db, ILogger<PublicMachineBrandsController> logger, IMemoryCache cache)
    {
        _db = db;
        _logger = logger;
        _cache = cache;
    }

    private static readonly string[] AllCategories =
        { "Agriculture", "Commercial", "Construction", "Industrial", "others" };

    /// <summary>
    /// 按 5 大类聚合 brand 列表
    /// 返: MachineBrandsAggregatedDto:
    ///   { byCategory: { "Agriculture": [...], "Commercial": [...], ... }, totalCount: N }
    /// 4 大类 key 一定存在, 即使空列表也返 []
    /// </summary>
    [HttpGet("aggregated")]
    public async Task<IActionResult> Aggregated(CancellationToken ct)
    {
        // 生产正式目录优先；旧 dict_machine 仅作为迁移/测试回退。
        // WHY 区分 null 与空: null=正式表不可用/未迁移 (允许回退); 空=正式表存在但当前无启用项,
        //   此时必须返回空, 否则停用机型会从旧字典/明细表泄漏到公开目录。
        var rows = await LoadOemDictionaryBrandsAsync(ct);
        // WHY 仅在"字典整体未就绪 (null)"时用旧字典/明细表兜底: 正式字典存在但全部停用时
        //   必须展示空目录, 否则停用机型会经由 machine_applications 泄漏到公开页面。
        if (rows is null)
        {
            // 单次 SQL 拉所有 active brand + category
            rows = await _db.DictMachines.AsNoTracking()
                .Where(m => m.DeletedAt == null)
                .OrderBy(m => m.SortOrder)
                .ThenBy(m => m.MachineBrand)
                .Select(m => new MachineBrandRow(m.MachineBrand, m.MachineCategory))
                .ToListAsync(ct);

            if (rows.Count == 0)
            {
                // 🔧 fix(审查): 字典未就绪 (演示数据/真实导入前) 时从 machine_applications 聚合机型目录,
                //   否则前端机型目录为空 → grid 两列模板只剩一列 → 内容被压缩在 220px 列 (用户实测 "页面居左")
                rows = await _db.MachineApplications.AsNoTracking()
                    .Where(a => a.MachineBrand != null && a.MachineBrand != "")
                    .OrderBy(a => a.MachineBrand)
                    .Select(a => new MachineBrandRow(a.MachineBrand ?? "", a.MachineCategory ?? "others"))
                    .Distinct()
                    .ToListAsync(ct);
            }
        }

        // 内存按 category 分组 + brand 去重
        //   不用 EF GroupBy: 翻译复杂, PG distinct on 写起来不直观, 内存分组对 < 1000 行足够
        //   去重: HashSet<string> 用 OrdinalIgnoreCase 比较 (BOSCH / bosch 视为同一 brand)
        var byCategory = AllCategories.ToDictionary(c => c, _ => new List<string>());
        var seenPerCat = AllCategories.ToDictionary(
            c => c, _ => new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        foreach (var r in rows)
        {
            var cat = NormalizeCategory(r.MachineCategory);
            if (string.IsNullOrWhiteSpace(r.MachineBrand)) continue;
            if (!seenPerCat[cat].Add(r.MachineBrand)) continue;  // 去重
            byCategory[cat].Add(r.MachineBrand);
        }
        var totalCount = byCategory.Values.Sum(v => v.Count);

        _logger.LogInformation("machine-brands/aggregated: total={Total} (A={A} C={C} K={K} I={I} O={O})",
            totalCount,
            byCategory["Agriculture"].Count,
            byCategory["Commercial"].Count,
            byCategory["Construction"].Count,
            byCategory["Industrial"].Count,
            byCategory["others"].Count);

        return Ok(new MachineBrandsAggregatedDto(byCategory, totalCount));
    }

    /// <summary>
    /// 项目规划V2公开 Catalog：Machine Type -> Machine Brand -> Machine Model。
    /// 仅返回未删除的字典项；模型为空的品牌仍保留，避免隐藏可检索品牌。
    /// </summary>
    [HttpGet("catalog")]
    public async Task<IActionResult> Catalog(CancellationToken ct)
    {
        // 🔧 fix(2026-08-22 走查 P3-3): catalog 15.5MB JSON 无缓存, 每次查 DB 构建耗时 ~3.9s。
        //   静态分类数据 (ETL 重建后更新), MemoryCache TTL 30 分钟, 命中后 <10ms。
        const string cacheKey = OemCatalogCacheKeys.PublicMachineCatalog;
        ct.ThrowIfCancellationRequested();
        if (_cache.TryGetValue(cacheKey, out MachineCatalogDto? cached))
            return Ok(cached);

        // 同 Aggregated: null=正式表不可用/未迁移, 空=正式表存在但无启用项 (不得回退)
        var rows = await LoadOemDictionaryCatalogAsync(ct);
        if (rows is null)
        {
            rows = await _db.DictMachines.AsNoTracking()
                .Where(m => m.DeletedAt == null && m.MachineBrand != "")
                .OrderBy(m => m.SortOrder)
                .ThenBy(m => m.MachineBrand)
                .ThenBy(m => m.MachineModel)
                .Select(m => new MachineCatalogRow(m.MachineCategory, m.MachineBrand, m.MachineModel ?? "", 0))
                .ToListAsync(ct);

            if (rows.Count == 0)
            {
                // 🔧 fix(审查): 同 Aggregated — 字典未就绪时从 machine_applications 聚合 (演示数据机型目录可用)
                rows = await _db.MachineApplications.AsNoTracking()
                    .Where(a => a.MachineBrand != null && a.MachineBrand != "")
                    .OrderBy(a => a.MachineBrand)
                    .ThenBy(a => a.MachineModel)
                    .Select(a => new MachineCatalogRow(a.MachineCategory ?? "others", a.MachineBrand ?? "", a.MachineModel ?? "", 0))
                    .Distinct()
                    .ToListAsync(ct);
            }
        }

        // 🔧 fix(2026-12-07 走查): 只返回真实有数据的分类。
        //   WHY: 后端此前恒返 5 个 key (含空分类), 前台把空分类也渲染成可点目录 →
        //     用户点 Agriculture/Commercial/... 得到 0 结果, 误判"目录是残留的/点不动"。
        var categories = AllCategories
            .Select(category =>
            {
                var brands = rows
                    .Where(row => NormalizeCategory(row.MachineCategory) == category)
                    .GroupBy(row => row.MachineBrand, StringComparer.OrdinalIgnoreCase)
                    .Select(group =>
                    {
                        var brand = group.First().MachineBrand;
                        // 品牌内机型按"覆盖产品数"降序, 让热门机型排前面 (原按字典顺序/字母序, 首位常是冷门型号)
                        var orderedModels = group
                            .Where(row => !string.IsNullOrWhiteSpace(row.MachineModel))
                            .OrderByDescending(row => row.OemProductCount)
                            .ThenBy(row => row.MachineModel, StringComparer.OrdinalIgnoreCase);
                        // 截断 models 为 8 个 — 全量返回会到 15.5MB, 首屏解析 + sessionStorage 都慢
                        var models = orderedModels
                            .Select(row => row.MachineModel)
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .Take(8)
                            .ToList();
                        var modelCount = group.Count(row => !string.IsNullOrWhiteSpace(row.MachineModel));
                        return new MachineCatalogBrandDto(brand, models, modelCount);
                    })
                    // 品牌按机型数降序: 3,222 个品牌里头部才有内容, 字母序会让首屏全是无数据品牌
                    .OrderByDescending(brand => brand.ModelCount)
                    .ThenBy(brand => brand.Brand, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                return new MachineCatalogCategoryDto(category, brands, brands.Count, brands.Sum(brand => brand.ModelCount));
            })
            .Where(category => category.Brands.Count > 0)
            .ToList();

        var result = new MachineCatalogDto(categories);
        // 全局共享缓存配置了 SizeLimit (10000), Set 必须显式指定 Size
        _cache.Set(cacheKey, result, new MemoryCacheEntryOptions
        {
            Size = 1,
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30)
        });
        return Ok(result);
    }

    private static string NormalizeCategory(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "agriculture" => "Agriculture",
        "commercial" or "commercial vehicle" or "commercial vehicles" => "Commercial",
        "construction" or "construction equipment" => "Construction",
        "industrial" => "Industrial",
        _ => "others"
    };

    private async Task<List<MachineBrandRow>?> LoadOemDictionaryBrandsAsync(CancellationToken ct)
    {
        if (_db.Database.ProviderName?.Contains("InMemory", StringComparison.OrdinalIgnoreCase) == true)
            return null;
        try
        {
            await using var command = _db.Database.GetDbConnection().CreateCommand();
            command.CommandText = @"
                SELECT machine_brand, machine_category
                FROM catalog.oem_machine_dictionary
                WHERE is_enabled
                ORDER BY machine_brand";
            if (command.Connection!.State != System.Data.ConnectionState.Open)
                await command.Connection.OpenAsync(ct);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var result = new List<MachineBrandRow>();
            while (await reader.ReadAsync(ct))
                result.Add(new MachineBrandRow(reader.GetString(0), reader.GetString(1)));
            return result;
        }
        catch (PostgresException ex) when (IsLegacyDictionaryFallback(ex))
        {
            _logger.LogWarning(ex, "正式 OEM 机型字典尚未迁移，回退旧字典");
            return null;
        }
    }

    private async Task<List<MachineCatalogRow>?> LoadOemDictionaryCatalogAsync(CancellationToken ct)
    {
        if (_db.Database.ProviderName?.Contains("InMemory", StringComparison.OrdinalIgnoreCase) == true)
            return null;
        try
        {
            await using var command = _db.Database.GetDbConnection().CreateCommand();
            command.CommandText = @"
                SELECT machine_category, machine_brand, machine_model, oem_product_count
                FROM catalog.oem_machine_dictionary
                WHERE is_enabled
                ORDER BY machine_category, machine_brand, machine_model";
            if (command.Connection!.State != System.Data.ConnectionState.Open)
                await command.Connection.OpenAsync(ct);
            await using var reader = await command.ExecuteReaderAsync(ct);
            var result = new List<MachineCatalogRow>();
            while (await reader.ReadAsync(ct))
                result.Add(new MachineCatalogRow(
                    reader.GetString(0), reader.GetString(1), reader.GetString(2),
                    reader.IsDBNull(3) ? 0 : reader.GetInt64(3)));
            return result;
        }
        catch (PostgresException ex) when (IsLegacyDictionaryFallback(ex))
        {
            _logger.LogWarning(ex, "正式 OEM 机型字典尚未迁移，回退旧字典");
            return null;
        }
    }

    private static bool IsLegacyDictionaryFallback(PostgresException ex) =>
        ex.SqlState is PostgresErrorCodes.UndefinedTable or PostgresErrorCodes.InvalidSchemaName;

    private sealed record MachineBrandRow(string MachineBrand, string MachineCategory);
    private sealed record MachineCatalogRow(string MachineCategory, string MachineBrand, string? MachineModel, long OemProductCount);
}

/// <summary>P2.3: 按 category 聚合的 brand 响应</summary>
public record MachineBrandsAggregatedDto(
    Dictionary<string, List<string>> ByCategory,
    int TotalCount
);

public record MachineCatalogDto(List<MachineCatalogCategoryDto> Categories);
// BrandCount/ModelCount 用于前台目录显示"该分类有 N 个品牌 / M 个机型", 避免用户点进空目录
public record MachineCatalogCategoryDto(string Category, List<MachineCatalogBrandDto> Brands, int BrandCount, int ModelCount);
public record MachineCatalogBrandDto(string Brand, List<string> Models, int ModelCount);
