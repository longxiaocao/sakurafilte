using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;
using SakuraFilter.Api.Endpoints;
using SakuraFilter.Infrastructure.Data;
using Xunit;
using Xunit.Abstractions;

namespace SakuraFilter.Api.Tests.Integration;

/// <summary>
/// ADR #67 (双存储第三步阶段 C-1): OEM 3 排序/白名单管理写路径收敛到 catalog 正式层。
/// 验证: POST/PUT/DELETE/批量排序都先写 catalog.oem_cross_references + oem_cross_reference_admin，
/// 再通过 sync_public_xref 派生更新 public.cross_references 投影；xmin 冲突仍然返回 409 XREF_CONFLICT。
/// </summary>
[Trait("Category", "Integration")]
[Collection("PgSequential")]
public sealed class AdminXrefReorderCatalogConvergenceIntegrationTests : PgIntegrationTestBase
{
    private readonly ITestOutputHelper _output;

    public AdminXrefReorderCatalogConvergenceIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task PostItem_NewXref_WritesCatalogAdminAndDerivesPublicProjection()
    {
        if (!IsEnabled)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 未指向 sakurafilter_int_tests");
            return;
        }

        var oem = UniqueOem("XREFNEW");
        var brand = $"BRAND-{Guid.NewGuid():N}"[..16];
        var no3 = $"NO3-{Guid.NewGuid():N}"[..16];
        var fixture = await CreateFixtureAsync(oem, brand, no3, withCatalogXref: false, withPublicXref: false);
        await using var dataSource = new NpgsqlDataSourceBuilder(ConnectionString).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource, ConnectionString);
            var client = host.GetTestClient();

            using var response = await client.PostAsJsonAsync("/api/admin/xrefs/reorder/items", new
            {
                productId = fixture.PublicProductId,
                oemBrand = brand,
                oemNo3 = no3,
                machineType = "agriculture",
                isPublished = true
            });
            var body = await response.Content.ReadAsStringAsync();
            response.StatusCode.Should().Be(HttpStatusCode.Created, body);
            using var doc = JsonDocument.Parse(body);
            var legacyXrefId = doc.RootElement.GetProperty("id").GetInt64();
            doc.RootElement.GetProperty("sortOrder").GetInt32().Should().Be(1);
            doc.RootElement.GetProperty("rowVersion").GetUInt32().Should().BeGreaterThan(0);

            // catalog 正式层必须存在交叉号 + 管理字段（白名单/sort_order/machine_type）
            long catalogXrefId;
            await using (var conn = new NpgsqlConnection(ConnectionString))
            {
                await conn.OpenAsync();
                await using (var cmd = new NpgsqlCommand("""
                    SELECT x.id, a.is_whitelisted, a.sort_order, a.machine_type, a.is_published,
                           p.catalog_xref_id, p.is_whitelisted, p.sort_order, p.machine_type,
                           x.product_name_1, p.product_name_1
                    FROM catalog.oem_cross_references x
                    JOIN catalog.oem_cross_reference_admin a ON a.catalog_xref_id = x.id
                    JOIN public.cross_references p ON p.catalog_xref_id = x.id
                    WHERE x.oem_product_id = @cpid
                      AND x.oem_brand_key = catalog.normalize_xref_key(@brand)
                      AND x.oem_no_3_key = catalog.normalize_xref_key(@no3)
                    """, conn))
                {
                    cmd.Parameters.AddWithValue("cpid", fixture.CatalogProductId);
                    cmd.Parameters.AddWithValue("brand", brand);
                    cmd.Parameters.AddWithValue("no3", no3);
                    await using var reader = await cmd.ExecuteReaderAsync();
                    (await reader.ReadAsync()).Should().BeTrue();
                    catalogXrefId = reader.GetInt64(0);
                    reader.GetBoolean(1).Should().BeTrue("catalog 管理字段 is_whitelisted 必须为 true");
                    reader.GetInt32(2).Should().Be(1);
                    reader.GetString(3).Should().Be("agriculture");
                    reader.GetBoolean(4).Should().BeTrue();
                    reader.GetInt64(5).Should().Be(catalogXrefId, "public 投影必须回指 catalog 交叉号");
                    reader.GetBoolean(6).Should().BeTrue();
                    reader.GetInt32(7).Should().Be(1);
                    reader.GetString(8).Should().Be("agriculture");
                    // 兼容旧行为：新增交叉号回填产品名，避免派生投影把 public 名称写成 NULL
                    reader.GetString(9).Should().Be("Test Filter");
                    reader.GetString(10).Should().Be("Test Filter");
                }

                await using var pending = new NpgsqlCommand(
                    "SELECT count(*) FROM public.search_index_pending WHERE payload->>'trigger' = 'xref_item_change' AND payload->>'product_id' = @pid",
                    conn);
                pending.Parameters.AddWithValue("pid", fixture.PublicProductId.ToString());
                ((long)(await pending.ExecuteScalarAsync())!).Should().Be(1);

                await using var link = new NpgsqlCommand(
                    "SELECT id FROM public.cross_references WHERE id = @id AND catalog_xref_id = @cxid", conn);
                link.Parameters.AddWithValue("id", legacyXrefId);
                link.Parameters.AddWithValue("cxid", catalogXrefId);
                (await link.ExecuteScalarAsync()).Should().Be(legacyXrefId);
            }
        }
        finally
        {
            await CleanupFixtureAsync(fixture, oem);
        }
    }

    [Fact]
    public async Task PostItem_ExistingLegacyProjection_RoutesThroughCatalogWithoutDuplicateXref()
    {
        if (!IsEnabled)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 未指向 sakurafilter_int_tests");
            return;
        }

        var oem = UniqueOem("XREFADOPT");
        var brand = $"BRAND-{Guid.NewGuid():N}"[..16];
        var no3 = $"NO3-{Guid.NewGuid():N}"[..16];
        // catalog 已有交叉号 + public 投影行尚未建立 catalog_xref_id（模拟 036 装载的历史行）
        var fixture = await CreateFixtureAsync(oem, brand, no3, withCatalogXref: true, withPublicXref: true, linkPublicXref: false);
        await using var dataSource = new NpgsqlDataSourceBuilder(ConnectionString).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource, ConnectionString);
            var client = host.GetTestClient();

            using var response = await client.PostAsJsonAsync("/api/admin/xrefs/reorder/items", new
            {
                productId = fixture.PublicProductId,
                oemBrand = brand,
                oemNo3 = no3,
                isPublished = true
            });
            response.StatusCode.Should().Be(HttpStatusCode.Created,
                await response.Content.ReadAsStringAsync());

            await using var conn = new NpgsqlConnection(ConnectionString);
            await conn.OpenAsync();
            await using (var count = new NpgsqlCommand(
                "SELECT count(*) FROM catalog.oem_cross_references WHERE oem_product_id = @cpid AND oem_brand_key = @brand AND oem_no_3_key = @no3", conn))
            {
                count.Parameters.AddWithValue("cpid", fixture.CatalogProductId);
                count.Parameters.AddWithValue("brand", brand);
                count.Parameters.AddWithValue("no3", no3);
                ((long)(await count.ExecuteScalarAsync())!).Should().Be(1, "历史投影行必须被收编到已有 catalog 交叉号，不能重复插入");
            }
            await using (var check = new NpgsqlCommand("""
                SELECT p.catalog_xref_id, p.is_whitelisted, p.sort_order, a.is_whitelisted, a.sort_order
                FROM public.cross_references p
                JOIN catalog.oem_cross_reference_admin a ON a.catalog_xref_id = p.catalog_xref_id
                WHERE p.id = @id
                """, conn))
            {
                check.Parameters.AddWithValue("id", fixture.PublicXrefId);
                await using var reader = await check.ExecuteReaderAsync();
                (await reader.ReadAsync()).Should().BeTrue();
                reader.GetInt64(0).Should().Be(fixture.CatalogXrefId);
                reader.GetBoolean(1).Should().BeTrue();
                reader.GetBoolean(3).Should().BeTrue();
                reader.GetInt32(4).Should().Be(reader.GetInt32(2));
            }
        }
        finally
        {
            await CleanupFixtureAsync(fixture, oem);
        }
    }

    [Fact]
    public async Task PutItem_ChecksXminAndUpdatesCatalogThenPublicProjection()
    {
        if (!IsEnabled)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 未指向 sakurafilter_int_tests");
            return;
        }

        var oem = UniqueOem("XREFPUT");
        var brand = $"BRAND-{Guid.NewGuid():N}"[..16];
        var no3 = $"NO3-{Guid.NewGuid():N}"[..16];
        var fixture = await CreateFixtureAsync(oem, brand, no3, withCatalogXref: true, withPublicXref: true, linkPublicXref: true);
        await using var dataSource = new NpgsqlDataSourceBuilder(ConnectionString).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource, ConnectionString);
            var client = host.GetTestClient();

            var rowVersion = await ReadXminAsync(fixture.PublicXrefId);

            // 陈旧 rowVersion → 409 XREF_CONFLICT 且 catalog 不变
            using (var conflict = await client.PutAsJsonAsync($"/api/admin/xrefs/reorder/items/{fixture.PublicXrefId}", new
            {
                oemNo3 = no3 + "-X",
                machineType = "commercial",
                isPublished = false,
                rowVersion = rowVersion + 1
            }))
            {
                var conflictBody = await conflict.Content.ReadAsStringAsync();
                conflict.StatusCode.Should().Be(HttpStatusCode.Conflict, conflictBody);
                conflictBody.Should().Contain("XREF_CONFLICT");
            }
            await using (var verify = new NpgsqlConnection(ConnectionString))
            {
                await verify.OpenAsync();
                await using var cmd = new NpgsqlCommand(
                    "SELECT oem_no_3 FROM catalog.oem_cross_references WHERE id = @id", verify);
                cmd.Parameters.AddWithValue("id", fixture.CatalogXrefId);
                ((string)(await cmd.ExecuteScalarAsync())!).Should().Be(no3, "冲突回滚后 catalog 不得被修改");
            }

            var newNo3 = no3 + "-EDIT";
            using (var ok = await client.PutAsJsonAsync($"/api/admin/xrefs/reorder/items/{fixture.PublicXrefId}", new
            {
                oemNo3 = newNo3,
                machineType = "industrial",
                isPublished = false,
                rowVersion
            }))
            {
                var okBody = await ok.Content.ReadAsStringAsync();
                ok.StatusCode.Should().Be(HttpStatusCode.OK, okBody);
                using var doc = JsonDocument.Parse(okBody);
                doc.RootElement.GetProperty("rowVersion").GetUInt32().Should().NotBe(rowVersion);
            }

            await using var conn = new NpgsqlConnection(ConnectionString);
            await conn.OpenAsync();
            await using (var catalog = new NpgsqlCommand("""
                SELECT x.oem_no_3, a.is_published, a.machine_type
                FROM catalog.oem_cross_references x
                JOIN catalog.oem_cross_reference_admin a ON a.catalog_xref_id = x.id
                WHERE x.id = @id
                """, conn))
            {
                catalog.Parameters.AddWithValue("id", fixture.CatalogXrefId);
                await using var reader = await catalog.ExecuteReaderAsync();
                (await reader.ReadAsync()).Should().BeTrue();
                reader.GetString(0).Should().Be(newNo3);
                reader.GetBoolean(1).Should().BeFalse();
                reader.GetString(2).Should().Be("industrial");
            }
            await using (var projection = new NpgsqlCommand(
                "SELECT oem_no_3, is_published, machine_type FROM public.cross_references WHERE id = @id", conn))
            {
                projection.Parameters.AddWithValue("id", fixture.PublicXrefId);
                await using var reader = await projection.ExecuteReaderAsync();
                (await reader.ReadAsync()).Should().BeTrue();
                reader.GetString(0).Should().Be(newNo3);
                reader.GetBoolean(1).Should().BeFalse();
                reader.GetString(2).Should().Be("industrial");
            }
        }
        finally
        {
            await CleanupFixtureAsync(fixture, oem);
        }
    }

    [Fact]
    public async Task BatchSortAndDelete_MirrorCatalogAndPublic_AndRejectStaleXmin()
    {
        if (!IsEnabled)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 未指向 sakurafilter_int_tests");
            return;
        }

        var oem1 = UniqueOem("XREFSORT1");
        var oem2 = UniqueOem("XREFSORT2");
        var brand = $"BRAND-{Guid.NewGuid():N}"[..16];
        var no3a = $"NO3A-{Guid.NewGuid():N}"[..16];
        var no3b = $"NO3B-{Guid.NewGuid():N}"[..16];
        var f1 = await CreateFixtureAsync(oem1, brand, no3a, withCatalogXref: true, withPublicXref: true, linkPublicXref: true);
        var f2 = await CreateFixtureAsync(oem2, brand, no3b, withCatalogXref: true, withPublicXref: true, linkPublicXref: true);
        await using var dataSource = new NpgsqlDataSourceBuilder(ConnectionString).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource, ConnectionString);
            var client = host.GetTestClient();

            foreach (var (fid, no3) in new[] { (f1, no3a), (f2, no3b) })
            {
                using var add = await client.PostAsJsonAsync("/api/admin/xrefs/reorder/items", new
                {
                    productId = fid.PublicProductId,
                    oemBrand = brand,
                    oemNo3 = no3,
                    isPublished = true
                });
                add.StatusCode.Should().Be(HttpStatusCode.Created, await add.Content.ReadAsStringAsync());
            }

            var rv1 = await ReadXminAsync(f1.PublicXrefId);
            var rv2 = await ReadXminAsync(f2.PublicXrefId);
            var stale = rv1 + 12345;

            // 陈旧 rowVersion 批量排序 → 409 且整个事务回滚
            using (var conflict = await client.PostAsJsonAsync("/api/admin/xrefs/reorder", new
            {
                oemBrand = brand,
                items = new[]
                {
                    new { id = f1.PublicXrefId, oemNo3 = no3a, sortOrder = 20, rowVersion = stale },
                    new { id = f2.PublicXrefId, oemNo3 = no3b, sortOrder = 10, rowVersion = rv2 }
                }
            }))
            {
                conflict.StatusCode.Should().Be(HttpStatusCode.Conflict, await conflict.Content.ReadAsStringAsync());
            }
            await AssertSortOrderAsync(f1, 1, f2, 2, brand);

            // 最新 rowVersion 批量排序 → catalog 管理字段与 public 投影同步更新
            using (var sorted = await client.PostAsJsonAsync("/api/admin/xrefs/reorder", new
            {
                oemBrand = brand,
                items = new[]
                {
                    new { id = f1.PublicXrefId, oemNo3 = no3a, sortOrder = 20, rowVersion = rv1 },
                    new { id = f2.PublicXrefId, oemNo3 = no3b, sortOrder = 10, rowVersion = rv2 }
                }
            }))
            {
                sorted.StatusCode.Should().Be(HttpStatusCode.OK, await sorted.Content.ReadAsStringAsync());
            }
            await AssertSortOrderAsync(f1, 20, f2, 10, brand);

            // 删除白名单：catalog 管理字段 is_whitelisted=false/sort_order=0 + public 投影同步
            var rv1After = await ReadXminAsync(f1.PublicXrefId);
            using (var del = await client.DeleteAsync(
                $"/api/admin/xrefs/reorder/items/{f1.PublicXrefId}?rowVersion={rv1After}"))
            {
                del.StatusCode.Should().Be(HttpStatusCode.OK, await del.Content.ReadAsStringAsync());
            }
            await using var conn = new NpgsqlConnection(ConnectionString);
            await conn.OpenAsync();
            await using (var admin = new NpgsqlCommand(
                "SELECT is_whitelisted, sort_order FROM catalog.oem_cross_reference_admin WHERE catalog_xref_id = @cxid", conn))
            {
                admin.Parameters.AddWithValue("cxid", f1.CatalogXrefId);
                await using var reader = await admin.ExecuteReaderAsync();
                (await reader.ReadAsync()).Should().BeTrue();
                reader.GetBoolean(0).Should().BeFalse();
                reader.GetInt32(1).Should().Be(0);
            }
            await using (var proj = new NpgsqlCommand(
                "SELECT is_whitelisted, sort_order FROM public.cross_references WHERE id = @id", conn))
            {
                proj.Parameters.AddWithValue("id", f1.PublicXrefId);
                await using var reader = await proj.ExecuteReaderAsync();
                (await reader.ReadAsync()).Should().BeTrue();
                reader.GetBoolean(0).Should().BeFalse();
                reader.GetInt32(1).Should().Be(0);
            }
        }
        finally
        {
            await CleanupFixtureAsync(f1, oem1);
            await CleanupFixtureAsync(f2, oem2);
        }
    }

    private async Task AssertSortOrderAsync(Fixture a, int expectedA, Fixture b, int expectedB, string brand)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("""
            SELECT x.id, a.sort_order, p.sort_order
            FROM catalog.oem_cross_references x
            JOIN catalog.oem_cross_reference_admin a ON a.catalog_xref_id = x.id
            JOIN public.cross_references p ON p.catalog_xref_id = x.id
            WHERE x.oem_brand_key = @brand AND x.id = ANY(@ids)
            ORDER BY x.id
            """, conn);
        cmd.Parameters.AddWithValue("brand", brand);
        cmd.Parameters.AddWithValue("ids", new[] { a.CatalogXrefId, b.CatalogXrefId });
        var map = new Dictionary<long, (int AdminSort, int PublicSort)>();
        await using (var reader = await cmd.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync())
                map[reader.GetInt64(0)] = (reader.GetInt32(1), reader.GetInt32(2));
        }
        map[a.CatalogXrefId].AdminSort.Should().Be(expectedA);
        map[a.CatalogXrefId].PublicSort.Should().Be(expectedA);
        map[b.CatalogXrefId].AdminSort.Should().Be(expectedB);
        map[b.CatalogXrefId].PublicSort.Should().Be(expectedB);
    }

    private async Task<uint> ReadXminAsync(long publicXrefId)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand("SELECT xmin::text FROM public.cross_references WHERE id = @id", conn);
        cmd.Parameters.AddWithValue("id", publicXrefId);
        return uint.Parse((string)(await cmd.ExecuteScalarAsync())!);
    }

    private sealed record Fixture(long CatalogProductId, long PublicProductId, long CatalogXrefId, long PublicXrefId, string Brand, string No3);

    private static string UniqueOem(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..24];

    private async Task<Fixture> CreateFixtureAsync(
        string oem, string brand, string no3,
        bool withCatalogXref, bool withPublicXref, bool linkPublicXref = false)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        // 本组测试依赖 __manual_admin__ 持久种子批次; 清库或全新隔离库后幂等自建, 避免依赖外部残留数据。
        await using (var seed = new NpgsqlCommand("""
            INSERT INTO staging.import_batches (status, specs_file_name)
            SELECT 'completed', '__manual_admin__'
            WHERE NOT EXISTS (SELECT 1 FROM staging.import_batches WHERE specs_file_name = '__manual_admin__')
            """, conn))
        {
            await seed.ExecuteNonQueryAsync();
        }
        long catalogProductId;
        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO catalog.oem_products (oem_no_1_normalized, oem_no_1_display, spec_payload, source_batch_id)
            SELECT @oem, @oem, '{}'::jsonb, id FROM staging.import_batches
            WHERE specs_file_name = '__manual_admin__' ORDER BY id LIMIT 1
            RETURNING id
            """, conn))
        {
            cmd.Parameters.AddWithValue("oem", oem);
            catalogProductId = (long)(await cmd.ExecuteScalarAsync())!;
        }

        long publicProductId;
        await using (var cmd = new NpgsqlCommand("""
            INSERT INTO public.products
                (oem_no_normalized, oem_no_display, product_name_1, type, mr_1, updated_at, catalog_product_id)
            VALUES (@oemNorm, @oemDisp, 'Test Filter', 'oil', @mr1, now(), @cpid)
            RETURNING id
            """, conn))
        {
            cmd.Parameters.AddWithValue("oemNorm", oem);
            cmd.Parameters.AddWithValue("oemDisp", oem);
            cmd.Parameters.AddWithValue("mr1", "T-" + Guid.NewGuid().ToString("N")[..16].ToUpperInvariant());
            cmd.Parameters.AddWithValue("cpid", catalogProductId);
            publicProductId = (long)(await cmd.ExecuteScalarAsync())!;
        }

        long catalogXrefId = 0;
        if (withCatalogXref)
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO catalog.oem_cross_references
                    (oem_product_id, source_batch_id, product_name_key, product_name_1,
                     oem_brand_key, oem_brand, oem_no_3_key, oem_no_3, source_row_nos, merged_source_row_count)
                SELECT @cpid, id, 'TEST FILTER', 'Test Filter', @brand, @brand, @no3, @no3, ARRAY[1], 1
                FROM staging.import_batches WHERE specs_file_name = '__manual_admin__' ORDER BY id LIMIT 1
                RETURNING id
                """, conn);
            cmd.Parameters.AddWithValue("cpid", catalogProductId);
            cmd.Parameters.AddWithValue("brand", brand);
            cmd.Parameters.AddWithValue("no3", no3);
            catalogXrefId = (long)(await cmd.ExecuteScalarAsync())!;
        }

        long publicXrefId = 0;
        if (withPublicXref)
        {
            await using var cmd = new NpgsqlCommand("""
                INSERT INTO public.cross_references
                    (product_id, product_name_1, oem_brand, oem_no_3, created_at, is_published, sort_order, is_whitelisted, catalog_xref_id)
                VALUES (@pid, 'Test Filter', @brand, @no3, now(), true, 0, false, @cxid)
                RETURNING id
                """, conn);
            cmd.Parameters.AddWithValue("pid", publicProductId);
            cmd.Parameters.AddWithValue("brand", brand);
            cmd.Parameters.AddWithValue("no3", no3);
            cmd.Parameters.AddWithValue("cxid", (object?)(linkPublicXref && catalogXrefId > 0 ? catalogXrefId : null) ?? DBNull.Value);
            publicXrefId = (long)(await cmd.ExecuteScalarAsync())!;
        }

        return new Fixture(catalogProductId, publicProductId, catalogXrefId, publicXrefId, brand, no3);
    }

    private async Task CleanupFixtureAsync(Fixture fixture, string oem)
    {
        await using var conn = new NpgsqlConnection(ConnectionString);
        await conn.OpenAsync();
        await using (var pending = new NpgsqlCommand(
            "DELETE FROM public.search_index_pending WHERE payload->>'product_id' = @pid", conn))
        {
            pending.Parameters.AddWithValue("pid", fixture.PublicProductId.ToString());
            await pending.ExecuteNonQueryAsync();
        }
        await using (var cp = new NpgsqlCommand("DELETE FROM catalog.oem_products WHERE id = @cpid", conn))
        {
            cp.Parameters.AddWithValue("cpid", fixture.CatalogProductId);
            await cp.ExecuteNonQueryAsync();
        }
        await using (var pp = new NpgsqlCommand(
            "DELETE FROM public.products WHERE id = @pid OR oem_no_display = @oem", conn))
        {
            pp.Parameters.AddWithValue("pid", fixture.PublicProductId);
            pp.Parameters.AddWithValue("oem", oem);
            await pp.ExecuteNonQueryAsync();
        }
    }

    private static async Task<IHost> CreateHostAsync(NpgsqlDataSource dataSource, string connectionString) =>
        await new HostBuilder()
            .ConfigureWebHost(webBuilder =>
            {
                webBuilder.UseTestServer();
                webBuilder.ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddDbContext<ProductDbContext>(opt => opt.UseNpgsql(connectionString));
                    services.AddMemoryCache();
                    services.AddLogging();
                    services.AddSingleton(dataSource);
                    services.AddAuthentication("AuthenticatedTest")
                        .AddScheme<AuthenticationSchemeOptions, AuthenticatedAuthHandler>("AuthenticatedTest", _ => { });
                    services.AddAuthorization(options =>
                    {
                        options.AddPolicy("ReadOnly", policy => policy.RequireAuthenticatedUser());
                        options.AddPolicy("Operator", policy => policy.RequireAuthenticatedUser());
                        options.AddPolicy("Admin", policy => policy.RequireAuthenticatedUser());
                    });
                });
                webBuilder.Configure(app =>
                {
                    app.UseRouting();
                    app.UseAuthentication();
                    app.UseAuthorization();
                    app.UseEndpoints(endpoints => endpoints.MapAdminXrefReorderEndpoints());
                });
            })
            .StartAsync();

    private sealed class AuthenticatedAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public AuthenticatedAuthHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
            ILoggerFactory logger, UrlEncoder encoder) : base(options, logger, encoder) { }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "test")], Scheme.Name);
            var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(ticket));
        }
    }
}
