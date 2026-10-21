using FluentAssertions;
using Xunit;

namespace SakuraFilter.Api.Tests;

/// <summary>
/// 阶段 4 契约测试: OEM 机型启停的迁移与端点权限
///
/// 覆盖 (计划阶段 4 第 1/2/5 条):
///   - 迁移 047 存在可逆的启停字段与索引
///   - ETL 批次刷新继承停用状态 (否则重新导入后停用丢失)
///   - 启停端点要求 Operator 权限, 且重复启停幂等 (服务层集成测试覆盖)
/// </summary>
public class OemMachineVisibilityContractTests
{
    private static string FindFile(params string[] relativeParts)
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            var candidate = Path.Combine(new[] { current.FullName }.Concat(relativeParts).ToArray());
            if (File.Exists(candidate)) return candidate;
            current = current.Parent;
        }
        throw new FileNotFoundException($"未找到文件: {Path.Combine(relativeParts)}");
    }

    // 覆盖: 迁移新增可逆启停字段, 不改动/删除历史记录
    [Fact]
    public void Migration_AddsReversibleEnableColumnsAndIndex()
    {
        var sql = File.ReadAllText(FindFile("backend", "migrations", "047_oem_machine_enabled.sql"));

        sql.Should().Contain("ADD COLUMN IF NOT EXISTS is_enabled  BOOLEAN NOT NULL DEFAULT TRUE");
        sql.Should().Contain("ADD COLUMN IF NOT EXISTS disabled_at TIMESTAMPTZ");
        sql.Should().Contain("ADD COLUMN IF NOT EXISTS disabled_by TEXT");
        sql.Should().Contain("CREATE INDEX IF NOT EXISTS idx_oem_machine_dictionary_enabled");
        // 不删除历史记录
        sql.Should().NotContain("DROP TABLE");
        sql.Should().NotContain("DELETE FROM catalog.oem_machine_dictionary WHERE is_enabled");
        // 提供回滚说明
        sql.Should().Contain("回滚");
    }

    // 覆盖: 批次刷新继承停用状态 (重新导入不会把停用机型恢复为启用)
    [Fact]
    public void Migration_RefreshFunctionInheritsDisabledState()
    {
        var sql = File.ReadAllText(FindFile("backend", "migrations", "047_oem_machine_enabled.sql"));

        sql.Should().Contain("CREATE OR REPLACE FUNCTION catalog.refresh_oem_machine_dictionary");
        sql.Should().Contain("tmp_oem_machine_disabled");
        sql.Should().Contain("WHERE is_enabled = FALSE");
        sql.Should().Contain("(t.machine_brand IS NULL)");
    }

    // 覆盖: 启停端点仅 Operator 及以上可调用 (viewer 不可)
    [Fact]
    public void Endpoints_RequireOperatorAuthorization()
    {
        var source = File.ReadAllText(FindFile(
            "backend", "src", "SakuraFilter.Api", "Endpoints", "DictionaryEndpoints.cs"));

        foreach (var name in new[] { "AdminDisableOemMachine", "AdminEnableOemMachine" })
        {
            var index = source.IndexOf(name, StringComparison.Ordinal);
            index.Should().BeGreaterThan(0, $"应存在端点 {name}");
            var lineEnd = source.IndexOf('\n', index);
            source.Substring(index, lineEnd - index)
                .Should().Contain("RequireAuthorization(\"Operator\")",
                    $"{name} 必须是 Operator 权限 (viewer 只读)");
        }
    }

    // 覆盖: 停用后历史产品详情/搜索仍可访问 — 可见性只影响"选项展示", 不影响产品数据本身
    [Fact]
    public void ProductDetailAndSearch_AreNotAffectedByMachineVisibility()
    {
        foreach (var file in new[]
        {
            new[] { "backend", "src", "SakuraFilter.Api", "Controllers", "PublicProductController.cs" },
            new[] { "backend", "src", "SakuraFilter.Api", "Pages", "Products", "Detail.cshtml.cs" },
        })
        {
            var source = File.ReadAllText(FindFile(file));
            // WHY: 详情页按产品/交叉号/机型明细查询, 不应 JOIN 正式机型字典的启停状态,
            //   否则停用机型会导致历史产品详情 404 (计划阶段 4 第 5 条)。
            source.Should().NotContain("is_enabled");
            source.Should().NotContain("oem_machine_dictionary");
        }
    }

    // 覆盖: 公开树/联想默认过滤停用项, 管理查询显式包含
    [Fact]
    public void QueryContract_FiltersDisabledByDefault()
    {
        var machineService = File.ReadAllText(FindFile(
            "backend", "src", "SakuraFilter.Api", "Services", "MachineDictService.cs"));
        machineService.Should().Contain("(@include_disabled OR is_enabled)");
        machineService.Should().Contain("includeDisabled: false");

        var endpoints = File.ReadAllText(FindFile(
            "backend", "src", "SakuraFilter.Api", "Endpoints", "DictionaryEndpoints.cs"));
        // 管理列表默认包含停用项 (便于查看/恢复)
        endpoints.Should().Contain("var include = includeDisabled ?? true;");
    }
}
