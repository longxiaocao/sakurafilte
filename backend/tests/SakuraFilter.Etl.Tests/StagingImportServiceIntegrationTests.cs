using ClosedXML.Excel;
using FluentAssertions;
using Npgsql;
using SakuraFilter.Etl.Staging;
using Xunit;

namespace SakuraFilter.Etl.Tests;

[Collection("EtlPgSequential")]
[Trait("Category", "Integration")]
public sealed class StagingImportServiceIntegrationTests
{
    [Fact]
    public async Task ImportAsync_PersistsAllSourceRowsAndAggregatesOemAnchorCounts()
    {
        var connectionString = Environment.GetEnvironmentVariable("PG_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(connectionString)) return;

        var builder = new NpgsqlConnectionStringBuilder(connectionString);
        builder.Database.Should().Be("sakurafilter_int_tests", "集成测试只允许连接到专用隔离库");

        var suffix = Guid.NewGuid().ToString("N");
        var oemNo1 = $"ZZINT{suffix}".ToUpperInvariant();
        var dir = Path.Combine(Path.GetTempPath(), $"staging-import-integration-{suffix}");
        Directory.CreateDirectory(dir);
        var specs = Path.Combine(dir, $"specs-{suffix}.xlsx");
        var oems = Path.Combine(dir, $"oems-{suffix}.xlsx");
        var apps = Path.Combine(dir, $"apps-{suffix}.xlsx");
        CreateWorkbook(specs,
            new[] { "OEM NO 1", "Product Name 1" },
            new[] { new[] { oemNo1, "Hydraulic Filter" }, new[] { "", "Unlinked source row" } });
        CreateWorkbook(oems,
            new[] { "OEM NO 1", "OEM Brand", "OEM NO 3" },
            new[] { new[] { oemNo1, "Brand A", "A-1" } });
        CreateWorkbook(apps,
            new[] { "OEM NO 1", "Machine Model" },
            new[]
            {
                new[] { oemNo1, "Machine 100" },
                new[] { oemNo1, "Machine 100" },
                new[] { oemNo1, "Machine 200" }
            });

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync();
        try
        {
            await using (var schemaCheck = new NpgsqlCommand("SELECT to_regclass('staging.import_batches') IS NOT NULL", connection))
            {
                ((bool)(await schemaCheck.ExecuteScalarAsync())!).Should().BeTrue("测试库必须已应用 OEM staging 数据库迁移");
            }

            var report = await new StagingImportService().ImportAsync(
                new StagingImportOptions(specs, oems, apps, connectionString));

            report.DryRun.Should().BeFalse();
            report.TotalIssues.Should().Be(1);
            report.Sources.Should().ContainSingle(x => x.SourceKind == "specs" && x.SourceRows == 2 && x.StagedRows == 2 && x.BlankOemRows == 1);
            report.Sources.Should().ContainSingle(x => x.SourceKind == "oem-numbers" && x.SourceRows == 1 && x.StagedRows == 1);
            report.Sources.Should().ContainSingle(x => x.SourceKind == "applications" && x.SourceRows == 3 && x.StagedRows == 2 && x.DuplicateRows == 1);

            (await ScalarAsync(connection, "SELECT status FROM staging.import_batches WHERE id = $1", report.BatchId))
                .Should().Be("completed");
            (await ScalarAsync(connection, "SELECT COUNT(*) FROM staging.product_specs_raw WHERE batch_id = $1", report.BatchId))
                .Should().Be(2L, "空 OEM 行也必须保留在原始 staging 数据中");
            (await ScalarAsync(connection, "SELECT COUNT(*) FROM staging.validation_issues WHERE batch_id = $1 AND issue_code = 'OEM_NO_1_EMPTY'", report.BatchId))
                .Should().Be(1L);
            (await ScalarAsync(connection, "SELECT COUNT(*) FROM staging.applications_raw WHERE batch_id = $1", report.BatchId))
                .Should().Be(2L, "相同车型行去重，但不同车型行都要保留");

            await using var anchorCommand = new NpgsqlCommand(@"
                SELECT specs_row_count, oem_numbers_row_count, applications_row_count
                FROM staging.oem_anchors WHERE oem_no_1_normalized = $1", connection);
            anchorCommand.Parameters.AddWithValue(oemNo1);
            await using var reader = await anchorCommand.ExecuteReaderAsync();
            (await reader.ReadAsync()).Should().BeTrue();
            reader.GetInt64(0).Should().Be(1);
            reader.GetInt64(1).Should().Be(1);
            reader.GetInt64(2).Should().Be(2);
        }
        finally
        {
            // WHY 仅删除本测试 GUID 对应的记录，不清空共享测试库中的其他数据。
            await using (var batchCleanup = new NpgsqlCommand(
                "DELETE FROM staging.import_batches WHERE specs_file_name = $1", connection))
            {
                batchCleanup.Parameters.AddWithValue(Path.GetFileName(specs));
                await batchCleanup.ExecuteNonQueryAsync();
            }
            await using (var anchorCleanup = new NpgsqlCommand(
                "DELETE FROM staging.oem_anchors WHERE oem_no_1_normalized = $1", connection))
            {
                anchorCleanup.Parameters.AddWithValue(oemNo1);
                await anchorCleanup.ExecuteNonQueryAsync();
            }
            await connection.CloseAsync();
            Directory.Delete(dir, recursive: true);
        }
    }

    private static async Task<object?> ScalarAsync(NpgsqlConnection connection, string sql, long batchId)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue(batchId);
        return await command.ExecuteScalarAsync();
    }

    private static void CreateWorkbook(string path, string[] headers, string[][] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Sheet1");
        for (var column = 0; column < headers.Length; column++)
            sheet.Cell(1, column + 1).Value = headers[column];
        for (var row = 0; row < rows.Length; row++)
        for (var column = 0; column < rows[row].Length; column++)
            sheet.Cell(row + 2, column + 1).Value = rows[row][column];
        workbook.SaveAs(path);
    }
}
