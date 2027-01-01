using FluentAssertions;
using Microsoft.AspNetCore.Mvc;
using Npgsql;
using SakuraFilter.Api.Controllers;
using SakuraFilter.Api.Services;
using Xunit;
using Xunit.Abstractions;

namespace SakuraFilter.Api.Tests.Integration;

/// <summary>
/// ADR #100: 两套路径收敛 — 公开 featured 端点统一 catalog 口径 + SSR 推荐块机型摘要批量查询。
/// 验证:
///   1. featured 读 catalog.oem_products (id 降序), oem2 仅来自 override (legacy 100% 复制伪影不透出),
///      productName1/spec (d1/h1)/OEM 品牌/机型摘要均来自 catalog;
///   2. GetMachineTypeSummariesAsync 批量按 normalize_oem_no1 匹配, 未匹配 OEM 不出现在字典 (调用方回退 legacy)。
/// </summary>
[Trait("Category", "Integration")]
[Collection("PgSequential")]
public sealed class PublicFeaturedCatalogIntegrationTests
{
    private readonly ITestOutputHelper _output;

    public PublicFeaturedCatalogIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task Featured_ReturnsCatalogRows_WithOverrideSemantics()
    {
        var configured = Environment.GetEnvironmentVariable("PG_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(configured) ||
            new NpgsqlConnectionStringBuilder(configured).Database != "sakurafilter_int_tests")
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 未指向 sakurafilter_int_tests");
            return;
        }

        var stamp = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var oemDisplay = $"FTST {stamp}";
        var brand = $"FT Brand {stamp}";
        var model = $"FT Model {stamp}";
        long batchId = 0, catalogId = 0;

        await using var dataSource = new NpgsqlDataSourceBuilder(configured).Build();
        try
        {
            // ---- 种子: catalog 产品 (spec_payload d1/h1) + override (oem2/d2) + xref + 机型应用 + legacy 伪影行 ----
            await using (var c = new NpgsqlConnection(configured))
            {
                await c.OpenAsync();
                batchId = await Scalar<long>(c, "INSERT INTO staging.import_batches DEFAULT VALUES RETURNING id;");
                catalogId = await Scalar<long>(c, """
                    INSERT INTO catalog.oem_products (oem_no_1_normalized, oem_no_1_display, spec_payload, product_category, source_batch_id)
                    VALUES (@d, @d, @specs::jsonb, 'oil', @batch) RETURNING id;
                    """,
                    ("d", oemDisplay), ("batch", batchId),
                    ("specs", """{"d1":"95.0 mm","h1":120}"""));
                await Exec(c, """
                    INSERT INTO catalog.oem_product_overrides (oem_product_id, override_values, updated_by)
                    VALUES (@pid, @ov::jsonb, 'featured-test');
                    """,
                    ("pid", catalogId),
                    ("ov", """{"oem2":"FT-OEM2-VAL","d2":"88"}"""));
                await Exec(c, """
                    INSERT INTO catalog.oem_cross_references
                        (oem_product_id, source_batch_id, product_name_key, product_name_1, oem_brand_key, oem_brand, oem_no_3_key, oem_no_3, source_row_nos, merged_source_row_count)
                    VALUES (@pid, @batch, @pk, 'FT Filter', @bk, @b, @nk, @n, ARRAY[1]::integer[], 1);
                    """,
                    ("pid", catalogId), ("batch", batchId),
                    ("pk", $"FTFILTER{stamp}"), ("bk", $"FTBRAND{stamp}"), ("b", brand),
                    ("nk", $"FT999{stamp}"), ("n", $"FT999{stamp}"));
                await Exec(c, """
                    INSERT INTO catalog.oem_machine_dictionary
                        (source_batch_id, machine_brand, machine_model, machine_category, oem_product_count, application_row_count, first_seen_at, last_seen_at, is_enabled)
                    VALUES (@batch, @b, @m, 'engine', 1, 1, now(), now(), true);
                    """, ("batch", batchId), ("b", brand), ("m", model));
                await Exec(c, """
                    INSERT INTO catalog.oem_machine_applications
                        (oem_product_id, source_batch_id, source_application_id, source_row_no, machine_brand, machine_model, row_hash, raw_payload)
                    VALUES (@pid, @batch, 1, 1, @b, @m, @hash, '{}'::jsonb);
                    """,
                    ("pid", catalogId), ("batch", batchId), ("b", brand), ("m", model), ("hash", $"ft-{stamp}"));
                // legacy 伪影行: oem_2 = OEM 编号 100% 复制 (ETL 历史伪影) — featured 统一 catalog 后不得透出
                await Exec(c, """
                    INSERT INTO public.products (oem_no_display, type, oem_2, product_name_1, is_published, updated_at)
                    VALUES (@d, 'oil', @d, 'Legacy Name1', true, now());
                    """, ("d", oemDisplay));
            }

            var controller = new PublicFeaturedController(dataSource, NullLogger());

            var result = await controller.Featured(50, CancellationToken.None);
            var ok = result.Should().BeOfType<OkObjectResult>().Subject;
            var response = ok.Value.Should().BeOfType<PublicFeaturedResponse>().Subject;
            response.Items.Should().NotBeEmpty();

            var hit = response.Items.FirstOrDefault(i => i.OemNoDisplay == oemDisplay);
            hit.Should().NotBeNull("featured 必须返回 catalog 最新产品 (id 降序, limit 50 覆盖刚插入的种子行)");
            hit!.Oem2.Should().Be("FT-OEM2-VAL", "oem2 仅来自 override, legacy oem_2 复制伪影不得透出");
            hit.ProductName1.Should().BeNull("无 override productName1 且 product_name_candidates 为空时为 null");
            hit.Type.Should().Be("oil");
            hit.D1Mm.Should().Be("95.0", "d1 从 spec_payload 经 catalog.spec_number 读取 (与搜索端点同口径)");
            hit.H1Mm.Should().Be("120");
            hit.OemBrand.Should().Be(brand, "OEM 品牌来自 catalog.xref 且剔除已删品牌");

            // GetMachineTypeSummariesAsync: 批量机型摘要 (SSR 推荐块统一 catalog)
            var loggerFactoryService = new PublicCatalogDisplayService(dataSource, NullDisplayLogger());
            var summaries = await loggerFactoryService.GetMachineTypeSummariesAsync(
                new[] { oemDisplay, $"NO_SUCH_{stamp}" }, CancellationToken.None);
            summaries.Should().ContainKey(oemDisplay);
            summaries[oemDisplay].Should().Be($"{brand} {model}");
            summaries.Should().NotContainKey($"NO_SUCH_{stamp}", "未匹配目录行的输入不进字典, 调用方回退 legacy machine_type");
        }
        finally
        {
            // 精确清理: 逆依赖序删除种子行, 不污染隔离库
            await using (var c = new NpgsqlConnection(configured))
            {
                await c.OpenAsync();
                await Exec(c, "DELETE FROM public.products WHERE oem_no_display = @d;", ("d", oemDisplay));
                await Exec(c, "DELETE FROM catalog.oem_machine_applications WHERE oem_product_id = @p;", ("p", catalogId));
                await Exec(c, "DELETE FROM catalog.oem_machine_dictionary WHERE machine_brand = @b;", ("b", brand));
                await Exec(c, "DELETE FROM catalog.oem_cross_references WHERE oem_product_id = @p;", ("p", catalogId));
                await Exec(c, "DELETE FROM catalog.oem_product_overrides WHERE oem_product_id = @p;", ("p", catalogId));
                await Exec(c, "DELETE FROM catalog.oem_products WHERE id = @p;", ("p", catalogId));
                if (batchId > 0) await Exec(c, "DELETE FROM staging.import_batches WHERE id = @b;", ("b", batchId));
            }
        }
    }

    private static Microsoft.Extensions.Logging.ILogger<PublicFeaturedController> NullLogger() =>
        Microsoft.Extensions.Logging.Abstractions.NullLogger<PublicFeaturedController>.Instance;

    private static Microsoft.Extensions.Logging.ILogger<PublicCatalogDisplayService> NullDisplayLogger() =>
        Microsoft.Extensions.Logging.Abstractions.NullLogger<PublicCatalogDisplayService>.Instance;

    private static async Task<long> Scalar<T>(NpgsqlConnection c, string sql, params (string, object?)[] args)
    {
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (n, v) in args) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }

    private static async Task Exec(NpgsqlConnection c, string sql, params (string, object?)[] args)
    {
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (var (n, v) in args) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }
}
