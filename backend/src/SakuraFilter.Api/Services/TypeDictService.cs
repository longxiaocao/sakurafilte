using Microsoft.EntityFrameworkCore;
using SakuraFilter.Core.Entities;
using SakuraFilter.Infrastructure.Data;
using System.Text.Json;

namespace SakuraFilter.Api.Services;

/// <summary>
/// DictType 字典服务 (Day 10+ P2.2)
/// 用途: 单字段字典 (Type, 5 固定值: oil/fuel/air/cabin/others)
/// </summary>
public class TypeDictService : BaseDictService<DictType>
{
    public TypeDictService(ProductDbContext db, ILogger<TypeDictService> logger)
        : base(db, logger, tableName: "dict_type", maxLength: 50) { }

    protected override string ValueProperty => "Type";
    protected override string SortOrderProperty => "SortOrder";
    protected override string DeletedAtProperty => "DeletedAt";
    protected override DbSet<DictType> Set(ProductDbContext ctx) => ctx.DictTypes;

    protected override string GetValue(DictType item) => item.Type;
    protected override void SetValue(DictType item, string value) => item.Type = value;
    protected override int GetSortOrder(DictType item) => item.SortOrder;
    protected override void SetSortOrder(DictType item, int sortOrder) => item.SortOrder = sortOrder;
    protected override DateTime? GetDeletedAt(DictType item) => item.DeletedAt;
    protected override void SetDeletedAt(DictType item, DateTime? deletedAt) => item.DeletedAt = deletedAt;
    protected override long GetId(DictType item) => item.Id;

    // 业务: xrefCount 实时聚合 products.type
    public override async Task<long> GetXrefCountAsync(string value, CancellationToken ct = default)
        => await _db.Products.AsNoTracking()
            .CountAsync(p => p.Type == value, ct);

    public async Task<List<TypeItem>> ListTypesAsync(
        string? q, bool includeDeleted, int? limit, CancellationToken ct = default)
    {
        var rows = await ListAsync(q, includeDeleted, limit, ct);
        return rows.Select(b => new TypeItem(
            b.Id, b.Type, b.SortOrder,
            b.CreatedAt, b.UpdatedAt, b.DeletedAt, 0)).ToList();
    }

    public async Task<List<TypeTypeaheadItem>> TypeaheadTypesAsync(
        string? q, int? limit, CancellationToken ct = default)
    {
        var rows = await TypeaheadAsync(q, limit ?? 20, ct);
        return rows.Select(b => new TypeTypeaheadItem(b.Id, b.Type)).ToList();
    }

    public async Task<TypeItem> CreateTypeAsync(string v, int? sortOrder, CancellationToken ct = default)
    {
        var b = await CreateAsync(v, sortOrder, ct);
        return new TypeItem(b.Id, b.Type, b.SortOrder,
            b.CreatedAt, b.UpdatedAt, b.DeletedAt, 0);
    }

    public async Task<TypeItem> UpdateTypeAsync(
        long id, string? v, int? sortOrder, CancellationToken ct = default)
    {
        var b = await UpdateAsync(id, v, sortOrder, ct);
        var cnt = await GetXrefCountAsync(b.Type, ct);
        return new TypeItem(b.Id, b.Type, b.SortOrder,
            b.CreatedAt, b.UpdatedAt, b.DeletedAt, cnt);
    }

    public Task DeleteTypeAsync(long id, CancellationToken ct = default) => DeleteAsync(id, ct);

    public async Task<TypeItem> RestoreTypeAsync(long id, CancellationToken ct = default)
    {
        var b = await RestoreAsync(id, ct);
        var cnt = await GetXrefCountAsync(b.Type, ct);
        return new TypeItem(b.Id, b.Type, b.SortOrder,
            b.CreatedAt, b.UpdatedAt, b.DeletedAt, cnt);
    }

    public Task ReorderTypesAsync(List<TypeReorderItem> items, CancellationToken ct = default)
        => ReorderAsync(items.Select(i => (i.Id, i.SortOrder)).ToList(), ct);

    // -------------------- 分类依据可观测 (迁移 059) --------------------

    /// <summary>
    /// 产品族 × 分类依据 的计数。
    /// 用途: 一眼看出分类里有多少靠名称表精确命中、多少靠前缀推断、多少完全无信息。
    /// 实现: 用 jsonb_agg 聚合成单列文本再反序列化 —— SqlQueryRaw 只能映射标量,
    ///       多列结果走标量会踩列名约定, 这样最省事且不引入新的 ADO.NET 连接管理。
    /// </summary>
    public async Task<List<FamilySummaryRow>> GetFamilySummaryAsync(CancellationToken ct = default)
    {
        var json = await _db.Database
            .SqlQueryRaw<string>(
                """
                SELECT coalesce(jsonb_agg(jsonb_build_object(
                           'Family', family, 'Source', source, 'Products', products)
                           ORDER BY family, source), '[]'::jsonb)::text AS "Value"
                  FROM catalog.product_family_summary
                """)
            .ToListAsync(ct);

        return JsonSerializer.Deserialize<List<FamilySummaryRow>>(json.FirstOrDefault() ?? "[]")
               ?? new List<FamilySummaryRow>();
    }

    /// <summary>
    /// 待裁决队列: 名称无品类信息且无前缀共识的产品。
    /// 这些多为竞品自有编号被当成产品建档 (无规格、无机型适配、名称是竞品通用叫法),
    /// 不做强行归类, 交由业务决定是否保留/合并/补录。
    /// </summary>
    public async Task<List<UnclassifiedRow>> ListUnclassifiedAsync(int limit, CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 500);
        var json = await _db.Database
            .SqlQueryRaw<string>(
                """
                SELECT coalesce(jsonb_agg(jsonb_build_object(
                           'Id', id, 'OemNo', oem_no, 'ProductName', product_name,
                           'XrefRows', xref_rows, 'BrandCount', brand_count,
                           'AppRows', app_rows, 'SpecMissing', spec_missing)
                           ORDER BY oem_no), '[]'::jsonb)::text AS "Value"
                  FROM (SELECT * FROM catalog.unclassified_products LIMIT {0}) u
                """, limit)
            .ToListAsync(ct);

        return JsonSerializer.Deserialize<List<UnclassifiedRow>>(json.FirstOrDefault() ?? "[]")
               ?? new List<UnclassifiedRow>();
    }
}

public record TypeItem(
    long Id, string Type, int SortOrder,
    DateTime CreatedAt, DateTime UpdatedAt, DateTime? DeletedAt, long XrefCount);
public record TypeTypeaheadItem(long Id, string Type);
public record TypeReorderItem(long Id, int SortOrder);
public record TypeReorderRequest(List<TypeReorderItem> Items);
public record TypeCreateRequest(string Type, int? SortOrder);
public record TypeUpdateRequest(string? Type, int? SortOrder);

/// <summary>产品族 × 分类依据 的一行。</summary>
public record FamilySummaryRow(string Family, string Source, long Products);

/// <summary>待裁决产品。</summary>
public record UnclassifiedRow(
    long Id, string OemNo, string? ProductName,
    int XrefRows, int BrandCount, int AppRows, bool SpecMissing);
