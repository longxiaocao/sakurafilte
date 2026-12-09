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

    // 🔧 fix(2026-12-07 走查): 目录二级导航 = 真实机型类型 (machine_name)。
    //   字典里 machine_name 为空的行走这个占位类型, 保证数据不被静默丢弃。
    private const string UnknownMachineType = "未标注类型";
    private const int TypeBrandPreview = 6;        // 每个机型类型下给出的快捷品牌数
    private const int TypeBrandModelPreview = 3;   // 快捷品牌下带的机型数
    private const int CategoryBrandPreview = 80;   // 每个分类保留的头部品牌数 (全量检索走 /search)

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
                .Select(m => new MachineCatalogRow(m.MachineCategory, m.MachineBrand, m.MachineModel ?? "", 0, null))
                .ToListAsync(ct);

            if (rows.Count == 0)
            {
                // 🔧 fix(审查): 同 Aggregated — 字典未就绪时从 machine_applications 聚合 (演示数据机型目录可用)
                rows = await _db.MachineApplications.AsNoTracking()
                    .Where(a => a.MachineBrand != null && a.MachineBrand != "")
                    .OrderBy(a => a.MachineBrand)
                    .ThenBy(a => a.MachineModel)
                    .Select(a => new MachineCatalogRow(a.MachineCategory ?? "others", a.MachineBrand ?? "", a.MachineModel ?? "", 0, null))
                    .Distinct()
                    .ToListAsync(ct);
            }
        }

        // 🔧 fix(2026-12-07 走查): 只返回真实有数据的分类。
        //   WHY: 后端此前恒返 5 个 key (含空分类), 前台把空分类也渲染成可点目录 →
        //     用户点 Agriculture/Commercial/... 得到 0 结果, 误判"目录是残留的/点不动"。
        // 🔧 fix(2026-12-07 走查 P0): 目录原来只有「分类 → 品牌」两层, Industrial 一类就有 1,516 个品牌,
        //   用户必须在 3,960 个品牌里滚动才能找到目标 —— 而真正的机型类型 (machine_name, 450 种) 完全没被用起来。
        //   (migration 052 的注释也写明: 源 Excel 没有分类列, machine_name 才是真实的 450 种取值。)
        //   现在输出 分类 → 机型类型 → 热门品牌 三级, 用户 2~3 次点击即可命中。
        var categories = AllCategories
            .Select(category =>
            {
                var categoryRows = rows
                    .Where(row => NormalizeCategory(row.MachineCategory) == category)
                    .ToList();
                if (categoryRows.Count == 0) return null;

                // 二级: 真实机型类型 (machine_name)。空值归入统一占位, 不丢数据。
                var types = categoryRows
                    .GroupBy(
                        row => string.IsNullOrWhiteSpace(row.MachineName) ? UnknownMachineType : row.MachineName!.Trim(),
                        StringComparer.OrdinalIgnoreCase)
                    .Select(typeGroup =>
                    {
                        var typeBrandNames = typeGroup
                            .GroupBy(row => row.MachineBrand, StringComparer.OrdinalIgnoreCase)
                            .Select(brandGroup =>
                            {
                                var typeModels = brandGroup
                                    .Where(row => !string.IsNullOrWhiteSpace(row.MachineModel))
                                    .OrderByDescending(row => row.OemProductCount)
                                    .ThenBy(row => row.MachineModel, StringComparer.OrdinalIgnoreCase)
                                    .Select(row => row.MachineModel!)
                                    .Distinct(StringComparer.OrdinalIgnoreCase)
                                    .Take(TypeBrandModelPreview)
                                    .ToList();
                                return new MachineCatalogBrandDto(brandGroup.First().MachineBrand, typeModels,
                                    brandGroup.Count(row => !string.IsNullOrWhiteSpace(row.MachineModel)));
                            })
                            .OrderByDescending(brand => brand.ModelCount)
                            .ThenBy(brand => brand.Brand, StringComparer.OrdinalIgnoreCase)
                            .ToList();
                        return new MachineCatalogTypeDto(
                            typeGroup.Key,
                            typeBrandNames.Count,
                            typeGroup.Count(row => !string.IsNullOrWhiteSpace(row.MachineModel)),
                            typeGroup.Sum(row => row.OemProductCount),
                            // 类型下只给前几个品牌做快捷入口, 全量靠"点类型搜索"或后端品牌搜索
                            typeBrandNames.Take(TypeBrandPreview).ToList());
                    })
                    .OrderByDescending(type => type.ProductCount)
                    .ThenByDescending(type => type.ModelCount)
                    .ThenBy(type => type.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var allBrands = categoryRows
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
                            .Select(row => row.MachineModel!)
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
                // 每类只保留头部品牌 (类型层已经是主路径), 避免 JSON 再次膨胀到 15MB;
                //   品牌全量检索走 GET /api/public/machine-brands/search
                var brands = allBrands.Take(CategoryBrandPreview).ToList();
                // 计数用全量, 不能用截断后的 brands (否则 Industrial 会显示 80 而不是 1,516)
                return new MachineCatalogCategoryDto(
                    category, brands, allBrands.Count, allBrands.Sum(brand => brand.ModelCount), types);
            })
            // 🔧 fix(2026-12-09 CS8602): Where(not null)+Select(!) 不会改变 IEnumerable 元素类型的
            //   可空注解, 下游 categories.Sum(c => c.Types.Count) 仍被判可能解引用空。
            //   OfType<T> 在类型系统层面过滤 null, 运行时行为不变, 警告消除。
            .OfType<MachineCatalogCategoryDto>()
            .ToList();

        // 🔧 fix(2026-12-09 CS8602): MachineCatalogCategoryDto.Types 声明为可空 (默认 null);
        //   本处构造都传了 types, 但类型系统无法推断。用 ?? 0 兜底, 避免将来漏传时 NRE。
        var result = new MachineCatalogDto(categories, categories.Sum(c => c.Types?.Count ?? 0));
        // 全局共享缓存配置了 SizeLimit (10000), Set 必须显式指定 Size
        _cache.Set(cacheKey, result, new MemoryCacheEntryOptions
        {
            Size = 1,
            AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30)
        });
        return Ok(result);
    }

    /// <summary>
    /// 目录内搜索: 一次同时命中「品牌」与「机型类型」。
    /// WHY: 目录为控制 JSON 体积, 每个分类只带回头部 80 个品牌 (全库 3,960 个),
    ///   所以前端不能再用内存过滤 —— 关键词检索必须走后端全量。
    /// </summary>
    [HttpGet("search")]
    public async Task<IActionResult> Search(
        [FromQuery(Name = "q")] string? q,
        [FromQuery(Name = "limit")] int? limit,
        CancellationToken ct)
    {
        var keyword = (q ?? string.Empty).Trim();
        var take = Math.Clamp(limit ?? 8, 1, 30);
        if (keyword.Length == 0)
            return Ok(new MachineCatalogSearchDto(new(), new()));
        if (keyword.Length > 64) keyword = keyword[..64];

        if (_db.Database.ProviderName?.Contains("InMemory", StringComparison.OrdinalIgnoreCase) == true)
            return Ok(new MachineCatalogSearchDto(new(), new()));

        try
        {
            await using var connection = _db.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
                await connection.OpenAsync(ct);

            var brands = new List<MachineCatalogSearchBrandDto>();
            await using (var command = connection.CreateCommand())
            {
                // 表达式索引 idx_oem_dictionary_brand_norm_trgm 正好覆盖这个 regexp_replace + LIKE
                command.CommandText = """
                    SELECT machine_brand, machine_category, count(*) AS model_count
                    FROM catalog.oem_machine_dictionary
                    WHERE is_enabled
                      AND regexp_replace(lower(machine_brand), '[^[:alnum:]]', '', 'g') LIKE '%' || @q || '%'
                    GROUP BY 1, 2
                    ORDER BY 3 DESC, 1
                    LIMIT @take
                    """;
                var qp = command.CreateParameter();
                qp.ParameterName = "q";
                qp.Value = keyword.ToLowerInvariant();
                command.Parameters.Add(qp);
                var tp = command.CreateParameter();
                tp.ParameterName = "take";
                tp.Value = take;
                command.Parameters.Add(tp);
                await using var reader = await command.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    brands.Add(new MachineCatalogSearchBrandDto(
                        reader.GetString(0), NormalizeCategory(reader.GetString(1)), (int)reader.GetInt64(2)));
            }

            var types = new List<MachineCatalogSearchTypeDto>();
            await using (var command = connection.CreateCommand())
            {
                command.CommandText = """
                    SELECT machine_name, machine_category,
                           count(DISTINCT machine_brand) AS brand_count,
                           count(*) AS model_count,
                           sum(oem_product_count) AS product_count
                    FROM catalog.oem_machine_dictionary
                    WHERE is_enabled AND machine_name IS NOT NULL AND btrim(machine_name) <> ''
                      AND lower(machine_name) LIKE '%' || @q || '%'
                    GROUP BY 1, 2
                    ORDER BY 5 DESC, 4 DESC
                    LIMIT @take
                    """;
                var qp = command.CreateParameter();
                qp.ParameterName = "q";
                qp.Value = keyword.ToLowerInvariant();
                command.Parameters.Add(qp);
                var tp = command.CreateParameter();
                tp.ParameterName = "take";
                tp.Value = take;
                command.Parameters.Add(tp);
                await using var reader = await command.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                    types.Add(new MachineCatalogSearchTypeDto(
                        reader.GetString(0), NormalizeCategory(reader.GetString(1)),
                        (int)reader.GetInt64(2), (int)reader.GetInt64(3), reader.GetInt64(4)));
            }

            return Ok(new MachineCatalogSearchDto(brands, types));
        }
        catch (PostgresException ex) when (IsLegacyDictionaryFallback(ex))
        {
            _logger.LogWarning(ex, "正式 OEM 机型字典尚未迁移，目录搜索返回空");
            return Ok(new MachineCatalogSearchDto(new(), new()));
        }
    }

    private static string NormalizeCategory(string? value) => value?.Trim().ToLowerInvariant() switch    {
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
                SELECT machine_category, machine_brand, machine_model, oem_product_count, machine_name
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
                    reader.IsDBNull(3) ? 0 : reader.GetInt64(3),
                    // 🔧 fix(2026-12-07 走查): 目录需要 machine_name (真实机型类型, 450 种) 作为二级导航,
                    //   否则只能在 3,960 个品牌里滚动。
                    reader.IsDBNull(4) ? null : reader.GetString(4)));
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
    private sealed record MachineCatalogRow(string MachineCategory, string MachineBrand, string? MachineModel, long OemProductCount, string? MachineName);
}

/// <summary>P2.3: 按 category 聚合的 brand 响应</summary>
public record MachineBrandsAggregatedDto(
    Dictionary<string, List<string>> ByCategory,
    int TotalCount
);

public record MachineCatalogDto(List<MachineCatalogCategoryDto> Categories, int TypeCount = 0);
// BrandCount/ModelCount 用于前台目录显示"该分类有 N 个品牌 / M 个机型", 避免用户点进空目录
// Types: 真实机型类型 (machine_name) 二级导航; 老前端忽略即可
public record MachineCatalogCategoryDto(
    string Category, List<MachineCatalogBrandDto> Brands, int BrandCount, int ModelCount,
    List<MachineCatalogTypeDto>? Types = null);
public record MachineCatalogBrandDto(string Brand, List<string> Models, int ModelCount);
// ProductCount: 该类型下适配的 OEM 产品数之和, 用于目录排序 (热门类型靠前)
public record MachineCatalogTypeDto(
    string Name, int BrandCount, int ModelCount, long ProductCount, List<MachineCatalogBrandDto> Brands);

/// <summary>目录内搜索: 品牌命中 + 机型类型命中 (前端目录搜索框一次请求拿两类)</summary>
public record MachineCatalogSearchDto(
    List<MachineCatalogSearchBrandDto> Brands,
    List<MachineCatalogSearchTypeDto> Types);
public record MachineCatalogSearchBrandDto(string Brand, string Category, int ModelCount);
public record MachineCatalogSearchTypeDto(
    string Name, string Category, int BrandCount, int ModelCount, long ProductCount);
