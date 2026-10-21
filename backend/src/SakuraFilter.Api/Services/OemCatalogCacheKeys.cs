namespace SakuraFilter.Api.Services;

/// <summary>
/// 正式 OEM 目录 (catalog schema) 缓存键与可见性版本号
/// WHY 集中定义: 机型启停需要同时失效机型树、公开机型目录与 typeahead 缓存,
///   分散在各服务里容易漏清 (停用后前端仍能选到停用机型)。
/// </summary>
public static class OemCatalogCacheKeys
{
    /// <summary>公开机型树 (仅启用项)</summary>
    public const string MachineTree = "machine_tree";

    /// <summary>后台机型树 (含停用项)</summary>
    public const string MachineTreeAll = "machine_tree:include_disabled";

    /// <summary>公开机型目录 DTO (30 分钟缓存)</summary>
    public const string PublicMachineCatalog = "machine-catalog-dto";

    private static int _visibilityGeneration;

    /// <summary>
    /// 可见性版本号: 品牌/机型启停后自增, 拼接进 typeahead 缓存键,
    /// 使旧缓存立即失效而不必遍历删除。
    /// </summary>
    public static int VisibilityGeneration => Volatile.Read(ref _visibilityGeneration);

    public static void BumpVisibility() => Interlocked.Increment(ref _visibilityGeneration);
}
