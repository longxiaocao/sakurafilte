using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using SakuraFilter.Api.Controllers;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.Entities;
using Xunit;
using Xunit.Abstractions;

namespace SakuraFilter.Api.Tests.Integration;

/// <summary>
/// 阶段 4: OEM 机型启停 PG 集成测试
///
/// 覆盖单元测试无法验证的 PG 路径:
///   - catalog.oem_machine_dictionary 的 is_enabled 过滤 (管理列表 / 机型树)
///   - 停用后公开机型目录 / 品牌聚合不再展示
///   - 公开 typeahead 过滤已软删除 (停用) 的 OEM 品牌
///   - 停用/恢复持久化与幂等
///
/// 自包含: 测试自行建 schema/表/新增列 (与 047 迁移语义一致), 不依赖迁移是否已执行。
/// 测试数据使用 IT047 前缀, 每个用例前后清理, 不影响正式目录数据。
/// </summary>
[Trait("Category", "Integration")]
[Collection("PgSequential")]
public class OemMachineVisibilityIntegrationTests : PgIntegrationTestBase
{
    private const string TestPrefix = "IT047";
    private readonly ITestOutputHelper _output;

    public OemMachineVisibilityIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private static IMemoryCache CreateCache() => new MemoryCache(new MemoryCacheOptions());

    private static MachineDictService CreateMachineService(Infrastructure.Data.ProductDbContext db, IMemoryCache cache)
        => new(db, NullLogger<MachineDictService>.Instance, cache);

    private async Task EnsureSchemaAsync()
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
CREATE SCHEMA IF NOT EXISTS catalog;
CREATE TABLE IF NOT EXISTS catalog.oem_machine_dictionary (
    id                    BIGSERIAL PRIMARY KEY,
    source_batch_id       BIGINT NOT NULL,
    machine_brand         TEXT NOT NULL,
    machine_model         TEXT NOT NULL,
    machine_name          TEXT,
    machine_category      TEXT NOT NULL DEFAULT 'others',
    oem_product_count     BIGINT NOT NULL DEFAULT 0,
    application_row_count BIGINT NOT NULL DEFAULT 0,
    first_seen_at         TIMESTAMPTZ NOT NULL DEFAULT now(),
    last_seen_at          TIMESTAMPTZ NOT NULL DEFAULT now()
);
ALTER TABLE catalog.oem_machine_dictionary ADD COLUMN IF NOT EXISTS is_enabled BOOLEAN NOT NULL DEFAULT TRUE;
ALTER TABLE catalog.oem_machine_dictionary ADD COLUMN IF NOT EXISTS disabled_at TIMESTAMPTZ;
ALTER TABLE catalog.oem_machine_dictionary ADD COLUMN IF NOT EXISTS disabled_by TEXT;
CREATE TABLE IF NOT EXISTS typeahead_dict (
    field TEXT NOT NULL,
    value TEXT NOT NULL,
    CONSTRAINT pk_typeahead_dict_it PRIMARY KEY (field, value)
);";
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task CleanupAsync()
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
DELETE FROM catalog.oem_machine_dictionary WHERE machine_brand LIKE @prefix;
DELETE FROM typeahead_dict WHERE value LIKE @prefix2;
DELETE FROM xref_oem_brand WHERE brand LIKE @prefix2;";
        cmd.Parameters.AddWithValue("prefix", TestPrefix + "%");
        cmd.Parameters.AddWithValue("prefix2", TestPrefix + "%");
        await cmd.ExecuteNonQueryAsync();
    }

    private async Task SeedMachineAsync(string brand, string model, bool enabled, string category = "Construction")
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
-- WHY 条件插入批次行: 正式库的 catalog.oem_machine_dictionary 对 staging.import_batches 有外键,
--   测试自建表时若无该表则无需批次行 (保持自包含)
DO $$
BEGIN
    IF to_regclass('staging.import_batches') IS NOT NULL THEN
        INSERT INTO staging.import_batches
            (id, status, specs_source_rows, oem_numbers_source_rows, applications_source_rows,
             specs_staged_rows, oem_numbers_staged_rows, applications_staged_rows,
             duplicate_rows, blank_oem_rows, issue_count, started_at)
        OVERRIDING SYSTEM VALUE
        VALUES (1, 'completed', 0, 0, 0, 0, 0, 0, 0, 0, 0, now())
        ON CONFLICT (id) DO NOTHING;
    END IF;
END $$;
-- WHY 测试夹具使用固定批次 id=1 以满足外键；同步 identity 序列，避免后续
--   OEM 目录集成测试 INSERT DEFAULT 时再次取到 1 导致 import_batches_pkey 冲突。
SELECT setval(
    pg_get_serial_sequence('staging.import_batches', 'id'),
    GREATEST((SELECT COALESCE(MAX(id), 1) FROM staging.import_batches), 1),
    true);
INSERT INTO catalog.oem_machine_dictionary
    (source_batch_id, machine_brand, machine_model, machine_name, machine_category,
     oem_product_count, application_row_count, first_seen_at, last_seen_at, is_enabled, disabled_at, disabled_by)
VALUES (1, @brand, @model, NULL, @category, 1, 1, now(), now(), @enabled,
        CASE WHEN @enabled THEN NULL ELSE now() END,
        CASE WHEN @enabled THEN NULL ELSE 'seed' END)";
        cmd.Parameters.AddWithValue("brand", brand);
        cmd.Parameters.AddWithValue("model", model);
        cmd.Parameters.AddWithValue("category", category);
        cmd.Parameters.AddWithValue("enabled", enabled);
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task ListMachines_ExcludesDisabledByDefault_AndIncludesOnRequest_Integration()
    {
        if (!IsEnabled) { _output.WriteLine("Skip: PG_TEST_CONNECTION_STRING 未配置"); return; }
        await EnsureSchemaAsync();
        await CleanupAsync();
        await SeedMachineAsync(TestPrefix + "-LIST", "M-ON", enabled: true);
        await SeedMachineAsync(TestPrefix + "-LIST", "M-OFF", enabled: false);

        try
        {
            await using var db = CreateDbContext();
            var svc = CreateMachineService(db, CreateCache());

            var active = await svc.ListMachinesAsync(TestPrefix + "-LIST", false, 100, default, includeDisabled: false);
            active.Select(x => x.MachineModel).Should().BeEquivalentTo(new[] { "M-ON" });
            active.Should().OnlyContain(x => x.IsEnabled == true);

            var all = await svc.ListMachinesAsync(TestPrefix + "-LIST", false, 100, default, includeDisabled: true);
            all.Select(x => x.MachineModel).Should().BeEquivalentTo("M-ON", "M-OFF");
            all.Single(x => x.MachineModel == "M-OFF").IsEnabled.Should().BeFalse();

            var totalActive = await svc.CountMachinesAsync(TestPrefix + "-LIST", false, default, includeDisabled: false);
            var totalAll = await svc.CountMachinesAsync(TestPrefix + "-LIST", false, default, includeDisabled: true);
            totalActive.Should().Be(1);
            totalAll.Should().Be(2);
        }
        finally
        {
            await CleanupAsync();
        }
    }

    [Fact]
    public async Task MachineTree_ExcludesDisabledByDefault_AndIncludesOnRequest_Integration()
    {
        if (!IsEnabled) { _output.WriteLine("Skip: PG_TEST_CONNECTION_STRING 未配置"); return; }
        await EnsureSchemaAsync();
        await CleanupAsync();
        await SeedMachineAsync(TestPrefix + "-TREE", "M-ON", enabled: true);
        await SeedMachineAsync(TestPrefix + "-TREE", "M-OFF", enabled: false);

        try
        {
            await using var db = CreateDbContext();

            var publicTree = await CreateMachineService(db, CreateCache()).GetTreeAsync(default, includeDisabled: false);
            var publicModels = publicTree
                .SelectMany(c => c.Brands)
                .Where(b => b.Brand == TestPrefix + "-TREE")
                .SelectMany(b => b.Models)
                .Select(m => m.ModelName)
                .ToList();
            publicModels.Should().BeEquivalentTo(new[] { "M-ON" });

            var adminTree = await CreateMachineService(db, CreateCache()).GetTreeAsync(default, includeDisabled: true);
            var adminModels = adminTree
                .SelectMany(c => c.Brands)
                .Where(b => b.Brand == TestPrefix + "-TREE")
                .SelectMany(b => b.Models)
                .Select(m => m.ModelName)
                .ToList();
            adminModels.Should().BeEquivalentTo("M-ON", "M-OFF");
        }
        finally
        {
            await CleanupAsync();
        }
    }

    [Fact]
    public async Task MachineTree_DoesNotFallbackToLegacyDictionaryWhenCatalogIsEmpty_Integration()
    {
        if (!IsEnabled) { _output.WriteLine("Skip: PG_TEST_CONNECTION_STRING 未配置"); return; }
        await EnsureSchemaAsync();

        await using var db = CreateDbContext();
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("DELETE FROM catalog.oem_machine_dictionary");
        db.DictMachines.Add(new DictMachine
        {
            MachineBrand = TestPrefix + "-LEGACY",
            MachineModel = "OLD-MODEL",
            MachineName = "Old test model",
            MachineCategory = "Construction"
        });
        await db.SaveChangesAsync();

        var service = CreateMachineService(db, CreateCache());
        var publicTree = await service.GetTreeAsync(default, includeDisabled: false);

        publicTree.Should().BeEmpty("已存在的正式 OEM 字典是公开目录的权威来源，即使为空也不能泄漏旧字典数据");
        (await service.ListMachinesAsync(TestPrefix + "-LEGACY", false, 100, default, includeDisabled: false))
            .Should().BeEmpty();
        (await service.CountMachinesAsync(TestPrefix + "-LEGACY", false, default, includeDisabled: false))
            .Should().Be(0);

        var controller = new PublicMachineBrandsController(
            db, NullLogger<PublicMachineBrandsController>.Instance, CreateCache());
        var aggregated = (await controller.Aggregated(default) as OkObjectResult)?.Value
            as MachineBrandsAggregatedDto;
        aggregated.Should().NotBeNull();
        aggregated!.TotalCount.Should().Be(0);
        var catalogResult = (await controller.Catalog(default) as OkObjectResult)?.Value
            as MachineCatalogDto;
        catalogResult.Should().NotBeNull();
        catalogResult!.Categories.SelectMany(category => category.Brands).Should().BeEmpty();
        await transaction.RollbackAsync();
    }

    [Fact]
    public async Task PublicCatalogAndAggregated_HideDisabledOnlyBrands_Integration()
    {
        if (!IsEnabled) { _output.WriteLine("Skip: PG_TEST_CONNECTION_STRING 未配置"); return; }
        await EnsureSchemaAsync();
        await CleanupAsync();
        // 品牌 A: 一个启用 + 一个停用 → 品牌仍展示, 停用型号不展示
        await SeedMachineAsync(TestPrefix + "-MIXED", "M-ON", enabled: true);
        await SeedMachineAsync(TestPrefix + "-MIXED", "M-OFF", enabled: false);
        // 品牌 B: 全部停用 → 品牌不展示
        await SeedMachineAsync(TestPrefix + "-OFF", "M-OFF", enabled: false);

        try
        {
            await using var db = CreateDbContext();
            var controller = new PublicMachineBrandsController(
                db, NullLogger<PublicMachineBrandsController>.Instance, CreateCache());

            var catalogResult = await controller.Catalog(default);
            var catalog = (catalogResult as OkObjectResult)?.Value as MachineCatalogDto;
            catalog.Should().NotBeNull();
            var brands = catalog!.Categories.SelectMany(c => c.Brands).ToList();
            brands.Should().NotContain(b => b.Brand == TestPrefix + "-OFF");
            var mixed = brands.Single(b => b.Brand == TestPrefix + "-MIXED");
            mixed.Models.Should().BeEquivalentTo(new[] { "M-ON" });

            var aggregatedResult = await controller.Aggregated(default);
            var aggregated = (aggregatedResult as OkObjectResult)?.Value as MachineBrandsAggregatedDto;
            aggregated.Should().NotBeNull();
            aggregated!.ByCategory.Values.SelectMany(v => v)
                .Should().NotContain(TestPrefix + "-OFF")
                .And.Contain(TestPrefix + "-MIXED");
        }
        finally
        {
            await CleanupAsync();
        }
    }

    [Fact]
    public async Task LegacyMachineWrite_InvalidatesCachedPublicCatalog_Integration()
    {
        if (!IsEnabled) { _output.WriteLine("Skip: PG_TEST_CONNECTION_STRING 未配置"); return; }
        await EnsureSchemaAsync();
        await CleanupAsync();

        const string brand = TestPrefix + "-CACHE";
        await using (var renameConnection = new NpgsqlConnection(ConnectionString))
        {
            await renameConnection.OpenAsync();
            await using var rename = renameConnection.CreateCommand();
            rename.CommandText = "ALTER TABLE catalog.oem_machine_dictionary RENAME TO oem_machine_dictionary_legacy_test";
            await rename.ExecuteNonQueryAsync();
        }
        try
        {
            await using var db = CreateDbContext();
            var cache = CreateCache();
            var controller = new PublicMachineBrandsController(
                db, NullLogger<PublicMachineBrandsController>.Instance, cache);

            // 临时移除正式表，模拟尚未迁移的旧部署，确认旧字典兼容路径仍可用。
            var before = (await controller.Catalog(default) as OkObjectResult)?.Value as MachineCatalogDto;
            before.Should().NotBeNull();
            before!.Categories.SelectMany(c => c.Brands).Should().NotContain(b => b.Brand == brand);

            var service = CreateMachineService(db, cache);
            await service.CreateMachineAsync(brand, "M-CACHE", null, null, "others");

            // 不重启服务、不等待 TTL，新增机型应立即从公开目录可见。
            var after = (await controller.Catalog(default) as OkObjectResult)?.Value as MachineCatalogDto;
            after.Should().NotBeNull();
            after!.Categories.SelectMany(c => c.Brands)
                .Should().ContainSingle(b => b.Brand == brand && b.Models.Contains("M-CACHE"));
        }
        finally
        {
            await using var conn = new NpgsqlConnection(ConnectionString);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
ALTER TABLE catalog.oem_machine_dictionary_legacy_test RENAME TO oem_machine_dictionary;
DELETE FROM dict_machine WHERE machine_brand = @brand";
            cmd.Parameters.AddWithValue("brand", brand);
            await cmd.ExecuteNonQueryAsync();
        }
    }

    [Fact]
    public async Task PublicTypeahead_HidesSoftDeletedOemBrand_Integration()
    {
        if (!IsEnabled) { _output.WriteLine("Skip: PG_TEST_CONNECTION_STRING 未配置"); return; }
        await EnsureSchemaAsync();
        await CleanupAsync();

        var activeBrand = TestPrefix + "-TA-ACTIVE";
        var deletedBrand = TestPrefix + "-TA-DELETED";
        await using (var seedDb = CreateDbContext())
        {
            seedDb.XrefOemBrands.Add(new XrefOemBrand { Brand = activeBrand });
            seedDb.XrefOemBrands.Add(new XrefOemBrand { Brand = deletedBrand, DeletedAt = DateTime.UtcNow });
            await seedDb.SaveChangesAsync();
        }
        await using (var conn = new NpgsqlConnection(ConnectionString))
        {
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = @"
INSERT INTO typeahead_dict (field, value) VALUES ('oem-brand', @active), ('oem-brand', @deleted)
ON CONFLICT DO NOTHING;";
            cmd.Parameters.AddWithValue("active", activeBrand);
            cmd.Parameters.AddWithValue("deleted", deletedBrand);
            await cmd.ExecuteNonQueryAsync();
        }

        try
        {
            await using var db = CreateDbContext();
            var svc = new PublicTypeaheadService(
                db, NullLogger<PublicTypeaheadService>.Instance, CreateCache(),
                config: null, seedCardinality: null);

            var result = await svc.TypeaheadAsync("oem-brand", TestPrefix + "-TA-", 10, default);
            result.Should().Contain(activeBrand);
            result.Should().NotContain(deletedBrand);
        }
        finally
        {
            await CleanupAsync();
        }
    }

    [Fact]
    public async Task Disable_IsPersisted_AndIdempotent_Integration()
    {
        if (!IsEnabled) { _output.WriteLine("Skip: PG_TEST_CONNECTION_STRING 未配置"); return; }
        await EnsureSchemaAsync();
        await CleanupAsync();
        await SeedMachineAsync(TestPrefix + "-TOGGLE", "M-1", enabled: true);

        try
        {
            long id;
            await using (var conn = new NpgsqlConnection(ConnectionString))
            {
                await conn.OpenAsync();
                await using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT id FROM catalog.oem_machine_dictionary WHERE machine_brand = @brand";
                cmd.Parameters.AddWithValue("brand", TestPrefix + "-TOGGLE");
                id = Convert.ToInt64(await cmd.ExecuteScalarAsync());
            }

            await using var db = CreateDbContext();
            var svc = CreateMachineService(db, CreateCache());
            var disabled = await svc.SetOemMachineEnabledAsync(id, false, "it-tester");
            disabled.IsEnabled.Should().BeFalse();
            disabled.DisabledBy.Should().Be("it-tester");
            var firstDisabledAt = disabled.DisabledAt;

            // 重复停用: 幂等, 不刷新审计时间
            var repeated = await svc.SetOemMachineEnabledAsync(id, false, "other");
            repeated.DisabledAt.Should().Be(firstDisabledAt);
            repeated.DisabledBy.Should().Be("it-tester");

            // 重新查询数据库确认持久化 (不是只改了内存跟踪对象)
            await using var verifyDb = CreateDbContext();
            var persisted = await verifyDb.OemMachineDictionaries.FindAsync(id);
            persisted.Should().NotBeNull();
            persisted!.IsEnabled.Should().BeFalse();

            var enabled = await svc.SetOemMachineEnabledAsync(id, true, "it-tester");
            enabled.IsEnabled.Should().BeTrue();
            enabled.DisabledAt.Should().BeNull();
            enabled.DisabledBy.Should().BeNull();
        }
        finally
        {
            await CleanupAsync();
        }
    }
}
