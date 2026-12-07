using Npgsql;

namespace SakuraFilter.Etl.Staging;

/// <summary>
/// 将完成 clean 的 OEM 数据发布到独立 catalog schema，不写旧 public 产品表。
/// </summary>
public sealed class OemCatalogPublishService
{
    // 批次 1 需要集合写入 70 万级机型记录，不能使用 Npgsql 默认 30 秒命令超时。
    public const int PublishCommandTimeoutSeconds = 0;

    public async Task<OemCatalogPublishReport> PublishAsync(
        OemCatalogPublishOptions options,
        CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(options.PgConnectionString);
        await connection.OpenAsync(cancellationToken);

        await using (var command = new NpgsqlCommand(
            "SELECT catalog.publish_oem_clean_batch(@batch_id);", connection))
        {
            command.CommandTimeout = PublishCommandTimeoutSeconds;
            command.Parameters.AddWithValue("batch_id", options.BatchId);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        // 🔧 fix(060/061): 发布完成后必须重跑产品族派生。
        //   WHY: publish_oem_clean_batch 只负责把 staging 合入 catalog, 不派生 product_category。
        //   在 061 之前派生函数只在迁移里被调用过 —— 新导入的产品会全部停在默认值 'others',
        //   要等下一次发版才被归类。本步把派生接进导入链路, 导入即归类。
        //   实测全量派生 4.4s (48,733 产品 + 529k xref 名称), 相对于分钟级的发布可忽略。
        await using (var refresh = new NpgsqlCommand(
            "SELECT catalog.refresh_product_families();", connection))
        {
            refresh.CommandTimeout = PublishCommandTimeoutSeconds;
            await refresh.ExecuteNonQueryAsync(cancellationToken);
        }

        const string reportSql = """
            SELECT batch_id, status, oem_product_rows, cross_reference_rows, machine_application_rows
            FROM catalog.oem_import_runs
            WHERE batch_id = @batch_id;
            """;
        await using var reportCommand = new NpgsqlCommand(reportSql, connection);
        reportCommand.Parameters.AddWithValue("batch_id", options.BatchId);
        await using var reader = await reportCommand.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            throw new InvalidOperationException($"批次 {options.BatchId} 未生成 OEM 目录发布记录");

        return new OemCatalogPublishReport(
            reader.GetInt64(0),
            reader.GetString(1),
            reader.GetInt64(2),
            reader.GetInt64(3),
            reader.GetInt64(4));
    }
}
