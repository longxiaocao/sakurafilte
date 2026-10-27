using SakuraFilter.Core.DTOs;
using System.Text.Json.Serialization;

namespace SakuraFilter.Search;

/// <summary>
/// 搜索提供者抽象 (Strategy Pattern)
/// - MeiliSearchProvider: 主,支持 typo 容错 + facet
/// - PostgresSearchProvider: 兜底,ILike + 范围 (无 typo 容错)
/// - ResilientSearchProvider: 包装,Polly 熔断,主失败自动切兜底
///
/// V2 改造 (Task 0.4):
/// - 索引文档内部主键使用数据库 Product.Id；MR.1 保持业务可空字段
/// - ProductIndexDoc record 重写为 Mr1IndexDoc 嵌套结构 (oem_list + machine_list 数组)
/// - DeleteAsync 接收 Meilisearch 文档 id（Product.Id 的字符串形式）
/// - 新增扁平化冗余字段 (OemListPublishedBrands/OemBrandsStr 等) 修复 S3-7/S3-8/S3-21
/// </summary>
public interface ISearchProvider
{
    /// <summary>提供者名 (用于日志和 health check)</summary>
    string Name { get; }

    /// <summary>健康检查 (用于 Resilient 包装判断主备切换)</summary>
    Task<bool> HealthCheckAsync(CancellationToken ct = default);

    /// <summary>搜索 (主入口)</summary>
    Task<SearchResult> SearchAsync(SearchRequest req, CancellationToken ct = default);

    /// <summary>
    /// 批量索引 (ETL 调用,失败抛异常由 caller 决定是否重试)
    /// V2: 文档类型从 ProductIndexDoc 改为 Mr1IndexDoc (嵌套结构)
    /// </summary>
    Task IndexAsync(IEnumerable<Mr1IndexDoc> docs, CancellationToken ct = default);

    /// <summary>
    /// 按 Meilisearch 文档 id 删除 (文档 id 为 Product.Id 的字符串形式)
    /// WHY: MR.1 允许为空，不能再把 MR.1 当作索引主键；保留字符串签名兼容现有 provider。
    /// </summary>
    Task DeleteAsync(IEnumerable<string> productIds, CancellationToken ct = default);
}

/// <summary>
/// V2 索引文档 (Meili/PG 共用,主键 mr_1)
/// 嵌套结构: oem_list + machine_list 数组,支持 Brand 优先级排序和 OEM 3 定位
///
/// 扁平化冗余字段 (修复 S3-7/S3-8/S3-21):
/// - OemListPublishedBrands: 仅含上架 OEM 3 的 brand 去重列表 (修复 S3-7 数组 AND filter 语义)
/// - OemListPublishedNo3s: 仅含上架 OEM 3 的 oem_no_3 去重列表
/// - OemBrandsStr: 所有 OEM brand 空格拼接 (扁平化高亮,修复 S3-21 嵌套数组 _formatted 高亮不完整)
/// - OemNo3sStr: 所有 OEM 3 空格拼接
/// - BrandSortOrderMin: 未软删除 brand 的 sort_order MIN (修复 S3-8 软删除 brand 不参与排序)
/// - OemListSortOrderMin: 上架 OEM 3 的 sort_order MIN (修复 S4-16 Meilisearch 数组排序取首元素非 MIN)
/// </summary>
public record Mr1IndexDoc(
    // ===== 主键 + 顶层字段 =====
    [property: JsonPropertyName("id")] long ProductId,
    // OEM NO 1 是业务锚点；MR.1 尚未编码时仍必须可检索。
    [property: JsonPropertyName("oem_no_1")] string? OemNo1,
    [property: JsonPropertyName("mr_1")] string? Mr1,
    [property: JsonPropertyName("product_name_1")] string? ProductName1,
    [property: JsonPropertyName("product_name_2")] string? ProductName2,
    [property: JsonPropertyName("oem_2")] string? Oem2,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("remark")] string? Remark,
    [property: JsonPropertyName("media")] string? Media,

    // ===== 尺寸字段 (filterable) =====
    [property: JsonPropertyName("d1_mm")] decimal? D1Mm,
    [property: JsonPropertyName("d2_mm")] decimal? D2Mm,
    [property: JsonPropertyName("d3_mm")] decimal? D3Mm,
    [property: JsonPropertyName("d4_mm")] decimal? D4Mm,
    [property: JsonPropertyName("h1_mm")] decimal? H1Mm,
    [property: JsonPropertyName("h2_mm")] decimal? H2Mm,
    [property: JsonPropertyName("h3_mm")] decimal? H3Mm,
    [property: JsonPropertyName("h4_mm")] decimal? H4Mm,

    // v24 修复: 螺纹规格 (filterable, 文本精确匹配)
    [property: JsonPropertyName("d7_thread")] string? D7Thread,
    [property: JsonPropertyName("d8_thread")] string? D8Thread,

    // ===== 状态字段 (filterable) =====
    [property: JsonPropertyName("is_published")] bool IsPublished,                        // 顶层 MR.1 上架
    [property: JsonPropertyName("is_discontinued")] bool IsDiscontinued,                     // 顶层 MR.1 下架

    // ===== 标量冗余字段 (取代原嵌套数组 oem_list/machine_list) =====
    // WHY(① P0 缩索引): 原 oem_list/machine_list 嵌套数组随 OEM 交叉引用数膨胀, 是 Meili products 索引 27GB 的主因。
    //   现移出索引体, 检索响应中的 oem_list/machine_list 由 MeiliSearchProvider 检索后从 PG 按 mr_1 回填 (EnrichFromPgAsync)。
    //   保留以下标量以支持过滤/排序/检索: oem_list_published_brands(品牌过滤) / machine_categories(机型分类过滤) /
    //   machine_brands_str、machine_models_str、engine_brands_str (机型/发动机全文检索)。
    [property: JsonPropertyName("machine_categories")] List<string> MachineCategories,       // 机型分类去重列表 (取代 machine_list.machine_category 过滤)
    [property: JsonPropertyName("machine_brands_str")] string MachineBrandsStr,               // 机型 brand 空格分隔 (取代 machine_list.machine_brand 全文检索)
    [property: JsonPropertyName("machine_models_str")] string MachineModelsStr,               // 机型 model 空格分隔 (保持原 machine_list.machine_model 搜索能力)
    [property: JsonPropertyName("engine_brands_str")] string EngineBrandsStr,                 // 发动机品牌空格分隔 (保持原 machine_list.engine_brand 搜索能力)

    // ===== 扁平化冗余字段 (修复 S3-7/S3-8/S3-21/S4-16) =====
    [property: JsonPropertyName("oem_list_published_brands")] List<string> OemListPublishedBrands,     // 仅上架 OEM 3 的 brand 去重列表
    [property: JsonPropertyName("oem_list_published_no3s")] List<string> OemListPublishedNo3s,       // 仅上架 OEM 3 的 oem_no_3 去重列表
    [property: JsonPropertyName("oem_brands_str")] string OemBrandsStr,                     // "BOSCH MANN NTN" 空格拼接 (S4-13: 分隔符改空格)
    [property: JsonPropertyName("oem_no3s_str")] string OemNo3sStr,                       // "F000000001 F000000002" 空格拼接
    [property: JsonPropertyName("brand_sort_order_min")] int? BrandSortOrderMin,                  // 未软删除 brand 的 sort_order MIN (S4-25: 改 long? NULL)
    [property: JsonPropertyName("oem_list_sort_order_min")] int? OemListSortOrderMin,                // 上架 OEM 3 的 sort_order MIN

    // ===== 图片字段 (P2-3) =====
    [property: JsonPropertyName("image_primary_keys")] List<string> ImagePrimaryKeys,   // 主图 key 列表 (按 OEM 3 命名, image_role='primary' AND oem_no_3 IS NOT NULL)
    [property: JsonPropertyName("image_detail_keys")] List<string> ImageDetailKeys,     // 详情图 key 列表 (按 MR.1 命名, image_role='detail')

    // ===== 时间戳 =====
    [property: JsonPropertyName("updated_at_unix")] long UpdatedAtUnix
);

/// <summary>
/// OEM 3 列表项 (嵌套数组元素)
/// WHY 保留软删除 brand 的 OEM 3 (S4-11): D21 决策"cross_references.oem_brand 不加外键,字典软删除后历史数据保留"
/// </summary>
public record OemListItem(
    [property: JsonPropertyName("oem_brand")] string? OemBrand,
    [property: JsonPropertyName("oem_no_3")] string? OemNo3,
    [property: JsonPropertyName("oem_2")] string? Oem2,
    [property: JsonPropertyName("sort_order")] int SortOrder,
    [property: JsonPropertyName("machine_type")] string? MachineType,
    [property: JsonPropertyName("is_published")] bool IsPublished,
    [property: JsonPropertyName("brand_sort_order")] int? BrandSortOrder                     // 软删除 brand 时为 null (S4-11: CASE WHEN 语义)
);

/// <summary>
/// 机型列表项 (嵌套数组元素)
/// </summary>
public record MachineListItem(
    [property: JsonPropertyName("machine_brand")] string? MachineBrand,
    [property: JsonPropertyName("machine_model")] string? MachineModel,
    [property: JsonPropertyName("machine_category")] string? MachineCategory,
    [property: JsonPropertyName("engine_brand")] string? EngineBrand       // S3 修复: 支持按发动机品牌搜索
);
