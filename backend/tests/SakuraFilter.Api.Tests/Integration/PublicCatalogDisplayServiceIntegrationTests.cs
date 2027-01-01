using FluentAssertions;
using Npgsql;
using SakuraFilter.Api.Services;
using Xunit;
using Xunit.Abstractions;

namespace SakuraFilter.Api.Tests.Integration;

/// <summary>
/// ADR #99: SSR 详情页 catalog 口径取数服务 — 与公开 SPA (GET /api/public/oem-catalog/products/{oem}) 单一数据路径。
/// 验证: oem2 仅来自 override (legacy oem_2 伪影不再透出)、规格别名读取、productName2 覆盖优先级、
///       交叉引用/机型应用聚合、未匹配 legacy 行返回 null (回退 legacy 显示)。
/// </summary>
[Trait("Category", "Integration")]
[Collection("PgSequential")]
public sealed class PublicCatalogDisplayServiceIntegrationTests
{
    private readonly ITestOutputHelper _output;

    public PublicCatalogDisplayServiceIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task GetByOemDisplayAsync_ReturnsCatalogOverrideSemantics_AndNullForUnmatched()
    {
        var configured = Environment.GetEnvironmentVariable("PG_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(configured) ||
            new NpgsqlConnectionStringBuilder(configured).Database != "sakurafilter_int_tests")
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 未指向 sakurafilter_int_tests");
            return;
        }

        var stamp = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var oemDisplay = $"SSRTST {stamp}";           // legacy 显示值 (含空格)
        var brand = $"SSR Brand {stamp}";
        var model = $"SSR Model {stamp}";
        long batchId = 0, catalogId = 0;

        await using var dataSource = new NpgsqlDataSourceBuilder(configured).Build();
        try
        {
            // ---- 种子: staging 批次 → catalog 产品/override/xref/机型 → legacy 行 (oem_2 复制伪影) ----
            await using (var c = new NpgsqlConnection(configured))
            {
                await c.OpenAsync();
                batchId = await Scalar<long>(c, "INSERT INTO staging.import_batches DEFAULT VALUES RETURNING id;");
                catalogId = await Scalar<long>(c, """
                    INSERT INTO catalog.oem_products (oem_no_1_normalized, oem_no_1_display, spec_payload, product_category, source_batch_id)
                    VALUES (@d, @d, @specs::jsonb, 'oil', @batch) RETURNING id;
                    """,
                    ("d", oemDisplay), ("batch", batchId),
                    ("specs", """{"d1":"79.0 mm","h1":90,"no_check_valves":"2","remark":"SSR remark"}"""));
                await Exec(c, """
                    INSERT INTO catalog.oem_product_overrides (oem_product_id, override_values, updated_by)
                    VALUES (@pid, @ov::jsonb, 'ssr-test');
                    """,
                    ("pid", catalogId),
                    ("ov", """{"oem2":"SSR-OEM2-VAL","d2":"76.5","productName2":"SSR Name2"}"""));
                await Exec(c, """
                    INSERT INTO catalog.oem_cross_references
                        (oem_product_id, source_batch_id, product_name_key, product_name_1, oem_brand_key, oem_brand, oem_no_3_key, oem_no_3, source_row_nos, merged_source_row_count)
                    VALUES (@pid, @batch, @pk, 'SSR Filter', @bk, @b, @nk, @n, ARRAY[1]::integer[], 1);
                    """,
                    ("pid", catalogId), ("batch", batchId),
                    ("pk", $"SSRFILTER{stamp}"), ("bk", $"SSRBRAND{stamp}"), ("b", brand),
                    ("nk", $"SSR999{stamp}"), ("n", $"SSR999{stamp}"));
                var dictId = await Scalar<long>(c, """
                    INSERT INTO catalog.oem_machine_dictionary
                        (source_batch_id, machine_brand, machine_model, machine_category, oem_product_count, application_row_count, first_seen_at, last_seen_at, is_enabled)
                    VALUES (@batch, @b, @m, 'engine', 1, 1, now(), now(), true) RETURNING id;
                    """, ("batch", batchId), ("b", brand), ("m", model));
                await Exec(c, """
                    INSERT INTO catalog.oem_machine_applications
                        (oem_product_id, source_batch_id, source_application_id, source_row_no, machine_brand, machine_model, product_name_2, row_hash, raw_payload)
                    VALUES (@pid, @batch, 1, 1, @b, @m, 'SSR App Name2', @hash, '{}'::jsonb);
                    """,
                    ("pid", catalogId), ("batch", batchId), ("b", brand), ("m", model),
                    ("hash", $"ssr-{stamp}"));
                await Exec(c, """
                    INSERT INTO public.products (oem_no_display, type, oem_2, product_name_1, is_published, updated_at)
                    VALUES (@d, 'oil', @d, 'Legacy Name1', true, now());
                    """, ("d", oemDisplay));
            }

            var logger = new Microsoft.Extensions.Logging.Abstractions.NullLogger<PublicCatalogDisplayService>();
            var service = new PublicCatalogDisplayService(dataSource, logger);

            var data = await service.GetByOemDisplayAsync(oemDisplay, CancellationToken.None);
            data.Should().NotBeNull("legacy 显示值经 normalize 后必须匹配 catalog oem_key");
            data!.CatalogId.Should().Be(catalogId);
            data.OemNo1Display.Should().Be(oemDisplay);
            data.Oem2.Should().Be("SSR-OEM2-VAL", "oem2 仅来自 override (legacy 100% 复制伪影必须被覆盖为 null/override 值)");
            data.ProductName2.Should().Be("SSR Name2", "override productName2 优先于机型应用 product_name_2");
            data.Type.Should().Be("oil");
            data.Remark.Should().Be("SSR remark");
            data.MachineApplicationCount.Should().Be(1);
            data.MachineApplications.Should().ContainSingle();
            data.MachineApplications[0].MachineBrand.Should().Be(brand);
            data.MachineApplications[0].MachineModel.Should().Be(model);
            data.CrossReferences.Should().ContainSingle();
            data.CrossReferences[0].OemNo3.Should().Be($"SSR999{stamp}");
            data.CrossReferences[0].IsPublished.Should().BeTrue();

            // 与公开 SPA 详情端点同口径的规格别名读取
            CatalogSpecJson.SpecNumberAny(data.Specs, "d1").Should().Be(79.0m, "『79.0 mm』字符串取首个数字");
            CatalogSpecJson.SpecNumberAny(data.Specs, "d2").Should().Be(76.5m, "override d2 合并进 spec_payload");
            CatalogSpecJson.SpecNumberAny(data.Specs, "h1").Should().Be(90m);
            CatalogSpecJson.SpecIntAny(data.Specs, "no_check_valves").Should().Be(2);

            // 未匹配 → null (调用方回退 legacy 显示)
            var missing = await service.GetByOemDisplayAsync($"NO_SUCH_{stamp}", CancellationToken.None);
            missing.Should().BeNull();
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
