using FluentAssertions;
using Npgsql;
using SakuraFilter.Api.Services;
using Xunit;
using Xunit.Abstractions;

namespace SakuraFilter.Api.Tests.Integration;

/// <summary>
/// ADR #101: SSR「同 MR.1 其他 OEM 3」推荐块锚点与数据源 catalog 化。
/// 验证:
///   1. 无 catalog.oem_mr1_mappings 时以 catalog.oem_products.id 为锚 (与 legacy mr_1 1:1 等价),
///      完全不依赖 public.products.mr_1 / public.cross_references;
///   2. catalog.oem_cross_reference_admin 可见性/排序生效, 软删品牌剔除;
///   3. 显式 catalog MR.1 映射存在时按映射取锚, 且 override 产品名进入推荐条目供 SEO URL 使用。
/// </summary>
[Trait("Category", "Integration")]
[Collection("PgSequential")]
public sealed class SiblingRecommendationsCatalogIntegrationTests
{
    private readonly ITestOutputHelper _output;

    public SiblingRecommendationsCatalogIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task GetSiblingRecommendationsAsync_UsesCatalogAnchor_AndAdminVisibility()
    {
        var configured = Environment.GetEnvironmentVariable("PG_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(configured) ||
            new NpgsqlConnectionStringBuilder(configured).Database != "sakurafilter_int_tests")
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 未指向 sakurafilter_int_tests");
            return;
        }

        var stamp = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var oem1 = $"SIB {stamp}";
        var brandA = $"SIBBRAND A{stamp}";
        var brandB = $"SIBBRAND B{stamp}";
        var brandDeleted = $"SIBBRAND D{stamp}";
        long batchId = 0, catalogId = 0;
        var xrefIds = new List<long>();

        await using var dataSource = new NpgsqlDataSourceBuilder(configured).Build();
        try
        {
            await using (var c = new NpgsqlConnection(configured))
            {
                await c.OpenAsync();
                batchId = await Scalar<long>(c, "INSERT INTO staging.import_batches DEFAULT VALUES RETURNING id;");
                catalogId = await Scalar<long>(c, """
                    INSERT INTO catalog.oem_products (oem_no_1_normalized, oem_no_1_display, product_name_candidates, source_batch_id)
                    VALUES (@d, @d, '["Catalog Filter"]'::jsonb, @batch) RETURNING id;
                    """, ("d", oem1), ("batch", batchId));
                await Exec(c, """
                    INSERT INTO catalog.oem_product_overrides (oem_product_id, override_values, updated_by)
                    VALUES (@p, '{"productName1":"Override Filter","productName2":"Override Name2"}'::jsonb, 'sib-test');
                    """, ("p", catalogId));

                // 品牌字典 (全站唯一): A 排前, B 排后, D 软删
                await Exec(c, "INSERT INTO public.xref_oem_brand (brand, sort_order) VALUES (@b, 10);", ("b", brandA));
                await Exec(c, "INSERT INTO public.xref_oem_brand (brand, sort_order) VALUES (@b, 20);", ("b", brandB));
                await Exec(c, "INSERT INTO public.xref_oem_brand (brand, sort_order, deleted_at) VALUES (@b, 5, now());", ("b", brandDeleted));

                xrefIds.Add(await InsertXref(c, catalogId, batchId, stamp, brandA, $"SIB-A{stamp}"));
                xrefIds.Add(await InsertXref(c, catalogId, batchId, stamp, brandB, $"SIB-B{stamp}"));
                xrefIds.Add(await InsertXref(c, catalogId, batchId, stamp, brandDeleted, $"SIB-D{stamp}"));
                var hiddenId = await InsertXref(c, catalogId, batchId, stamp, brandA, $"SIB-HIDDEN{stamp}");
                await Exec(c, """
                    INSERT INTO catalog.oem_cross_reference_admin (catalog_xref_id, is_published, is_discontinued, sort_order)
                    VALUES (@x, false, false, 0);
                    """, ("x", hiddenId));
                xrefIds.Add(hiddenId);

                // legacy 行故意给完全不同的 mr_1, 证明推荐块不再读 legacy 分组锚点
                await Exec(c, "INSERT INTO public.products (oem_no_display, mr_1, type, is_published, updated_at) VALUES (@d, 'UNRELATEDMR', 'oil', true, now());", ("d", oem1));
            }

            var service = new PublicCatalogDisplayService(dataSource,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<PublicCatalogDisplayService>.Instance);

            var items = await service.GetSiblingRecommendationsAsync(catalogId, oem1, 50, CancellationToken.None);

            items.Should().HaveCount(2, "软删品牌与 catalog admin 下架的 xref 必须排除");
            items[0].OemBrand.Should().Be(brandA);
            items[0].OemNo3.Should().Be($"SIB-A{stamp}");
            items[0].ProductName1.Should().Be("Override Filter", "产品名按 catalog override 优先, 与 SPA 详情同源");
            items[0].ProductName2.Should().Be("Override Name2");
            items[0].SortOrder.Should().Be(0);
            items[1].OemBrand.Should().Be(brandB);
            items[1].OemNo3.Should().Be($"SIB-B{stamp}");

            // limit 生效
            var limited = await service.GetSiblingRecommendationsAsync(catalogId, oem1, 1, CancellationToken.None);
            limited.Should().ContainSingle();
            limited[0].OemNo3.Should().Be($"SIB-A{stamp}");

            // 显式 catalog MR.1 映射 (无 legacy 行也可作为锚点)
            await using (var c = new NpgsqlConnection(configured))
            {
                await c.OpenAsync();
                await Exec(c, """
                    INSERT INTO catalog.oem_mr1_mappings (oem_product_id, mr1, assigned_by, change_reason)
                    VALUES (@p, @mr1, 'sib-test', 'integration');
                    """, ("p", catalogId), ("mr1", $"SIBM_{stamp}"));
            }
            var withMapping = await service.GetSiblingRecommendationsAsync(catalogId, oem1, 50, CancellationToken.None);
            withMapping.Should().HaveCount(2, "显式 MR.1 映射存在时仍解析出同组 catalog 交叉引用");
        }
        finally
        {
            await using (var c = new NpgsqlConnection(configured))
            {
                await c.OpenAsync();
                await Exec(c, "DELETE FROM catalog.oem_mr1_mappings WHERE oem_product_id = @p;", ("p", catalogId));
                await Exec(c, "DELETE FROM catalog.oem_cross_reference_admin WHERE catalog_xref_id = ANY(@xs::bigint[]);", ("xs", xrefIds.ToArray()));
                await Exec(c, "DELETE FROM catalog.oem_cross_references WHERE oem_product_id = @p;", ("p", catalogId));
                await Exec(c, "DELETE FROM catalog.oem_product_overrides WHERE oem_product_id = @p;", ("p", catalogId));
                await Exec(c, "DELETE FROM catalog.oem_products WHERE id = @p;", ("p", catalogId));
                await Exec(c, "DELETE FROM public.products WHERE oem_no_display = @d;", ("d", oem1));
                await Exec(c, "DELETE FROM public.xref_oem_brand WHERE brand IN (@a, @b, @d);", ("a", brandA), ("b", brandB), ("d", brandDeleted));
                if (batchId > 0) await Exec(c, "DELETE FROM staging.import_batches WHERE id = @b;", ("b", batchId));
            }
        }
    }

    private static async Task<long> InsertXref(
        NpgsqlConnection c, long catalogId, long batchId, string stamp, string brand, string oem3)
    {
        return await Scalar<long>(c, """
            INSERT INTO catalog.oem_cross_references
                (oem_product_id, source_batch_id, product_name_key, product_name_1, oem_brand_key, oem_brand, oem_no_3_key, oem_no_3, source_row_nos, merged_source_row_count)
            VALUES (@p, @batch, @pk, 'SIB Filter', @bk, @b, @nk, @n, ARRAY[1]::integer[], 1) RETURNING id;
            """,
            ("p", catalogId), ("batch", batchId), ("pk", $"SIBFILTER{stamp}"),
            ("bk", brand.ToUpperInvariant()), ("b", brand),
            ("nk", oem3.ToUpperInvariant()), ("n", oem3));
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
