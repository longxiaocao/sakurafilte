namespace SakuraFilter.Core.DTOs;

/// <summary>V2(2026-08-24): 图片尺寸标注开关请求 (详情页主图叠加长宽高标注线)</summary>
public record SetDimensionRequest(bool ShowDimension);

/// <summary>
/// 产品表单 DTO (Day 8.1)
/// 用途: 后台产品录入表单 (规格 新思路.xlsx - 后台新增产品格式 7 个分区)
/// 设计:
///   - 单个 DTO 对应整个产品 (7 分区全在一个对象), 一次 POST 完成
///   - xref 和 machine_application 用嵌套 List, 一次提交
///   - 所有字段 nullable, 允许部分填写
/// </summary>
public record ProductFormDto
{
    // ============ 分区 1: 主信息 ============
    // OEM NO 1 是当前产品锚点，MR.1 暂不参与身份生成。
    // Oem2 保留为第二 OEM 号；为兼容旧客户端，未提交 OemNo1 时暂回退使用 Oem2。
    public string? OemNo1 { get; init; }
    public string Oem2 { get; init; } = "";
    public string? ProductName1 { get; init; }
    public string? ProductName2 { get; init; }
    public string? Type { get; init; }
    public string? Mr1 { get; init; }
    public bool IsPublished { get; init; } = true;
    public string? Remark { get; init; }

    // E2E BD.3 修复 v2: 乐观锁并发令牌 (uint, 来自 GET /api/admin/products/{id} 的 RowVersion 字段)
    //   WHY: 跨请求乐观锁必须由前端带回 GET 时的 RowVersion (xmin), 否则每次 PUT 重新加载实体,
    //        xmin 总是最新的, 永远不会冲突 (无法检测"先读后写"并发丢失更新)
    //   安全性: 内部管理系统, 管理员无动机篡改; 即便篡改也只是跳过乐观锁, 不会破坏数据
    public uint? RowVersion { get; init; }

    // ============ 分区 3: 尺寸 (mm) ============
    public decimal? D1Mm { get; init; }
    public decimal? D2Mm { get; init; }
    public decimal? D3Mm { get; init; }
    public decimal? D4Mm { get; init; }
    public decimal? H1Mm { get; init; }
    public decimal? H2Mm { get; init; }
    public decimal? H3Mm { get; init; }
    public decimal? H4Mm { get; init; }
    public string? D7Thread { get; init; }
    public string? D8Thread { get; init; }
    public int? NoCheckValves { get; init; }
    public int? NoBypassValves { get; init; }
    public string? NoCheckValvesRaw { get; init; }
    public string? NoBypassValvesRaw { get; init; }

    // ============ 分区 5: 技术参数 ============
    public string? Media { get; init; }
    public string? MediaModel { get; init; }
    public decimal? BypassValveLr { get; init; }
    public decimal? BypassValveHr { get; init; }
    public string? Efficiency1 { get; init; }
    public string? Efficiency2 { get; init; }
    public decimal? BypassPressure { get; init; }  // NUMERIC 列, 用 decimal 而非 string
    public decimal? CollapsePressureBar { get; init; }
    public string? BypassValveLrRaw { get; init; }
    public string? BypassValveHrRaw { get; init; }
    public string? BypassPressureRaw { get; init; }
    public string? CollapsePressureBarRaw { get; init; }
    public string? SealingMaterial { get; init; }
    public string? TempRange { get; init; }

    // ============ 分区 6: 包装 ============
    public int? QtyPerCarton { get; init; }
    public decimal? WeightKgs { get; init; }
    public decimal? CartonLengthMm { get; init; }
    public decimal? CartonWidthMm { get; init; }
    public decimal? CartonHeightMm { get; init; }
    public int? MasterBoxQty { get; init; }
    public decimal? MasterBoxWeightKgs { get; init; }
    public decimal? MasterBoxLengthMm { get; init; }
    public decimal? MasterBoxWidthMm { get; init; }
    public decimal? MasterBoxHeightMm { get; init; }

    // ============ 分区 2: 交叉引用 (xref, 5-20 条/产品) ============
    public List<XrefInput> CrossReferences { get; init; } = new();

    // ============ 分区 7: 机型适配 (1-30 条/产品) ============
    public List<MachineAppInput> MachineApplications { get; init; } = new();
}

/// <summary>交叉引用输入项 (V2: 分区 2,加 Oem2/SortOrder/MachineType/IsPublished)
/// D3-21 修复: 加 Id + RowVersion 字段, 支持 xref 级 xmin 乐观锁 (增量更新而非全量替换)</summary>
public record XrefInput(
    string? ProductName1,
    string? OemBrand,
    string? OemNo3,
    string? Oem2,           // V2: OEM 2 全量收纳
    int SortOrder,          // V2: OEM 3 排序(默认 0)
    string? MachineType,    // V2: 机型类型(agriculture/commercial/construction/industrial/others)
    bool IsPublished,       // V2: 是否发布
    long? Id = null,        // D3-21: 已有 xref 的 Id (新增项为 null)
    uint? RowVersion = null // D3-21: 已有 xref 的 RowVersion (xmin, 来自 GET /api/admin/products/{id}, 用于乐观锁)
);

/// <summary>机型适配输入项 (Day 8.1: 分区 7 全部字段)</summary>
public record MachineAppInput(
    string? MachineBrand,
    string? MachineModel,
    string? ModelName,
    string? EngineBrand,
    string? EngineType,
    string? EngineEnergy,
    DateTime? ProductionDateStart,
    DateTime? ProductionDateEnd,
    string? Power,
    string? SerialNumberFrom,
    string? SerialNumberTo,
    string? CarBodyType,
    string? Series,
    string? Co2EmissionStandard,
    string? TransmissionType,
    string? EngineDisplacement,
    int? NumberOfCylinders,
    string? Gvwr,
    string? Tonnage,
    string? GeographicArea,
    string? ChassisType,
    string? EngineModel,
    string? CabinType,
    string? Capacity,
    string? EngineSerialNumber
);

/// <summary>产品图片信息 (V2: 加 oem_no_3/image_role)
/// Day 11 Phase 1 BUG FIX D: 字段名对齐前端 (Url→ImageUrl, FileSize→SizeBytes)
/// </summary>
public record ProductImageInfo(
    long Id,
    long ProductId,
    short Slot,
    string ImageKey,
    string ImageUrl,        // 预签名 URL (与前端 types.ts 对齐)
    long? SizeBytes,        // 文件大小字节 (与前端 types.ts 对齐)
    string? ContentType,
    int? Width,
    int? Height,
    bool IsPrimary,
    DateTime UploadedAt,
    string? UploadedBy,
    string? OemNo3,         // V2: 主图关联的 OEM 3
    string? ImageRole,       // V2: "primary" / "detail"
    bool ShowDimension       // V2(2026-08-24): 是否在主图上叠加尺寸标注线
);

/// <summary>产品列表查询响应 (Day 8.1: 后台产品列表分页)</summary>
public record ProductListItem(
    long Id,
    string OemNoDisplay,
    string? Oem2,
    string? Mr1,
    string? ProductName1,
    string? ProductName2,
    string Type,
    bool IsPublished,
    bool IsDiscontinued,
    string? ImageKey,
    string? ImageUrl,   // 主图预签名 URL
    DateTime UpdatedAt,
    decimal? D1Mm, decimal? D2Mm, decimal? D3Mm, decimal? D4Mm,
    decimal? H1Mm, decimal? H2Mm, decimal? H3Mm, decimal? H4Mm
)
{
    /// <summary>产品关联 OEM 摘要；主列表保持一产品一行。</summary>
    public string? OemBrand { get; init; }
    public string? OemNo3 { get; init; }
    public string? Media { get; init; }
    public string? MediaModel { get; init; }
}

/// <summary>产品详情响应 (Day 8.1: 后台编辑表单用, 含 xref + apps + images)</summary>
public record ProductDetailDto(
    long Id,
    string OemNoDisplay,
    string? Oem2,
    string? Mr1,
    string? ProductName1,
    string? ProductName2,
    string Type,
    bool IsPublished,
    string? Remark,
    // E2E BD.3 修复 v2: 暴露 RowVersion (xmin) 给前端, PUT 时带回实现跨请求乐观锁
    uint RowVersion,
    decimal? D1Mm, decimal? D2Mm, decimal? D3Mm, decimal? D4Mm,
    decimal? H1Mm, decimal? H2Mm, decimal? H3Mm, decimal? H4Mm,
    string? D7Thread, string? D8Thread,
    int? NoCheckValves, int? NoBypassValves,
    string? NoCheckValvesRaw, string? NoBypassValvesRaw,
    string? Media, string? MediaModel,
    decimal? BypassValveLr, decimal? BypassValveHr,
    string? Efficiency1, string? Efficiency2, decimal? BypassPressure,
    decimal? CollapsePressureBar,
    string? BypassValveLrRaw, string? BypassValveHrRaw,
    string? BypassPressureRaw, string? CollapsePressureBarRaw,
    string? SealingMaterial, string? TempRange,
    int? QtyPerCarton, decimal? WeightKgs,
    decimal? CartonLengthMm, decimal? CartonWidthMm, decimal? CartonHeightMm,
    int? MasterBoxQty, decimal? MasterBoxWeightKgs,
    decimal? MasterBoxLengthMm, decimal? MasterBoxWidthMm, decimal? MasterBoxHeightMm,
    decimal? VolumePerCartonM3,
    bool IsDiscontinued,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    List<XrefInfo> CrossReferences,
    List<MachineAppInfo> MachineApplications,
    List<ProductImageInfo> Images
)
{
    public int MachineApplicationCount { get; init; }
}

/// <summary>
/// 客户端公开产品详情契约。
/// MR1、发布状态、并发令牌与审计时间仅供内部管理，不能通过公开接口或 SSR 数据岛输出。
/// </summary>
public record PublicProductDetailDto(
    long Id,
    string OemNoDisplay,
    string? Oem2,
    string? ProductName1,
    string? ProductName2,
    string Type,
    string? Remark,
    decimal? D1Mm, decimal? D2Mm, decimal? D3Mm, decimal? D4Mm,
    decimal? H1Mm, decimal? H2Mm, decimal? H3Mm, decimal? H4Mm,
    string? D7Thread, string? D8Thread,
    int? NoCheckValves, int? NoBypassValves,
    string? NoCheckValvesRaw, string? NoBypassValvesRaw,
    string? Media, string? MediaModel,
    decimal? BypassValveLr, decimal? BypassValveHr,
    string? Efficiency1, string? Efficiency2, decimal? BypassPressure,
    decimal? CollapsePressureBar,
    string? BypassValveLrRaw, string? BypassValveHrRaw,
    string? BypassPressureRaw, string? CollapsePressureBarRaw,
    string? SealingMaterial, string? TempRange,
    int? QtyPerCarton, decimal? WeightKgs,
    decimal? CartonLengthMm, decimal? CartonWidthMm, decimal? CartonHeightMm,
    decimal? VolumePerCartonM3,
    List<PublicXrefInfo> CrossReferences,
    List<MachineAppInfo> MachineApplications,
    List<PublicProductImageInfo> Images)
{
    public int MachineApplicationCount { get; init; }

    public static PublicProductDetailDto From(ProductDetailDto source)
    {
        // 公开主编号统一取首个已发布 OEM3；主表 OemNoDisplay 仅保留作无交叉引用时的兼容回退。
        var publicOem3 = source.CrossReferences.FirstOrDefault(x => x.IsPublished && !string.IsNullOrWhiteSpace(x.OemNo3))?.OemNo3
            ?? source.CrossReferences.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.OemNo3))?.OemNo3
            ?? source.OemNoDisplay;

        return new(
        source.Id, publicOem3, source.Oem2,
        source.ProductName1, source.ProductName2, source.Type, source.Remark,
        source.D1Mm, source.D2Mm, source.D3Mm, source.D4Mm,
        source.H1Mm, source.H2Mm, source.H3Mm, source.H4Mm,
        source.D7Thread, source.D8Thread,
        source.NoCheckValves, source.NoBypassValves,
        source.NoCheckValvesRaw, source.NoBypassValvesRaw,
        source.Media, source.MediaModel,
        source.BypassValveLr, source.BypassValveHr,
        source.Efficiency1, source.Efficiency2, source.BypassPressure,
        source.CollapsePressureBar,
        source.BypassValveLrRaw, source.BypassValveHrRaw,
        source.BypassPressureRaw, source.CollapsePressureBarRaw,
        source.SealingMaterial, source.TempRange,
        source.QtyPerCarton, source.WeightKgs,
        source.CartonLengthMm, source.CartonWidthMm, source.CartonHeightMm,
        source.VolumePerCartonM3,
        source.CrossReferences
            .Where(x => x.IsPublished)
            .Select(x => new PublicXrefInfo(x.ProductName1, x.OemBrand, x.OemNo3, x.Oem2, x.MachineType))
            .ToList(),
        source.MachineApplications,
        source.Images.Select(x => new PublicProductImageInfo(
            x.Slot, x.ImageKey, x.ImageUrl, x.IsPrimary, x.OemNo3, x.ImageRole, x.ShowDimension)).ToList())
        { MachineApplicationCount = source.MachineApplicationCount };
    }
}

/// <summary>公开机型适配分页结果；Total 是产品完整适配行数。</summary>
public record PublicMachineApplicationsPageDto(int Page, int PageSize, int Total, List<MachineAppInfo> Items);

/// <summary>客户可见的 OEM3 交叉引用，不包含后台排序、状态和并发字段。</summary>
public record PublicXrefInfo(
    string? ProductName1,
    string? OemBrand,
    string? OemNo3,
    string? Oem2,
    string? MachineType);

/// <summary>客户可见的产品图片信息，不包含产品外键和上传审计字段。</summary>
public record PublicProductImageInfo(
    short Slot,
    string ImageKey,
    string ImageUrl,
    bool IsPrimary,
    string? OemNo3,
    string? ImageRole,
    bool ShowDimension);

public record XrefInfo(long Id, string? ProductName1, string? OemBrand, string? OemNo3, string? Oem2, int SortOrder, string? MachineType, bool IsPublished, uint RowVersion);

public record MachineAppInfo(
    long Id,
    string? MachineBrand, string? MachineModel, string? ModelName,
    string? EngineBrand, string? EngineType, string? EngineEnergy,
    DateTime? ProductionDateStart, DateTime? ProductionDateEnd,
    string? Power,
    string? SerialNumberFrom, string? SerialNumberTo,
    string? CarBodyType, string? Series,
    string? Co2EmissionStandard, string? TransmissionType,
    string? EngineDisplacement, int? NumberOfCylinders,
    string? Gvwr, string? Tonnage, string? GeographicArea,
    string? ChassisType, string? EngineModel,
    string? CabinType, string? Capacity, string? EngineSerialNumber
);
