using FluentAssertions;
using Xunit;

namespace SakuraFilter.Api.Tests;

public class OemMr1MappingContractTests
{
    [Fact]
    public void MappingMigration_ProvidesTransactionalHistoryPreservingFunction()
    {
        var migration = File.ReadAllText(FindRepoFile("backend", "migrations", "034_oem_mr1_mapping.sql"));

        migration.Should().Contain("catalog.set_oem_mr1_mapping");
        migration.Should().Contain("FOR UPDATE");
        migration.Should().Contain("ended_at = now()");
        migration.Should().Contain("uq_catalog_oem_mr1_active_value");
    }

    [Fact]
    public void Migration068_MatchesByOemKeyAndSyncsOverrideByCatalogProductId()
    {
        // 覆盖: MR.1 映射改为按唯一 oem_key 定位（兼容历史带空格 normalized 与手工去空白键），
        //   覆盖同步优先 catalog_product_id 回指（修复含符号/手工 MR.1 产品 legacy 投影静默不同步）
        var migration = File.ReadAllText(FindRepoFile("backend", "migrations", "068_fix_catalog_mr1_and_override_sync.sql"));

        migration.Should().StartWith("-- idempotent 可重跑");
        migration.Should().Contain("catalog.set_oem_mr1_mapping");
        migration.Should().Contain("WHERE oem_key = catalog.normalize_oem_no1(p_oem_no_1_normalized)");
        migration.Should().Contain("catalog.apply_oem_product_override");
        migration.Should().Contain("p2.catalog_product_id = v_product_id");
        migration.Should().Contain("p2.mr_1 = v_oem_key");
    }

    [Fact]
    public void Endpoint_RequiresAdminAndUsesMappingFunction()
    {
        var endpoint = File.ReadAllText(FindRepoFile("backend", "src", "SakuraFilter.Api", "Endpoints", "AdminOemCatalogEndpoints.cs"));

        endpoint.Should().Contain("MapPut(\"/products/mr1/{**oemNo1}\"");
        endpoint.Should().Contain("catalog.set_oem_mr1_mapping");
        endpoint.Should().Contain("RequireAuthorization(\"Admin\")");
    }

    private static string FindRepoFile(params string[] parts)
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            var candidate = Path.Combine(new[] { current.FullName }.Concat(parts).ToArray());
            if (File.Exists(candidate)) return candidate;
            current = current.Parent;
        }
        throw new FileNotFoundException($"未找到仓库文件: {Path.Combine(parts)}");
    }
}
