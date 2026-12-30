using SakuraFilter.Api.Endpoints;

namespace SakuraFilter.Api.Extensions;

/// <summary>
/// 统一端点映射扩展。按模块调用各 Endpoints 类的 Map 方法。
/// </summary>
public static class EndpointRouteBuilderExtensions
{
    public static IEndpointRouteBuilder MapSakuraFilterEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapCommonEndpoints();
        app.MapProductEndpoints();
        app.MapAdminProductEndpoints();
        app.MapAdminMeiliEndpoints();  // ADR #71: legacy ETL 下线后仅保留 Meili 重建
        app.MapAdminAppsEndpoints();  // 孤儿机型管理（自 legacy AdminEtlEndpoints 迁出）
        app.MapAdminOemImportEndpoints();  // 正式 OEM 目录导入 (staging -> clean -> catalog)
        app.MapAdminTypeaheadEndpoints();  // 2026-08-20: typeahead 字典表重建 (ETL 后刷新)
        app.MapAdminAlertEndpoints();  // P2-1
        app.MapAdminXrefReorderEndpoints();  // V2 Task 2.1: OEM 3 排序管理
        app.MapAdminBackupEndpoints();  // V3(2026-08-25) 用户反馈: 运维中心缺备份入口
        app.MapAdminMachineBatchBindEndpoints();  // Task 2: 批量绑定 MR.1 到机型
        app.MapDeadLetterEndpoints();
        app.MapDictionaryEndpoints();
        app.MapStorageEndpoints();  // 🔧 fix: 图片代理端点 (MinIO 容器内不可直连 → 裂图)
        app.MapStorageConfigEndpoints();  // 🔧 fix: 存储配置 (运维中心: 查看/保存/连通测试)
        app.MapAdminMachineTreeEndpoints();  // Task 1: 机型三级树查询
        app.MapAdminOemMappingEndpoints();  // OEM NO 1 到 MR.1 审核队列
        app.MapAdminOemCatalogEndpoints();  // OEM NO 1 锚点目录核验
        app.MapPublicOemCatalogEndpoints();  // 前台搜索读取正式 OEM NO 1 目录
        app.MapSiteContentEndpoints();  // 站点内容维护 (about/contact/news/站点名/logo)
        app.MapPublicTypeaheadEndpoints();
        // V2 Task 4.3: sitemap.xml 端点
        app.MapSitemapEndpoints();
        // P3.2 (Task 10): MVC 控制器路由 (PublicSearchController 等)
        app.MapControllers();
        return app;
    }
}
