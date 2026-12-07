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
    /// 待裁决队列: 三级派生后仍无类型证据的产品。
    /// WHY 带 unclassified_reason / source_row (迁移 060): 这 38 条既不是"竞品编号混入"
    ///   也不是分类算法缺陷 —— 三份源文件里这批号的名称只有 "Filter"/"Complete Filter"、
    ///   无规格、无机型适配, 语料里根本没有可推出品类的证据。既然如此, 它的价值就不在
    ///   "归到某个族", 而在"告诉补录方缺什么、去源表第几行补"。
    ///   source_row 直接取自 xref 的 source_row_nos, 业务方打开 OEM NUMBER0827.xlsx
    ///   即可定位 (实测 72/72 行号精确命中)。
    /// </summary>
    public async Task<List<UnclassifiedRow>> ListUnclassifiedAsync(int limit, CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, 500);
        var json = await _db.Database
            .SqlQueryRaw<string>(
                """
                SELECT coalesce(jsonb_agg(jsonb_build_object(
                           'Id', id, 'OemNo', oem_no, 'ProductName', product_name,
                           'UnclassifiedReason', unclassified_reason, 'Brands', brands,
                           'XrefRows', xref_rows, 'BrandCount', brand_count,
                           'AppRows', app_rows, 'SpecMissing', spec_missing,
                           'SourceRow', source_row)
                           ORDER BY oem_no), '[]'::jsonb)::text AS "Value"
                  FROM (SELECT * FROM catalog.unclassified_products LIMIT {0}) u
                """, limit)
            .ToListAsync(ct);

        return JsonSerializer.Deserialize<List<UnclassifiedRow>>(json.FirstOrDefault() ?? "[]")
               ?? new List<UnclassifiedRow>();
    }

    /// <summary>
    /// 待裁决缺口的诊断分布 (按原因汇总)。
    /// 用途: 后台不必逐条看表就知道"要补 32 条具体品类 + 6 条整条名称"。
    /// </summary>
    public async Task<List<UnclassifiedSummaryRow>> GetUnclassifiedSummaryAsync(CancellationToken ct = default)
    {
        var json = await _db.Database
            .SqlQueryRaw<string>(
                """
                SELECT coalesce(jsonb_agg(jsonb_build_object(
                           'Reason', reason, 'Products', products, 'WithSpec', with_spec,
                           'WithApp', with_app, 'WithMultiXref', with_multi_xref)
                           ORDER BY products DESC, reason), '[]'::jsonb)::text AS "Value"
                  FROM catalog.unclassified_summary
                """)
            .ToListAsync(ct);

        return JsonSerializer.Deserialize<List<UnclassifiedSummaryRow>>(json.FirstOrDefault() ?? "[]")
               ?? new List<UnclassifiedSummaryRow>();
    }

    /// <summary>
    /// 重跑产品族派生 (迁移 061)。
    /// WHY 需要显式入口: 派生函数此前只在迁移里被调用过, 补录名称/后台改名之后没有任何
    ///   触发点 —— 待裁决队列只能靠下一次发版收敛。该入口把它变成一次点击。
    /// 返回实际变更的产品数, 便于后台提示"本次归类了多少条"。
    /// </summary>
    public async Task<long> RefreshProductFamiliesAsync(CancellationToken ct = default)
    {
        var rows = await _db.Database
            .SqlQueryRaw<long>("SELECT catalog.refresh_product_families() AS \"Value\"")
            .ToListAsync(ct);

        return rows.FirstOrDefault();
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

/// <summary>
/// 待裁决产品。
/// UnclassifiedReason: name_missing(三源皆无名称) / name_generic(名称不含品类词)。
/// SourceRow: 该号在 OEM NUMBER0827.xlsx 中的行号, 供补录方直接定位。
/// </summary>
public record UnclassifiedRow(
    long Id, string OemNo, string? ProductName, string? UnclassifiedReason, string? Brands,
    int XrefRows, int BrandCount, int AppRows, bool SpecMissing, int? SourceRow);

/// <summary>待裁决缺口按原因汇总的一行。</summary>
public record UnclassifiedSummaryRow(
    string Reason, long Products, long WithSpec, long WithApp, long WithMultiXref);
