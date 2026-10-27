using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SakuraFilter.Api.Extensions;
using SakuraFilter.Core.Entities;
using SakuraFilter.Core.Validation;
using SakuraFilter.Infrastructure.Data;
using System.Text.Json.Serialization;
using System.Data.Common;
using Npgsql;
using NpgsqlTypes;

namespace SakuraFilter.Api.Services;

/// <summary>
/// DictMachine 字典服务 (Day 10+ P2.2)
/// 用途: 多字段字典 (3 字段: machine_brand + machine_model + machine_name)
/// 设计:
///   - 主值字段 MachineBrand, List/Typeahead 走 3 字段 OR 匹配
/// </summary>
public class MachineDictService : BaseDictService<DictMachine>
{
    private readonly IMemoryCache _cache;

    public MachineDictService(ProductDbContext db, ILogger<MachineDictService> logger, IMemoryCache cache)
        : base(db, logger, tableName: "dict_machine", maxLength: 200)
    {
        _cache = cache;
    }

    protected override string ValueProperty => "MachineBrand";
    protected override string SortOrderProperty => "SortOrder";
    protected override string DeletedAtProperty => "DeletedAt";
    protected override DbSet<DictMachine> Set(ProductDbContext ctx) => ctx.DictMachines;

    // P2.2 多字段扩展: List/Typeahead 走 3 字段 OR 匹配
    protected override IReadOnlyList<string> ExtraSearchProperties => new[] { "MachineModel", "MachineName" };

    protected override string GetValue(DictMachine item) => item.MachineBrand;
    protected override void SetValue(DictMachine item, string value) => item.MachineBrand = value;
    protected override int GetSortOrder(DictMachine item) => item.SortOrder;
    protected override void SetSortOrder(DictMachine item, int sortOrder) => item.SortOrder = sortOrder;
    protected override DateTime? GetDeletedAt(DictMachine item) => item.DeletedAt;
    protected override void SetDeletedAt(DictMachine item, DateTime? deletedAt) => item.DeletedAt = deletedAt;
    protected override long GetId(DictMachine item) => item.Id;

    // 业务: xrefCount 实时聚合 machine_applications.machine_brand
    public override async Task<long> GetXrefCountAsync(string value, CancellationToken ct = default)
        => await _db.MachineApplications.AsNoTracking()
            .CountAsync(m => m.MachineBrand == value, ct);

    public async Task<List<MachineItem>> ListMachinesAsync(
        string? q, bool includeDeleted, int? limit, CancellationToken ct = default, bool includeDisabled = false)
    {
        // 后台管理默认包含停用项 (便于查看/恢复); 公开联想/级联默认只返回启用项
        var oemRows = await LoadOemItemsAsync(q, limit ?? 100, null, includeDisabled, ct);
        if (oemRows != null)
            return oemRows;
        var rows = await ListAsync(q, includeDeleted, limit, ct);
        return rows.Select(b => new MachineItem(
            b.Id, b.MachineBrand, b.MachineModel, b.MachineName, b.MachineCategory, b.SortOrder,
            b.CreatedAt, b.UpdatedAt, b.DeletedAt, 0)).ToList();
    }

    // P2.3: 按 category 过滤的 active machine 列表 (4 大类: Agriculture/Commercial/Construction/others)
    public async Task<List<MachineItem>> ListMachinesByCategoryAsync(
        string category, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(category))
            return new List<MachineItem>();
        var oemRows = await LoadOemItemsAsync(null, 100000, category, includeDisabled: false, ct);
        if (oemRows != null)
            return oemRows;
        var rows = await _db.DictMachines.AsNoTracking()
            .Where(m => m.DeletedAt == null && m.MachineCategory == category)
            .OrderBy(m => m.SortOrder)
            .ThenBy(m => m.MachineBrand)
            .ToListAsync(ct);
        return rows.Select(b => new MachineItem(
            b.Id, b.MachineBrand, b.MachineModel, b.MachineName, b.MachineCategory, b.SortOrder,
            b.CreatedAt, b.UpdatedAt, b.DeletedAt, 0)).ToList();
    }

    // P2.3: 更新指定 machine 的 category 字段
    public async Task UpdateMachineCategoryAsync(long id, string category, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(category))
            throw new ArgumentException("category 不能为空");
        if (category != "Agriculture" && category != "Commercial"
            && category != "Construction" && category != "others")
            throw new ArgumentException(
                $"category 必须是 Agriculture/Commercial/Construction/others 之一, 实际: {category}");
        var entity = await _db.DictMachines.FirstOrDefaultAsync(m => m.Id == id, ct)
            ?? throw new KeyNotFoundException($"dict_machine id={id} 不存在");
        if (entity.MachineCategory == category)
            return;  // 幂等
        entity.MachineCategory = category;
        entity.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync(ct);
        InvalidateMachineCaches();
        _logger.LogInformation("[dict_machine] 更新 category id={Id} brand={Brand} -> {Category}",
            entity.Id, entity.MachineBrand, category);
    }

    public async Task<List<MachineTypeaheadItem>> TypeaheadMachinesAsync(
        string? q, int? limit, CancellationToken ct = default)
    {
        var oemRows = await LoadOemItemsAsync(q, limit ?? 20, null, includeDisabled: false, ct);
        if (oemRows != null)
            return oemRows.Select(b => new MachineTypeaheadItem(b.Id, b.MachineBrand, b.MachineModel, b.MachineName)).ToList();
        var rows = await TypeaheadAsync(q, limit ?? 20, ct);
        return rows.Select(b => new MachineTypeaheadItem(b.Id, b.MachineBrand, b.MachineModel, b.MachineName)).ToList();
    }

    /// <summary>
    /// 查询机型三级树: MachineCategory → MachineBrand → MachineModel
    /// 用途: 前端机型选择级联组件的数据源 (后台管理 + 前台筛选)
    /// 缓存: IMemoryCache 5 分钟, 启停操作会主动清除缓存
    /// 排序: 每级按字母序 (category asc, brand asc, model asc)
    /// 去重: DISTINCT ON 按 (category, brand, model) 去重, 避免 196 万行全量加载导致卡死
    /// 空数据: 返回空 List, 不返回 null
    /// includeDisabled: 公开入口 false (默认), 后台管理 true (可查看/恢复停用项)
    /// </summary>
    public async Task<List<MachineTreeNode>> GetTreeAsync(CancellationToken ct = default, bool includeDisabled = false)
    {
        // WHY 两套缓存键: 公开树与后台含停用树不能互相污染; 启停写操作同时清除两者。
        var cacheKey = includeDisabled ? OemCatalogCacheKeys.MachineTreeAll : OemCatalogCacheKeys.MachineTree;
        if (_cache.TryGetValue(cacheKey, out List<MachineTreeNode>? cached) && cached != null)
            return cached;

        var rows = await LoadTreeRowsAsync(includeDisabled, ct);

        // 分组聚合: category (一级) → brand (二级) → model (三级, 每行一个节点)
        // WHY 内存分组而非 SQL GROUP BY: 三级嵌套结构在 SQL 中需多次 JOIN, 内存 LINQ 更清晰
        var tree = rows
            .GroupBy(m => m.MachineCategory)
            .Select(catGroup => new MachineTreeNode(
                catGroup.Key,
                catGroup
                    .GroupBy(m => m.MachineBrand)
                    .Select(brandGroup => new MachineBrandNode(
                        brandGroup.Key,
                        brandGroup
                            .Select(m => new MachineModelNode(m.MachineId, m.MachineModel ?? m.MachineName ?? ""))
                            .OrderBy(m => m.ModelName)
                            .ToList()))
                    .OrderBy(b => b.Brand)
                    .ToList()))
            .OrderBy(c => c.Category)
            .ToList();

        _cache.SetWithSize(cacheKey, tree, TimeSpan.FromMinutes(5), 100);
        return tree;
    }

    private async Task<List<MachineTreeRow>> LoadTreeRowsAsync(bool includeDisabled, CancellationToken ct)
    {
        // 单元测试使用 InMemory，继续读取测试夹具；生产 PostgreSQL 读取正式 OEM 字典。
        if (_db.Database.ProviderName?.Contains("InMemory", StringComparison.OrdinalIgnoreCase) == true)
            return await LoadLegacyTreeRowsAsync(ct);

        var connection = _db.Database.GetDbConnection();
        try
        {
            if (connection.State != System.Data.ConnectionState.Open)
                await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT id, machine_category, machine_brand, machine_model, machine_name
                FROM catalog.oem_machine_dictionary
                WHERE (@include_disabled OR is_enabled)
                ORDER BY machine_category, machine_brand, machine_model, id";
            command.Parameters.Add(new NpgsqlParameter("include_disabled", NpgsqlDbType.Boolean) { Value = includeDisabled });
            await using var reader = await command.ExecuteReaderAsync(ct);
            var rows = new List<MachineTreeRow>();
            while (await reader.ReadAsync(ct))
            {
                rows.Add(new MachineTreeRow(
                    reader.GetInt64(0),
                    reader.IsDBNull(1) ? "others" : reader.GetString(1),
                    reader.IsDBNull(2) ? "" : reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4)));
            }
            // WHY 区分 "表为空" 与 "全部停用": 表存在但当前筛选无可展示行时返回空,
            //   不能回退旧字典 (否则停用项会从 legacy 字典泄漏到公开树)。
            if (rows.Count > 0 || await HasOemDictionaryRowsAsync(ct))
                return rows;
        }
        catch (DbException ex)
        {
            _logger.LogWarning(ex, "OEM 机型字典不可用，回退旧字典");
        }
        return await LoadLegacyTreeRowsAsync(ct);
    }

    /// <summary>正式机型字典是否有任意记录 (用于区分"未迁移"与"全部停用")</summary>
    private async Task<bool> HasOemDictionaryRowsAsync(CancellationToken ct)
    {
        var connection = _db.Database.GetDbConnection();
        try
        {
            if (connection.State != System.Data.ConnectionState.Open)
                await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT EXISTS (SELECT 1 FROM catalog.oem_machine_dictionary)";
            var result = await command.ExecuteScalarAsync(ct);
            return result is bool exists && exists;
        }
        catch (DbException ex)
        {
            _logger.LogWarning(ex, "OEM 机型字典状态检查失败");
            return false;
        }
    }

    private async Task<List<MachineTreeRow>> LoadLegacyTreeRowsAsync(CancellationToken ct)
    {
        // 查询所有未删除的 machine 记录, 数据库层预排序减少内存排序开销
        // WHY DISTINCT: dict_machine 有 196 万行但仅 39.6 万唯一 (category, brand, model) 组合,
        //   全量加载会导致前端 el-tree 卡死 (V24-F105 客户反馈)。
        //   使用 DISTINCT ON 在数据库层去重, 配合复合索引 idx_dict_machine_tree 实现增量排序,
        //   查询耗时从 23s 降至 1.7s (10x 优化)。
        //   使用 Raw SqlQuery 执行 PostgreSQL DISTINCT ON 语法。
        return await _db.DictMachines
            .FromSqlRaw(@"
                SELECT DISTINCT ON (machine_category, machine_brand, machine_model)
                    id, machine_category, machine_brand, machine_model, machine_name
                FROM dict_machine
                WHERE deleted_at IS NULL
                ORDER BY machine_category, machine_brand, machine_model, id
            ")
            .AsNoTracking()
            .Select(m => new MachineTreeRow(m.Id, m.MachineCategory, m.MachineBrand, m.MachineModel, m.MachineName))
            .ToListAsync(ct);
    }

    private sealed record MachineTreeRow(long MachineId, string MachineCategory, string MachineBrand, string? MachineModel, string? MachineName);

    private async Task<List<MachineItem>?> LoadOemItemsAsync(
        string? q, int limit, string? category, bool includeDisabled, CancellationToken ct)
    {
        if (_db.Database.ProviderName?.Contains("InMemory", StringComparison.OrdinalIgnoreCase) == true)
            return null;
        try
        {
            var connection = _db.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
                await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT id, machine_brand, machine_model, machine_name, machine_category,
                       first_seen_at, last_seen_at, is_enabled, disabled_at, disabled_by
                FROM catalog.oem_machine_dictionary
                WHERE (@category IS NULL OR machine_category = @category)
                  AND (@include_disabled OR is_enabled)
                  AND (@q = '' OR machine_brand ILIKE '%' || @q || '%'
                    OR machine_model ILIKE '%' || @q || '%'
                    OR COALESCE(machine_name, '') ILIKE '%' || @q || '%')
                ORDER BY machine_brand, machine_model, id
                LIMIT @limit";
            // WHY 显式 NpgsqlDbType: `@category IS NULL` 等写法下, 传 DBNull 时 PG 无法推断参数类型,
            //   会抛 42P08 "无法确定参数的数据类型" (raw SQL 路径曾静默回退 legacy 字典)。
            command.Parameters.Add(new NpgsqlParameter("q", NpgsqlDbType.Text) { Value = q?.Trim() ?? "" });
            command.Parameters.Add(new NpgsqlParameter("category", NpgsqlDbType.Text) { Value = (object?)category ?? DBNull.Value });
            command.Parameters.Add(new NpgsqlParameter("include_disabled", NpgsqlDbType.Boolean) { Value = includeDisabled });
            command.Parameters.Add(new NpgsqlParameter("limit", NpgsqlDbType.Integer) { Value = Math.Clamp(limit, 1, 100000) });
            await using var reader = await command.ExecuteReaderAsync(ct);
            var result = new List<MachineItem>();
            while (await reader.ReadAsync(ct))
            {
                result.Add(new MachineItem(reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetString(4), 0,
                    reader.GetDateTime(5), reader.GetDateTime(6), null, 0,
                    reader.GetBoolean(7),
                    reader.IsDBNull(8) ? null : reader.GetDateTime(8),
                    reader.IsDBNull(9) ? null : reader.GetString(9)));
            }
            if (result.Count > 0 || await HasOemDictionaryRowsAsync(ct))
                return result;
        }
        catch (DbException ex)
        {
            _logger.LogWarning(ex, "正式 OEM 机型字典不可用，回退旧字典查询");
        }
        return null;
    }

    /// <summary>
    /// 机型总数 (与 ListMachinesAsync 同源): 正式 OEM 字典存在时按其过滤条件计数,
    /// 表不存在/不可用时回退 legacy 字典计数。
    /// </summary>
    public async Task<long> CountMachinesAsync(
        string? q, bool includeDeleted, CancellationToken ct = default, bool includeDisabled = false)
    {
        if (_db.Database.ProviderName?.Contains("InMemory", StringComparison.OrdinalIgnoreCase) == true)
            return await CountAsync(q, includeDeleted, ct);
        try
        {
            var connection = _db.Database.GetDbConnection();
            if (connection.State != System.Data.ConnectionState.Open)
                await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = @"
                SELECT count(*)
                FROM catalog.oem_machine_dictionary
                WHERE (@include_disabled OR is_enabled)
                  AND (@q = '' OR machine_brand ILIKE '%' || @q || '%'
                    OR machine_model ILIKE '%' || @q || '%'
                    OR COALESCE(machine_name, '') ILIKE '%' || @q || '%')";
            command.Parameters.Add(new NpgsqlParameter("q", NpgsqlDbType.Text) { Value = q?.Trim() ?? "" });
            command.Parameters.Add(new NpgsqlParameter("include_disabled", NpgsqlDbType.Boolean) { Value = includeDisabled });
            var result = await command.ExecuteScalarAsync(ct);
            return result is long count ? count : 0;
        }
        catch (DbException ex)
        {
            _logger.LogWarning(ex, "正式 OEM 机型字典计数不可用，回退旧字典计数");
            return await CountAsync(q, includeDeleted, ct);
        }
    }

    /// <summary>
    /// 启用/停用正式 OEM 机型 (幂等)
    /// 停用: 保留记录, 写 disabled_at/disabled_by; 启用: 清空审计字段
    /// 每次调用都清除机型树/公开目录缓存, 使前端无需重启服务即可生效
    /// </summary>
    public async Task<MachineItem> SetOemMachineEnabledAsync(
        long id, bool enabled, string? @operator, CancellationToken ct = default)
    {
        var entity = await _db.OemMachineDictionaries.FirstOrDefaultAsync(m => m.Id == id, ct)
            ?? throw new KeyNotFoundException($"MACHINE_NOT_FOUND: 机型 id={id} 不存在");

        var repeated = entity.IsEnabled == enabled;
        if (!repeated)
        {
            entity.IsEnabled = enabled;
            entity.DisabledAt = enabled ? null : DateTime.UtcNow;
            entity.DisabledBy = enabled ? null : (@operator ?? "admin");
            await _db.SaveChangesAsync(ct);
        }

        // WHY 无论是否重复操作都清缓存: 可能存在上一次写库成功但缓存清理失败的情况, 保持最终一致。
        _cache.Remove(OemCatalogCacheKeys.MachineTree);
        _cache.Remove(OemCatalogCacheKeys.MachineTreeAll);
        _cache.Remove(OemCatalogCacheKeys.PublicMachineCatalog);
        OemCatalogCacheKeys.BumpVisibility();

        _logger.LogInformation(
            "[oem_machine] operator={Operator} id={Id} brand={Brand} model={Model} enabled={Enabled} repeated={Repeated}",
            @operator ?? "unknown", entity.Id, entity.MachineBrand, entity.MachineModel, enabled, repeated);

        return new MachineItem(entity.Id, entity.MachineBrand, entity.MachineModel, entity.MachineName,
            entity.MachineCategory, 0, entity.FirstSeenAt, entity.LastSeenAt, null, 0,
            entity.IsEnabled, entity.DisabledAt, entity.DisabledBy);
    }

    // Day 11 Phase 1 BUG FIX B: 加 category 参数 (之前 create 漏传, 与 update 不对称)
    public async Task<MachineItem> CreateMachineAsync(
        string brand, string? model, string? name, int? sortOrder, string? category = null, CancellationToken ct = default)
    {
        var b = await CreateAsync(brand, sortOrder, ct);
        b.MachineModel = string.IsNullOrWhiteSpace(model) ? null : model.Trim();
        b.MachineName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        // Day 11 Phase 1 BUG FIX B: create 时也写 category (默认 "others")
        if (!string.IsNullOrWhiteSpace(category))
        {
            var cat = category.Trim();
            if (cat != "automobile" && cat != "engineering" && cat != "others")
                throw new ArgumentException($"MachineCategory 必须是 automobile/engineering/others, 实际: {cat}");
            b.MachineCategory = cat;
        }
        await _db.SaveChangesAsync(ct);
        InvalidateMachineCaches();
        return new MachineItem(b.Id, b.MachineBrand, b.MachineModel, b.MachineName, b.MachineCategory, b.SortOrder,
            b.CreatedAt, b.UpdatedAt, b.DeletedAt, 0);
    }

    public async Task<MachineItem> UpdateMachineAsync(
        long id, string? brand, string? model, string? name, int? sortOrder, string? category, CancellationToken ct = default)
    {
        var b = await UpdateAsync(id, brand, sortOrder, ct);
        if (model != null) b.MachineModel = string.IsNullOrWhiteSpace(model) ? null : model.Trim();
        if (name != null) b.MachineName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        // P2.3: category 单独更新, 校验 4 大类
        if (category != null)
        {
            if (category != "Agriculture" && category != "Commercial"
                && category != "Construction" && category != "others")
                throw new ArgumentException(
                    $"category 必须是 Agriculture/Commercial/Construction/others 之一, 实际: {category}");
            if (b.MachineCategory != category)
            {
                b.MachineCategory = category;
                b.UpdatedAt = DateTime.UtcNow;
            }
        }
        await _db.SaveChangesAsync(ct);
        InvalidateMachineCaches();
        var cnt = await GetXrefCountAsync(b.MachineBrand, ct);
        return new MachineItem(b.Id, b.MachineBrand, b.MachineModel, b.MachineName, b.MachineCategory, b.SortOrder,
            b.CreatedAt, b.UpdatedAt, b.DeletedAt, cnt);
    }

    public async Task DeleteMachineAsync(long id, CancellationToken ct = default)
    {
        await DeleteAsync(id, ct);
        InvalidateMachineCaches();
    }

    public async Task<MachineItem> RestoreMachineAsync(long id, CancellationToken ct = default)
    {
        var b = await RestoreAsync(id, ct);
        InvalidateMachineCaches();
        var cnt = await GetXrefCountAsync(b.MachineBrand, ct);
        return new MachineItem(b.Id, b.MachineBrand, b.MachineModel, b.MachineName, b.MachineCategory, b.SortOrder,
            b.CreatedAt, b.UpdatedAt, b.DeletedAt, cnt);
    }

    public Task ReorderMachinesAsync(List<MachineReorderItem> items, CancellationToken ct = default)
        => ReorderMachinesAndInvalidateAsync(items, ct);

    private async Task ReorderMachinesAndInvalidateAsync(List<MachineReorderItem> items, CancellationToken ct)
    {
        await ReorderAsync(items.Select(i => (i.Id, i.SortOrder)).ToList(), ct);
        InvalidateMachineCaches();
    }

    /// <summary>
    /// 清理公开机型目录、三级树和联想相关缓存。
    /// WHY: 正式 OEM 字典未迁移时公开目录会回退到 dict_machine；旧字典写入也必须立即生效。
    /// </summary>
    private void InvalidateMachineCaches()
    {
        _cache.Remove(OemCatalogCacheKeys.MachineTree);
        _cache.Remove(OemCatalogCacheKeys.MachineTreeAll);
        _cache.Remove(OemCatalogCacheKeys.PublicMachineCatalog);
        OemCatalogCacheKeys.BumpVisibility();
    }

    // ========== Task 2: 批量绑定 MR.1 到机型 ==========
    // WHY 独立方法: 现有 machine_applications 表按 product_id 关联且含丰富机型字段,
    //   不支持按 dict_machine.id + mr_1 批量绑定; 新增 MachineMr1Binding 表承载此关系
    // 设计:
    //   - 单事务: 查询 + 删除 + 插入原子完成, 避免部分写入
    //   - 幂等: 先查已存在 (machine_id, mr_1) 绑定, 跳过 (等价 ON CONFLICT DO NOTHING)
    //   - replace=true: 先删除该机型所有绑定再插入, 保证最终状态 = mr1List
    //   - replace=false: 增量追加, 已存在的跳过
    public async Task<BatchBindResponse> BatchBindAsync(BatchBindRequest req, string @operator, CancellationToken ct)
    {
        // 校验 1: machineId 必须存在于 dict_machines
        var machineExists = await _db.DictMachines.AsNoTracking()
            .AnyAsync(m => m.Id == req.MachineId, ct);
        if (!machineExists)
            throw new KeyNotFoundException($"MACHINE_NOT_FOUND: 机型 id={req.MachineId} 不存在");

        // 校验 2: mr1List 数量 1-200
        if (req.Mr1List == null || req.Mr1List.Count == 0)
            throw new ArgumentException("BATCH_BIND_LIMIT_EXCEEDED: mr1_list 不能为空");
        if (req.Mr1List.Count > 200)
            throw new ArgumentException(
                $"BATCH_BIND_LIMIT_EXCEEDED: mr1_list 数量不能超过 200 (实际: {req.Mr1List.Count})");

        // 校验 3: 每个 MR.1 格式 ^[A-Za-z0-9]{1,10}$ (复用 Mr1Validator, 空字符串也视为格式无效)
        //   WHY 统一抛 MR1_FORMAT_INVALID: 批量绑定场景中空字符串的 MR.1 是格式问题而非"必填缺失"
        var normalizedMr1List = new List<string>(req.Mr1List.Count);
        foreach (var raw in req.Mr1List)
        {
            var trimmed = raw?.Trim() ?? "";
            if (!Mr1Validator.TryNormalize(trimmed, out var normalized, out _))
                throw new ArgumentException(
                    $"MR1_FORMAT_INVALID: MR.1 必须为 1-10 位字母数字 (实际: '{trimmed}')");
            normalizedMr1List.Add(normalized!);
        }

        // 开启单事务 (参考 AdminProductService.CreateAsync)
        await using var tx = await _db.Database.BeginTransactionAsync(ct);
        try
        {
            // 查询 mr1List 中实际存在于 products 表的 mr_1
            var existingMr1s = await _db.Products.AsNoTracking()
                .Where(p => p.Mr1 != null && normalizedMr1List.Contains(p.Mr1))
                .Select(p => p.Mr1!)
                .ToListAsync(ct);
            var existingMr1Set = existingMr1s.ToHashSet();
            var notFound = normalizedMr1List.Where(m => !existingMr1Set.Contains(m)).ToList();

            // 若 Replace=true: 先删除该机型的所有绑定 (记录 removed 数)
            int removed = 0;
            if (req.Replace)
            {
                var existingBindings = await _db.MachineMr1Bindings
                    .Where(b => b.MachineId == req.MachineId)
                    .ToListAsync(ct);
                removed = existingBindings.Count;
                if (removed > 0)
                    _db.MachineMr1Bindings.RemoveRange(existingBindings);
            }

            // 幂等插入: 查询已存在的 (machine_id, mr_1) 绑定, 跳过 (等价 ON CONFLICT DO NOTHING)
            //   WHY 先查再插而非依赖 DB 唯一约束: InMemory 测试不支持 ON CONFLICT raw SQL,
            //        先查后插在事务内保证幂等 (READ COMMITTED 下并发场景由唯一约束兜底)
            var alreadyBoundMr1s = req.Replace
                ? new HashSet<string>()  // replace 模式已清空, 无需跳过
                : (await _db.MachineMr1Bindings
                    .Where(b => b.MachineId == req.MachineId && existingMr1s.Contains(b.Mr1))
                    .Select(b => b.Mr1)
                    .ToListAsync(ct)).ToHashSet();

            int bound = 0;
            int skipped = 0;
            foreach (var mr1 in existingMr1s)
            {
                if (alreadyBoundMr1s.Contains(mr1))
                {
                    skipped++;
                }
                else
                {
                    _db.MachineMr1Bindings.Add(new MachineMr1Binding
                    {
                        MachineId = req.MachineId,
                        Mr1 = mr1,
                        CreatedAt = DateTime.UtcNow
                    });
                    bound++;
                }
            }

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            _logger.LogInformation(
                "batch-bind operator={Op} machineId={Id} bound={Bound} skipped={Skipped} removed={Removed} notFound={NotFound}",
                @operator, req.MachineId, bound, skipped, removed, notFound.Count);

            return new BatchBindResponse(bound, skipped, removed, notFound);
        }
        catch (Exception ex) when (ex is not KeyNotFoundException && ex is not ArgumentException)
        {
            // 业务异常 (机型不存在 / 校验失败) 直接抛出: await using 会自动 rollback 未 commit 的事务
            // 其他异常显式回滚 + 记日志 + 重抛
            await tx.RollbackAsync(ct);
            _logger.LogError(ex, "batch-bind 事务回滚 machineId={Id}", req.MachineId);
            throw;
        }
    }
}

// IsEnabled 为 null 表示 legacy dict_machine 行 (无启停概念); 正式 OEM 行始终为 true/false
public record MachineItem(
    long Id, string MachineBrand, string? MachineModel, string? MachineName, string MachineCategory, int SortOrder,
    DateTime CreatedAt, DateTime UpdatedAt, DateTime? DeletedAt, long XrefCount,
    bool? IsEnabled = null, DateTime? DisabledAt = null, string? DisabledBy = null);
public record MachineTypeaheadItem(long Id, string MachineBrand, string? MachineModel, string? MachineName);
public record MachineReorderItem(long Id, int SortOrder);
public record MachineReorderRequest(List<MachineReorderItem> Items);
// Day 11 Phase 1 BUG FIX B: 补 MachineCategory 字段 (之前 create 漏传, update 有, 不对称)
public record MachineCreateRequest(string MachineBrand, string? MachineModel, string? MachineName, int? SortOrder, string? MachineCategory = null);
// P2.3: 加 MachineCategory 字段, 允许前端在 update 时一并改 category
public record MachineUpdateRequest(
    string? MachineBrand, string? MachineModel, string? MachineName, int? SortOrder, string? MachineCategory = null);

// Task 2: 批量绑定 MR.1 到机型 — 请求/响应 DTO
//   JSON 字段用 snake_case (项目约定), 错误码无 ERR_ 前缀
public record BatchBindRequest(
    [property: JsonPropertyName("machine_id")] long MachineId,
    [property: JsonPropertyName("mr1_list")] List<string> Mr1List,
    [property: JsonPropertyName("replace")] bool Replace);

public record BatchBindResponse(
    [property: JsonPropertyName("bound")] int Bound,
    [property: JsonPropertyName("skipped")] int Skipped,
    [property: JsonPropertyName("removed")] int Removed,
    [property: JsonPropertyName("not_found")] List<string> NotFound);

// Task 1: 机型三级树查询返回类型 (MachineCategory → MachineBrand → MachineModel)
//   JSON 字段用 snake_case (项目约定)
public record MachineTreeNode(
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("brands")] List<MachineBrandNode> Brands);

public record MachineBrandNode(
    [property: JsonPropertyName("brand")] string Brand,
    [property: JsonPropertyName("models")] List<MachineModelNode> Models);

public record MachineModelNode(
    [property: JsonPropertyName("machine_id")] long MachineId,
    [property: JsonPropertyName("model_name")] string ModelName);
