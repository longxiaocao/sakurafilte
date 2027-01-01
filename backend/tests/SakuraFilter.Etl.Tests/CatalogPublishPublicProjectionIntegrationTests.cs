using ClosedXML.Excel;
using FluentAssertions;
using Npgsql;
using SakuraFilter.Etl.Staging;
using Xunit;

namespace SakuraFilter.Etl.Tests;

/// <summary>
/// ADR #70（阶段 E）：正式目录发布（staging -> clean -> catalog.publish_oem_clean_batch）
/// 必须在同事务把本次批次涉及的公共投影派生到 public（products / cross_references / machine_applications），
/// 且重复发布与人工覆盖（override）后的投影优先级与 065/036 口径保持一致。
/// </summary>
[Collection("EtlPgSequential")]
[Trait("Category", "Integration")]
public sealed class CatalogPublishPublicProjectionIntegrationTests
{
    [Fact]
    public async Task Publish_DerivesPublicProjection_RepublishRefreshes_AndOverrideWins()
    {
        var connectionString = Environment.GetEnvironmentVariable("PG_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(connectionString)) return;
        new NpgsqlConnectionStringBuilder(connectionString).Database.Should().Be("sakurafilter_int_tests",
            "集成测试只允许连接专用隔离库");

        var suffix = Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        var oem = $"QZP{suffix}";
        var dir = Path.Combine(Path.GetTempPath(), $"catalog-publish-projection-{suffix}");
        Directory.CreateDirectory(dir);
        var batches = new List<long>();
        long? legacyProductId = null;

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        try
        {
            await using (var schemaCheck = new NpgsqlCommand(
                "SELECT to_regclass('catalog.oem_products') IS NOT NULL AND to_regclass('public.products') IS NOT NULL", connection))
            {
                ((bool)(await schemaCheck.ExecuteScalarAsync())!).Should().BeTrue("测试库必须已应用 067 迁移");
            }

            // ===== 第 1 次发布：新建目录产品并派生 public 投影 =====
            var batch1 = await StageCleanPublishAsync(
                connectionString, dir, "b1",
                specs: new[]
                {
                    new[] { "oem_no_1", "product_name_1", "d1", "remark" },
                    new[] { oem, "Hydraulic Filter", "96.0 mm", "r1" }
                },
                oems: new[]
                {
                    new[] { "oem_no_1", "product_name_1", "oem_brand", "oem_no_3" },
                    new[] { oem, "Hydraulic Filter", "Brand A", "A-1" }
                },
                apps: new[]
                {
                    new[] { "oem_no_1", "name", "machine_model" },
                    new[] { oem, "DEUTZ", "M100" },
                    new[] { oem, "DEUTZ", "M100" },
                    new[] { oem, "KUBOTA", "M200" }
                });
            batches.Add(batch1);

            var catalogId = await ScalarAsync<long>(connection,
                "SELECT id FROM catalog.oem_products WHERE oem_key = @oem", ("oem", oem));
            var legacyId = await ScalarAsync<long>(connection,
                "SELECT id FROM public.products WHERE oem_no_normalized = @oem", ("oem", oem));
            legacyProductId = legacyId;

            // 产品投影：主键/名称/规格/分类/回指列与 036+065+069 口径一致
            // ADR #103: 客户 MR.1 未定义，legacy mr_1 恒 NULL，不得写入 OEM 锚点键
            (await ScalarAsync<bool>(connection, "SELECT mr_1 IS NULL FROM public.products WHERE id = @id", ("id", legacyId)))
                .Should().BeTrue("legacy products.mr_1 必须保持 NULL");
            (await ScalarAsync<string>(connection, "SELECT product_name_1 FROM public.products WHERE id = @id", ("id", legacyId)))
                .Should().Be("Hydraulic Filter");
            (await ScalarAsync<decimal>(connection, "SELECT d1_mm FROM public.products WHERE id = @id", ("id", legacyId)))
                .Should().Be(96m);
            (await ScalarAsync<string>(connection, "SELECT d1_mm_raw FROM public.products WHERE id = @id", ("id", legacyId)))
                .Should().Be("96.0 mm");
            (await ScalarAsync<string>(connection, "SELECT remark FROM public.products WHERE id = @id", ("id", legacyId)))
                .Should().Be("r1");
            (await ScalarAsync<long>(connection, "SELECT catalog_product_id FROM public.products WHERE id = @id", ("id", legacyId)))
                .Should().Be(catalogId);
            var expectedType1 = await ScalarAsync<string>(connection,
                "SELECT COALESCE(NULLIF(product_category, ''), 'others') FROM catalog.oem_products WHERE id = @id", ("id", catalogId));
            (await ScalarAsync<string>(connection, "SELECT type FROM public.products WHERE id = @id", ("id", legacyId)))
                .Should().Be(expectedType1, "类型派生（refresh_product_families）须同步到 public.type");

            // 交叉号投影：1 条、可回指 catalog xref
            (await ScalarAsync<long>(connection,
                "SELECT count(*) FROM public.cross_references WHERE product_id = @id", ("id", legacyId)))
                .Should().Be(1);
            (await ScalarAsync<string>(connection,
                "SELECT oem_brand FROM public.cross_references WHERE product_id = @id", ("id", legacyId)))
                .Should().Be("Brand A");
            (await ScalarAsync<string>(connection,
                "SELECT oem_no_3 FROM public.cross_references WHERE product_id = @id", ("id", legacyId)))
                .Should().Be("A-1");
            (await ScalarAsync<long?>(connection,
                "SELECT catalog_xref_id FROM public.cross_references WHERE product_id = @id", ("id", legacyId)))
                .Should().NotBeNull("投影行必须回指 catalog 交叉号");

            // 机型适配投影：去重后 2 条
            (await ScalarAsync<long>(connection,
                "SELECT count(*) FROM public.machine_applications WHERE product_id = @id", ("id", legacyId)))
                .Should().Be(2);
            (await ScalarAsync<long>(connection,
                "SELECT count(*) FROM public.machine_applications WHERE product_id = @id AND machine_brand = 'DEUTZ' AND machine_model = 'M100'",
                ("id", legacyId)))
                .Should().Be(1);

            // 发布不批量写 search_index_pending（与 ADR #68 口径一致）
            (await ScalarAsync<long>(connection,
                "SELECT count(*) FROM public.search_index_pending WHERE payload->>'product_id' = @pid",
                ("pid", legacyId.ToString())))
                .Should().Be(0);

            // ===== 第 2 次发布：同锚点更新，public 投影随之刷新且旧交叉号/机型被替换 =====
            var batch2 = await StageCleanPublishAsync(
                connectionString, dir, "b2",
                specs: new[]
                {
                    new[] { "oem_no_1", "product_name_1", "d1", "remark" },
                    new[] { oem, "Fuel Filter", "50 mm", "r2" }
                },
                oems: new[]
                {
                    new[] { "oem_no_1", "product_name_1", "oem_brand", "oem_no_3" },
                    new[] { oem, "Fuel Filter", "Brand B", "B-2" }
                },
                apps: new[]
                {
                    new[] { "oem_no_1", "name", "machine_model" },
                    new[] { oem, "KUBOTA", "M300" }
                });
            batches.Add(batch2);

            (await ScalarAsync<long>(connection, "SELECT id FROM public.products WHERE oem_no_normalized = @oem", ("oem", oem)))
                .Should().Be(legacyId, "重复发布不能产生第二个 public 产品行");
            (await ScalarAsync<string>(connection, "SELECT product_name_1 FROM public.products WHERE id = @id", ("id", legacyId)))
                .Should().Be("Fuel Filter");
            (await ScalarAsync<decimal>(connection, "SELECT d1_mm FROM public.products WHERE id = @id", ("id", legacyId)))
                .Should().Be(50m);
            var expectedType2 = await ScalarAsync<string>(connection,
                "SELECT COALESCE(NULLIF(product_category, ''), 'others') FROM catalog.oem_products WHERE id = @id", ("id", catalogId));
            (await ScalarAsync<string>(connection, "SELECT type FROM public.products WHERE id = @id", ("id", legacyId)))
                .Should().Be(expectedType2);
            (await ScalarAsync<long>(connection,
                "SELECT count(*) FROM public.cross_references WHERE product_id = @id", ("id", legacyId)))
                .Should().Be(1, "旧交叉号投影应被替换而不是累积");
            (await ScalarAsync<string>(connection,
                "SELECT oem_brand FROM public.cross_references WHERE product_id = @id", ("id", legacyId)))
                .Should().Be("Brand B");
            (await ScalarAsync<long>(connection,
                "SELECT count(*) FROM public.machine_applications WHERE product_id = @id", ("id", legacyId)))
                .Should().Be(1);
            (await ScalarAsync<long>(connection,
                "SELECT count(*) FROM public.machine_applications WHERE product_id = @id AND machine_model = 'M300'", ("id", legacyId)))
                .Should().Be(1);

            // ===== 第 3 次：人工覆盖（override）在再次发布后仍优先 =====
            await using (var overrideCmd = new NpgsqlCommand(
                "SELECT * FROM catalog.apply_oem_product_override(@oem, '{\"productName1\":\"Cabin Filter\",\"d1\":\"100 mm\",\"type\":\"cabin\"}'::jsonb, NULL, 'it-tester', 'projection-test')",
                connection))
            {
                overrideCmd.Parameters.AddWithValue("oem", oem);
                await overrideCmd.ExecuteNonQueryAsync();
            }
            (await ScalarAsync<string>(connection, "SELECT product_name_1 FROM public.products WHERE id = @id", ("id", legacyId)))
                .Should().Be("Cabin Filter", "覆盖函数 065 应立即同步 public");
            (await ScalarAsync<string>(connection, "SELECT type FROM public.products WHERE id = @id", ("id", legacyId)))
                .Should().Be("cabin");

            var batch3 = await StageCleanPublishAsync(
                connectionString, dir, "b3",
                specs: new[]
                {
                    new[] { "oem_no_1", "product_name_1", "d1", "remark" },
                    new[] { oem, "Oil Filter", "60 mm", "r3" }
                },
                oems: new[]
                {
                    new[] { "oem_no_1", "product_name_1", "oem_brand", "oem_no_3" },
                    new[] { oem, "Oil Filter", "Brand C", "C-3" }
                },
                apps: new[]
                {
                    new[] { "oem_no_1", "name", "machine_model" },
                    new[] { oem, "KUBOTA", "M400" }
                });
            batches.Add(batch3);

            (await ScalarAsync<string>(connection, "SELECT product_name_1 FROM public.products WHERE id = @id", ("id", legacyId)))
                .Should().Be("Cabin Filter", "再次发布不得覆盖人工改名");
            (await ScalarAsync<decimal>(connection, "SELECT d1_mm FROM public.products WHERE id = @id", ("id", legacyId)))
                .Should().Be(100m, "再次发布不得覆盖人工规格");
            (await ScalarAsync<string>(connection, "SELECT type FROM public.products WHERE id = @id", ("id", legacyId)))
                .Should().Be("cabin", "分类派生不得覆盖显式 type 覆盖值");
            (await ScalarAsync<string>(connection,
                "SELECT oem_brand FROM public.cross_references WHERE product_id = @id", ("id", legacyId)))
                .Should().Be("Brand C");
            (await ScalarAsync<string>(connection,
                "SELECT machine_model FROM public.machine_applications WHERE product_id = @id", ("id", legacyId)))
                .Should().Be("M400");
        }
        finally
        {
            await CleanupAsync(connection, oem, batches, legacyProductId);
            await connection.CloseAsync();
            try { Directory.Delete(dir, recursive: true); } catch { /* 临时目录清理失败不影响测试结论 */ }
        }
    }

    private static async Task<long> StageCleanPublishAsync(
        string connectionString,
        string dir,
        string tag,
        string[][] specs,
        string[][] oems,
        string[][] apps)
    {
        var specsPath = Path.Combine(dir, $"specs-{tag}.xlsx");
        var oemsPath = Path.Combine(dir, $"oems-{tag}.xlsx");
        var appsPath = Path.Combine(dir, $"apps-{tag}.xlsx");
        CreateWorkbook(specsPath, specs);
        CreateWorkbook(oemsPath, oems);
        CreateWorkbook(appsPath, apps);

        var import = await new StagingImportService().ImportAsync(
            new StagingImportOptions(specsPath, oemsPath, appsPath, connectionString));
        import.DryRun.Should().BeFalse();

        var clean = await new StagingCleanService().RefreshAsync(
            new StagingCleanOptions(import.BatchId, connectionString));
        clean.Status.Should().Be("completed");

        var publish = await new OemCatalogPublishService().PublishAsync(
            new OemCatalogPublishOptions(import.BatchId, connectionString));
        publish.Status.Should().Be("completed");
        return import.BatchId;
    }

    private static async Task CleanupAsync(
        NpgsqlConnection connection,
        string oem,
        List<long> batches,
        long? legacyProductId)
    {
        try
        {
            await using (var cmd = new NpgsqlCommand(
                "DELETE FROM public.search_index_pending WHERE payload->>'product_id' = ANY(@pids)", connection))
            {
                cmd.Parameters.AddWithValue("pids", new[] { (legacyProductId ?? 0).ToString() });
                await cmd.ExecuteNonQueryAsync();
            }
            await using (var cmd = new NpgsqlCommand(
                "DELETE FROM catalog.oem_products WHERE oem_key = @oem", connection))
            {
                cmd.Parameters.AddWithValue("oem", oem);
                await cmd.ExecuteNonQueryAsync();
            }
            await using (var cmd = new NpgsqlCommand(
                "DELETE FROM public.products WHERE oem_no_normalized = @oem", connection))
            {
                cmd.Parameters.AddWithValue("oem", oem);
                await cmd.ExecuteNonQueryAsync();
            }
            if (batches.Count > 0)
            {
                await using (var cmd = new NpgsqlCommand(
                    "DELETE FROM catalog.oem_import_runs WHERE batch_id = ANY(@b)", connection))
                {
                    cmd.Parameters.AddWithValue("b", batches.ToArray());
                    await cmd.ExecuteNonQueryAsync();
                }
                await using (var cmd = new NpgsqlCommand(
                    "DELETE FROM staging.import_batches WHERE id = ANY(@b)", connection))
                {
                    cmd.Parameters.AddWithValue("b", batches.ToArray());
                    await cmd.ExecuteNonQueryAsync();
                }
            }
        }
        catch
        {
            // 清理失败不掩盖断言失败原因；隔离库残留可人工清理
        }
    }

    private static async Task<T> ScalarAsync<T>(NpgsqlConnection connection, string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        var result = await command.ExecuteScalarAsync();
        return (T)result!;
    }

    private static void CreateWorkbook(string path, string[][] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("data");
        for (var r = 0; r < rows.Length; r++)
            for (var c = 0; c < rows[r].Length; c++)
                sheet.Cell(r + 1, c + 1).Value = rows[r][c];
        workbook.SaveAs(path);
    }
}
