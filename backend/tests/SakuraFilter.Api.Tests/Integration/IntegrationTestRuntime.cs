using System.Runtime.CompilerServices;

namespace SakuraFilter.Api.Tests.Integration;

internal static class IntegrationTestRuntime
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        // WHY 测试直连 DbContext，不经过 API 启动入口；必须在程序集任何测试首次触碰 Npgsql 前
        //   启用与生产 API 一致的时间戳兼容行为，兼容历史 timestamp 与新 timestamptz 列。
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);
    }
}
