using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Npgsql;
using SakuraFilter.Api.Endpoints;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.Interfaces;
using Xunit;
using Xunit.Abstractions;

namespace SakuraFilter.Api.Tests.Integration;

[Trait("Category", "Integration")]
[Collection("PgSequential")]
public sealed class AdminOemCatalogProductManagementIntegrationTests
{
    private readonly ITestOutputHelper _output;
    private readonly string? _connectionString;

    public AdminOemCatalogProductManagementIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
        var configured = Environment.GetEnvironmentVariable("PG_TEST_CONNECTION_STRING");
        if (!string.IsNullOrWhiteSpace(configured)
            && new NpgsqlConnectionStringBuilder(configured).Database == "sakurafilter_int_tests")
            _connectionString = configured;
    }

    [Fact]
    public void ProductManagementItemsSql_PaginatesBeforeOemAggregations()
    {
        var builder = typeof(AdminOemCatalogEndpoints).GetMethod(
            "BuildProductManagementItemsSql",
            BindingFlags.NonPublic | BindingFlags.Static);

        builder.Should().NotBeNull();
        var sql = (string)builder!.Invoke(null, ["FROM catalog.oem_products p WHERE TRUE"])!;

        var pageLimitPosition = sql.IndexOf("LIMIT @limit OFFSET @offset", StringComparison.Ordinal);
        var aggregationPosition = sql.IndexOf("string_agg", StringComparison.Ordinal);

        sql.Should().Contain("WITH page AS MATERIALIZED");
        pageLimitPosition.Should().BeGreaterThanOrEqualTo(0);
        aggregationPosition.Should().BeGreaterThan(pageLimitPosition);
    }

    [Fact]
    public async Task ProductManagement_FiltersD4AndH4AndReturnsParsedValues()
    {
        if (_connectionString is null)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests");
            return;
        }

        var oemNo1 = $"FILTER-{Guid.NewGuid():N}"[..20];
        var batchId = await CreateFixtureAsync(oemNo1);
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource);
            var client = host.GetTestClient();

            using var d4Response = await client.GetAsync(
                "/api/admin/oem-catalog/product-management?d4=42&sizeTolerance=1&page=1&pageSize=50");
            d4Response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var d4Body = JsonDocument.Parse(await d4Response.Content.ReadAsStringAsync());
            d4Body.RootElement.GetProperty("total").GetInt64().Should().Be(1);
            var d4Item = d4Body.RootElement.GetProperty("items").EnumerateArray()
                .Single(item => item.GetProperty("oemNoDisplay").GetString() == oemNo1);
            d4Item.GetProperty("d4Mm").GetDecimal().Should().Be(42m);

            using var h4Response = await client.GetAsync(
                "/api/admin/oem-catalog/product-management?h4=55&sizeTolerance=1&page=1&pageSize=50");
            h4Response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var h4Body = JsonDocument.Parse(await h4Response.Content.ReadAsStringAsync());
            h4Body.RootElement.GetProperty("total").GetInt64().Should().Be(1);
            var h4Item = h4Body.RootElement.GetProperty("items").EnumerateArray()
                .Single(item => item.GetProperty("oemNoDisplay").GetString() == oemNo1);
            h4Item.GetProperty("h4Mm").GetDecimal().Should().Be(55m);

            using var mediaModelResponse = await client.GetAsync(
                "/api/admin/oem-catalog/product-management?mediaModel=element-22&page=1&pageSize=50");
            mediaModelResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            using var mediaModelBody = JsonDocument.Parse(await mediaModelResponse.Content.ReadAsStringAsync());
            mediaModelBody.RootElement.GetProperty("total").GetInt64().Should().Be(1);
            var mediaModelItem = mediaModelBody.RootElement.GetProperty("items").EnumerateArray()
                .Single(item => item.GetProperty("oemNoDisplay").GetString() == oemNo1);
            mediaModelItem.GetProperty("mediaModel").GetString().Should().Be("Element-22");

            using var outsideTolerance = await client.GetAsync(
                "/api/admin/oem-catalog/product-management?d4=40&sizeTolerance=1&page=1&pageSize=50");
            using var outsideBody = JsonDocument.Parse(await outsideTolerance.Content.ReadAsStringAsync());
            outsideBody.RootElement.GetProperty("items").EnumerateArray()
                .Should().NotContain(item => item.GetProperty("oemNoDisplay").GetString() == oemNo1);
        }
        finally
        {
            await DeleteFixtureAsync(oemNo1, batchId);
        }
    }

    [Fact]
    public async Task ProductManagementTypeahead_ReturnsSpecCandidateIgnoringPunctuation()
    {
        if (_connectionString is null)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests");
            return;
        }

        var oemNo1 = $"FILTER-{Guid.NewGuid():N}"[..20];
        var batchId = await CreateFixtureAsync(oemNo1);
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource);
            using var response = await host.GetTestClient().GetAsync(
                "/api/admin/oem-catalog/product-management/typeahead?field=mediaModel&q=element-22");
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            body.RootElement.GetProperty("items").EnumerateArray()
                .Select(item => item.GetString()).Should().Contain("Element-22");
        }
        finally
        {
            await DeleteFixtureAsync(oemNo1, batchId);
        }
    }

    [Fact]
    public async Task ProductManagementTypeahead_PrioritizesPrefixCandidatesAcrossCatalogFields()
    {
        if (_connectionString is null)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests");
            return;
        }

        var oemNo1 = $"TYPEAHEAD-{Guid.NewGuid():N}"[..20];
        var batchId = await CreateFixtureAsync(oemNo1);
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        try
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            await InsertTypeaheadFixturesAsync(connection, transaction, oemNo1, batchId);
            await transaction.CommitAsync();

            using var host = await CreateHostAsync(dataSource);
            var client = host.GetTestClient();

            using var brandResponse = await client.GetAsync("/api/admin/oem-catalog/product-management/typeahead?field=oemBrand&q=zzq");
            brandResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            using var brandBody = JsonDocument.Parse(await brandResponse.Content.ReadAsStringAsync());
            var brands = brandBody.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetString()).ToArray();
            brands.Should().Contain("ZZQ TEST");
            brands.Should().Contain("A-ZZQ TEST");
            Array.IndexOf(brands, "ZZQ TEST").Should().BeLessThan(Array.IndexOf(brands, "A-ZZQ TEST"));

            using var machineResponse = await client.GetAsync("/api/admin/oem-catalog/product-management/typeahead?field=machineBrand&q=kub");
            machineResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            using var machineBody = JsonDocument.Parse(await machineResponse.Content.ReadAsStringAsync());
            machineBody.RootElement.GetProperty("items").EnumerateArray()
                .Select(item => item.GetString()).Should().Contain("KUBOTA TEST");

        }
        finally
        {
            await DeleteFixtureAsync(oemNo1, batchId);
        }
    }

    [Fact]
    public async Task CreateManualProduct_PersistsToCatalogAndIsVisibleEverywhere()
    {
        if (_connectionString is null)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests");
            return;
        }

        var oemNo1 = $"MANUAL-{Guid.NewGuid():N}"[..20];
        var oemNo3 = $"OEM3-{Guid.NewGuid():N}"[..20];
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource);
            var client = host.GetTestClient();

            using var create = await client.PostAsJsonAsync("/api/admin/oem-catalog/products", new
            {
                oemNo1,
                productName1 = "Manual Filter",
                type = "oil",
                d1Mm = 10.5m,
                remark = "manual remark",
                crossReferences = new[] { new { oemBrand = "BRANDX", oemNo3, productName1 = "" } }
            });
            create.StatusCode.Should().Be(HttpStatusCode.Created);
            using var createdBody = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
            createdBody.RootElement.GetProperty("oemNoDisplay").GetString().Should().Be(oemNo1.ToUpperInvariant());
            createdBody.RootElement.GetProperty("type").GetString().Should().Be("oil");

            // 主列表（产品管理）立即可见
            using var management = await client.GetAsync($"/api/admin/oem-catalog/product-management?q={oemNo1}&page=1&pageSize=50");
            management.StatusCode.Should().Be(HttpStatusCode.OK);
            using var managementBody = JsonDocument.Parse(await management.Content.ReadAsStringAsync());
            managementBody.RootElement.GetProperty("total").GetInt64().Should().Be(1);
            var item = managementBody.RootElement.GetProperty("items").EnumerateArray().Single();
            item.GetProperty("productName1").GetString().Should().Be("Manual Filter");
            item.GetProperty("d1Mm").GetDecimal().Should().Be(10.5m);
            item.GetProperty("oemRefs").EnumerateArray().Single()
                .GetProperty("oemBrand").GetString().Should().Be("BRANDX");

            // 批量粘贴查询立即命中（原缺陷：保存成功仍显示未命中）
            using var batch = await client.PostAsJsonAsync("/api/admin/oem-catalog/batch-lookup", new { oems = new[] { oemNo3 } });
            batch.StatusCode.Should().Be(HttpStatusCode.OK);
            using var batchBody = JsonDocument.Parse(await batch.Content.ReadAsStringAsync());
            batchBody.RootElement.GetProperty("hits").GetInt32().Should().Be(1);
            batchBody.RootElement.GetProperty("rows").EnumerateArray().Single()
                .GetProperty("oemNo1").GetString().Should().Be(oemNo1.ToUpperInvariant());

            // Meili 索引重建信号已入队（原缺陷：旧聚合搜索走 Meili 主链路查不到新加产品）
            await using var verify = new NpgsqlConnection(_connectionString);
            await verify.OpenAsync();
            await using (var pending = new NpgsqlCommand("""
                SELECT count(*) FROM search_index_pending
                 WHERE payload->>'trigger' = 'catalog_manual_create'
                   AND payload->>'product_id' = (SELECT id::text FROM products WHERE oem_no_display = @oem)
                """, verify))
            {
                pending.Parameters.AddWithValue("oem", oemNo1);
                ((long)(await pending.ExecuteScalarAsync())!).Should().Be(1);
            }

            // 重复创建返回 409
            using var duplicate = await client.PostAsJsonAsync("/api/admin/oem-catalog/products", new { oemNo1, productName1 = "Dup" });
            duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }
        finally
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using (var cleanupPending = new NpgsqlCommand(
                "DELETE FROM search_index_pending WHERE payload->>'trigger' = 'catalog_manual_create'", connection))
            {
                await cleanupPending.ExecuteNonQueryAsync();
            }
            await using (var delete = new NpgsqlCommand(
                "DELETE FROM catalog.oem_products WHERE oem_key = catalog.normalize_oem_no1(@oem)", connection))
            {
                delete.Parameters.AddWithValue("oem", oemNo1);
                await delete.ExecuteNonQueryAsync();
            }
            await using (var deleteLegacy = new NpgsqlCommand(
                "DELETE FROM products WHERE oem_no_display = @oem", connection))
            {
                deleteLegacy.Parameters.AddWithValue("oem", oemNo1);
                await deleteLegacy.ExecuteNonQueryAsync();
            }
        }
    }

    [Fact]
    public async Task CreateManualProduct_RejectsOverlongRawAnchorAndAcceptsNullLists()
    {
        if (_connectionString is null)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests");
            return;
        }

        var oemNo1 = $"NULLARR-{Guid.NewGuid():N}"[..20];
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource);
            var client = host.GetTestClient();

            // 折叠后 display 仅 3 字符，但 legacy products.oem_no_display varchar(50) 保留原始输入 → 必须 400 而非 22001/500
            var overlongRawAnchor = "A" + new string(' ', 60) + "B";
            using var overlong = await client.PostAsJsonAsync("/api/admin/oem-catalog/products", new
            {
                oemNo1 = overlongRawAnchor,
                productName1 = "Overlong Anchor"
            });
            overlong.StatusCode.Should().Be(HttpStatusCode.BadRequest);

            // 显式 null 数组（非前端却可能来自直接调用方）不应触发 NullReferenceException 500
            using var created = await client.PostAsJsonAsync("/api/admin/oem-catalog/products", new
            {
                oemNo1,
                productName1 = "Null Lists",
                crossReferences = (object?)null,
                machineApplications = (object?)null
            });
            created.StatusCode.Should().Be(HttpStatusCode.Created);
        }
        finally
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using (var cleanupPending = new NpgsqlCommand("""
                DELETE FROM search_index_pending
                 WHERE payload->>'trigger' = 'catalog_manual_create'
                   AND payload->>'product_id' IN (SELECT id::text FROM products WHERE oem_no_display = @oem)
                """, connection))
            {
                cleanupPending.Parameters.AddWithValue("oem", oemNo1);
                await cleanupPending.ExecuteNonQueryAsync();
            }
            await using (var delete = new NpgsqlCommand(
                "DELETE FROM catalog.oem_products WHERE oem_key = catalog.normalize_oem_no1(@oem)", connection))
            {
                delete.Parameters.AddWithValue("oem", oemNo1);
                await delete.ExecuteNonQueryAsync();
            }
            await using (var deleteLegacy = new NpgsqlCommand(
                "DELETE FROM products WHERE oem_no_display = @oem", connection))
            {
                deleteLegacy.Parameters.AddWithValue("oem", oemNo1);
                await deleteLegacy.ExecuteNonQueryAsync();
            }
        }
    }

    [Fact]
    public async Task ManualProduct_SpacedAnchorMr1AndOem2_MapAndOverrideSyncEvenWhenLegacyKeyDiffers()
    {
        if (_connectionString is null)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests");
            return;
        }

        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var anchor = $"QA MR {suffix}";
        var catalogKey = $"QAMR{suffix}";
        var oem2 = $"ALT {suffix}";
        var mr1 = $"MR{suffix}";
        var mr1New = $"RN{suffix}";
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource);
            var client = host.GetTestClient();

            using var create = await client.PostAsJsonAsync("/api/admin/oem-catalog/products", new
            {
                oemNo1 = anchor,
                oem2,
                mr1,
                productName1 = "Manual Spaced",
                type = "oil",
                crossReferences = Array.Empty<object>(),
                machineApplications = Array.Empty<object>()
            });
            create.StatusCode.Should().Be(HttpStatusCode.Created);
            using var createdBody = JsonDocument.Parse(await create.Content.ReadAsStringAsync());
            createdBody.RootElement.GetProperty("oemNoDisplay").GetString().Should().Be(anchor.ToUpperInvariant());
            createdBody.RootElement.GetProperty("mr1").GetString().Should().Be(mr1);

            long catalogId;
            await using (var verify = new NpgsqlConnection(_connectionString))
            {
                await verify.OpenAsync();
                await using var cmd = new NpgsqlCommand("""
                    SELECT c.id, p.oem_no_normalized, p.mr_1, p.oem_2,
                           (SELECT o.override_values->>'oem2' FROM catalog.oem_product_overrides o WHERE o.oem_product_id = c.id)
                    FROM catalog.oem_products c
                    JOIN public.products p ON p.catalog_product_id = c.id
                    WHERE c.oem_key = catalog.normalize_oem_no1(@anchor)
                    """, verify);
                cmd.Parameters.AddWithValue("anchor", anchor);
                await using var reader = await cmd.ExecuteReaderAsync();
                (await reader.ReadAsync()).Should().BeTrue();
                catalogId = reader.GetInt64(0);
                reader.GetString(1).Should().Be(catalogKey);
                // ADR #103: 客户 MR.1 未定义，legacy mr_1 恒 NULL，不得承载 OEM 锚点键；
                //   真实 MR.1 仅存于 catalog.oem_mr1_mappings（下方管理列表/详情断言验证）
                reader.IsDBNull(2).Should().BeTrue("legacy products.mr_1 必须保持 NULL");
                reader.GetString(3).Should().Be(oem2);
                reader.GetString(4).Should().Be(oem2);
            }

            // 产品管理列表真实展示 MR.1 与 OEM 2（原实现两列恒为 null → 界面永远 “—”）
            using (var management = await client.GetAsync(
                $"/api/admin/oem-catalog/product-management?q={Uri.EscapeDataString(anchor)}&page=1&pageSize=50"))
            {
                management.StatusCode.Should().Be(HttpStatusCode.OK);
                using var body = JsonDocument.Parse(await management.Content.ReadAsStringAsync());
                var item = body.RootElement.GetProperty("items").EnumerateArray().Single();
                item.GetProperty("mr1").GetString().Should().Be(mr1);
                item.GetProperty("oem2").GetString().Should().Be(oem2);
            }

            // 含空格手工锚点设置 MR.1：端点传规范化 display("QA MR xxx")，函数须按 oem_key 定位（原 404）
            using (var putMr1 = await client.PutAsJsonAsync(
                $"/api/admin/oem-catalog/products/mr1/{Uri.EscapeDataString(anchor)}", new { mr1 = mr1New }))
            {
                putMr1.StatusCode.Should().Be(HttpStatusCode.NoContent);
            }

            string rowVersion;
            using (var detail = await client.GetAsync($"/api/admin/oem-catalog/products/{Uri.EscapeDataString(anchor)}"))
            {
                detail.StatusCode.Should().Be(HttpStatusCode.OK);
                using var body = JsonDocument.Parse(await detail.Content.ReadAsStringAsync());
                body.RootElement.GetProperty("activeMr1").GetString().Should().Be(mr1New);
                body.RootElement.GetProperty("overrideValues").GetProperty("oem2").GetString().Should().Be(oem2);
                rowVersion = body.RootElement.GetProperty("overrideRowVersion").GetString()!;
            }

            // 模拟历史含 / . 产品：legacy mr_1 经安全净化与 oem_key 不等且非空；
            //   覆盖保存必须仍通过 catalog_product_id 回指同步 public 投影并入队重建信号。
            await using (var diverge = new NpgsqlConnection(_connectionString))
            {
                await diverge.OpenAsync();
                await using var cmd = new NpgsqlCommand(
                    "UPDATE public.products SET mr_1 = 'LEGACY-SANITIZED-KEY' WHERE catalog_product_id = @id", diverge);
                cmd.Parameters.AddWithValue("id", catalogId);
                (await cmd.ExecuteNonQueryAsync()).Should().Be(1);
            }

            using (var putOverride = await client.PutAsJsonAsync(
                $"/api/admin/oem-catalog/products/override/{Uri.EscapeDataString(anchor)}", new
                {
                    values = new { productName1 = "Synced After Legacy Mismatch" },
                    rowVersion,
                    changeReason = "it"
                }))
            {
                putOverride.StatusCode.Should().Be(HttpStatusCode.OK);
            }

            await using (var verify = new NpgsqlConnection(_connectionString))
            {
                await verify.OpenAsync();
                await using (var checkName = new NpgsqlCommand(
                    "SELECT product_name_1 FROM public.products WHERE catalog_product_id = @id", verify))
                {
                    checkName.Parameters.AddWithValue("id", catalogId);
                    (await checkName.ExecuteScalarAsync() as string).Should().Be("Synced After Legacy Mismatch");
                }
                await using (var checkPending = new NpgsqlCommand("""
                    SELECT count(*) FROM search_index_pending
                     WHERE payload->>'trigger' = 'catalog_override'
                       AND payload->>'oem_no_1' = @key
                    """, verify))
                {
                    checkPending.Parameters.AddWithValue("key", catalogKey);
                    ((long)(await checkPending.ExecuteScalarAsync())!).Should().Be(1);
                }
            }
        }
        finally
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using (var cleanupPending = new NpgsqlCommand("""
                DELETE FROM search_index_pending
                 WHERE payload->>'trigger' IN ('catalog_manual_create', 'catalog_override')
                   AND payload->>'product_id' IN (
                       SELECT p.id::text FROM public.products p
                       JOIN catalog.oem_products c ON c.id = p.catalog_product_id
                       WHERE c.oem_key = catalog.normalize_oem_no1(@anchor))
                """, connection))
            {
                cleanupPending.Parameters.AddWithValue("anchor", anchor);
                await cleanupPending.ExecuteNonQueryAsync();
            }
            await using (var deleteLegacy = new NpgsqlCommand("""
                DELETE FROM public.products
                 WHERE catalog_product_id IN (
                     SELECT id FROM catalog.oem_products WHERE oem_key = catalog.normalize_oem_no1(@anchor))
                """, connection))
            {
                deleteLegacy.Parameters.AddWithValue("anchor", anchor);
                await deleteLegacy.ExecuteNonQueryAsync();
            }
            await using (var deleteCatalog = new NpgsqlCommand(
                "DELETE FROM catalog.oem_products WHERE oem_key = catalog.normalize_oem_no1(@anchor)", connection))
            {
                deleteCatalog.Parameters.AddWithValue("anchor", anchor);
                await deleteCatalog.ExecuteNonQueryAsync();
            }
        }
    }

    // 🔧 fix(2026-12-31 前端门面走查): 快捷添加表单 6 个规格输入框提交的是 Raw 文本
    //   (noCheckValvesRaw 等)，后端曾只读数值字段导致客户录入静默丢失。
    //   锁定：建档解析 Raw → spec_payload 数值 + legacy 数值列与 Raw 列，且公开详情真实返回。
    [Fact]
    public async Task ManualProduct_RawSpecInputsArePersistedAndVisibleOnPublicDetail()
    {
        if (_connectionString is null)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests");
            return;
        }

        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var anchor = $"QA RAW {suffix}";
        var oem2 = $"ALTRAW {suffix}";
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        try
        {
            using var host = await CreateHostAsync(dataSource);
            using var create = await host.GetTestClient().PostAsJsonAsync("/api/admin/oem-catalog/products", new
            {
                oemNo1 = anchor,
                oem2,
                productName1 = "Raw Spec Product",
                noCheckValvesRaw = "1",
                noBypassValvesRaw = "2",
                bypassValveLrRaw = "1,5 bar",
                bypassValveHrRaw = "2.5 bar",
                bypassPressureRaw = "3 bar",
                collapsePressureBarRaw = "10 bar",
                tempRange = "-30 - +100°C",
                qtyPerCarton = 10,
                weightKgs = 1.2m,
                remark = "raw spec remark",
                crossReferences = Array.Empty<object>(),
                machineApplications = Array.Empty<object>()
            });
            create.StatusCode.Should().Be(HttpStatusCode.Created);

            await using (var verify = new NpgsqlConnection(_connectionString))
            {
                await verify.OpenAsync();
                await using var cmd = new NpgsqlCommand("""
                    SELECT c.spec_payload,
                           p.no_check_valves, p.no_bypass_valves, p.bypass_valve_lr, p.bypass_valve_hr,
                           p.bypass_pressure, p.collapse_pressure_bar, p.temp_range,
                           p.qty_per_carton, p.weight_kgs,
                           p.no_check_valves_raw, p.no_bypass_valves_raw, p.bypass_valve_lr_raw,
                           p.bypass_valve_hr_raw, p.bypass_pressure_raw, p.collapse_pressure_bar_raw
                    FROM catalog.oem_products c
                    JOIN public.products p ON p.catalog_product_id = c.id
                    WHERE c.oem_key = catalog.normalize_oem_no1(@anchor)
                    """, verify);
                cmd.Parameters.AddWithValue("anchor", anchor);
                await using var reader = await cmd.ExecuteReaderAsync();
                (await reader.ReadAsync()).Should().BeTrue();
                using var spec = JsonDocument.Parse(reader.GetString(0));
                spec.RootElement.GetProperty("no_check_valves").GetDecimal().Should().Be(1m);
                spec.RootElement.GetProperty("no_bypass_valves").GetDecimal().Should().Be(2m);
                spec.RootElement.GetProperty("bypass_valve_lr").GetDecimal().Should().Be(1.5m);
                spec.RootElement.GetProperty("bypass_valve_hr").GetDecimal().Should().Be(2.5m);
                spec.RootElement.GetProperty("bypass_pressure").GetDecimal().Should().Be(3m);
                spec.RootElement.GetProperty("collapse_pressure_bar").GetDecimal().Should().Be(10m);
                spec.RootElement.GetProperty("temp_range").GetString().Should().Be("-30 - +100°C");
                spec.RootElement.GetProperty("qty_per_carton").GetDecimal().Should().Be(10m);
                spec.RootElement.GetProperty("weight_kgs").GetDecimal().Should().Be(1.2m);
                reader.GetInt32(1).Should().Be(1);
                reader.GetInt32(2).Should().Be(2);
                reader.GetDecimal(3).Should().Be(1.5m);
                reader.GetDecimal(4).Should().Be(2.5m);
                reader.GetDecimal(5).Should().Be(3m);
                reader.GetDecimal(6).Should().Be(10m);
                reader.GetString(7).Should().Be("-30 - +100°C");
                reader.GetInt32(8).Should().Be(10);
                reader.GetDecimal(9).Should().Be(1.2m);
                reader.GetString(10).Should().Be("1");
                reader.GetString(11).Should().Be("2");
                reader.GetString(12).Should().Be("1,5 bar");
                reader.GetString(13).Should().Be("2.5 bar");
                reader.GetString(14).Should().Be("3 bar");
                reader.GetString(15).Should().Be("10 bar");
            }

            // 公开详情（客户门面）必须真实返回刚录入的规格值与 OEM 2，而不是「—」
            using var publicHost = await CreatePublicHostAsync(dataSource);
            using var detail = await publicHost.GetTestClient().GetAsync(
                $"/api/public/oem-catalog/products/{Uri.EscapeDataString(anchor)}");
            detail.StatusCode.Should().Be(HttpStatusCode.OK);
            using var body = JsonDocument.Parse(await detail.Content.ReadAsStringAsync());
            var root = body.RootElement;
            root.GetProperty("oem2").GetString().Should().Be(oem2);
            root.GetProperty("noCheckValves").GetInt32().Should().Be(1);
            root.GetProperty("noBypassValves").GetInt32().Should().Be(2);
            root.GetProperty("bypassValveLr").GetDecimal().Should().Be(1.5m);
            root.GetProperty("bypassValveHr").GetDecimal().Should().Be(2.5m);
            root.GetProperty("bypassPressure").GetDecimal().Should().Be(3m);
            root.GetProperty("collapsePressureBar").GetDecimal().Should().Be(10m);
            root.GetProperty("tempRange").GetString().Should().Be("-30 - +100°C");
            root.GetProperty("qtyPerCarton").GetInt32().Should().Be(10);
            root.GetProperty("weightKgs").GetDecimal().Should().Be(1.2m);
            root.GetProperty("remark").GetString().Should().Be("raw spec remark");
        }
        finally
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await using (var deleteLegacy = new NpgsqlCommand("""
                DELETE FROM public.products
                 WHERE catalog_product_id IN (
                     SELECT id FROM catalog.oem_products WHERE oem_key = catalog.normalize_oem_no1(@anchor))
                """, connection))
            {
                deleteLegacy.Parameters.AddWithValue("anchor", anchor);
                await deleteLegacy.ExecuteNonQueryAsync();
            }
            await using (var deleteCatalog = new NpgsqlCommand(
                "DELETE FROM catalog.oem_products WHERE oem_key = catalog.normalize_oem_no1(@anchor)", connection))
            {
                deleteCatalog.Parameters.AddWithValue("anchor", anchor);
                await deleteCatalog.ExecuteNonQueryAsync();
            }
        }
    }

    [Fact]
    public async Task OverrideProduct_SyncsPublicProjectionAndPending()
    {
        if (_connectionString is null)
        {
            _output.WriteLine("跳过: PG_TEST_CONNECTION_STRING 必须显式指向 sakurafilter_int_tests");
            return;
        }

        var oemNo1 = "OVR" + Guid.NewGuid().ToString("N")[..17].ToUpperInvariant();
        var batchId = await CreateFixtureAsync(oemNo1);
        await using var dataSource = new NpgsqlDataSourceBuilder(_connectionString).Build();
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        try
        {
            // 快捷添加写入的 legacy 行 mr_1 为 NULL，仅以 oem_no_normalized 标识
            await using (var insertLegacy = new NpgsqlCommand(
                "INSERT INTO products (oem_no_normalized, oem_no_display, type, updated_at) VALUES (@oem, @oem, 'others', now())", connection))
            {
                insertLegacy.Parameters.AddWithValue("oem", oemNo1);
                await insertLegacy.ExecuteNonQueryAsync();
            }

            using var host = await CreateHostAsync(dataSource);
            var client = host.GetTestClient();
            using var put = await client.PutAsJsonAsync($"/api/admin/oem-catalog/products/override/{oemNo1}", new
            {
                values = new { productName1 = "Overridden Filter", d1 = "12.5 mm", media = "Synthetic" }
            });
            put.StatusCode.Should().Be(HttpStatusCode.OK);

            await using (var check = new NpgsqlCommand(
                "SELECT product_name_1, d1_mm, d1_mm_raw, media FROM products WHERE oem_no_normalized = @oem", connection))
            {
                check.Parameters.AddWithValue("oem", oemNo1);
                await using var reader = await check.ExecuteReaderAsync();
                reader.Read().Should().BeTrue();
                reader.GetString(0).Should().Be("Overridden Filter");
                reader.GetDecimal(1).Should().Be(12.50m);
                reader.GetString(2).Should().Be("12.5 mm");
                reader.GetString(3).Should().Be("Synthetic");
            }

            await using (var pending = new NpgsqlCommand(
                "SELECT count(*) FROM search_index_pending WHERE payload->>'trigger' = 'catalog_override' AND payload->>'oem_no_1' = @oem", connection))
            {
                pending.Parameters.AddWithValue("oem", oemNo1);
                ((long)(await pending.ExecuteScalarAsync())!).Should().Be(1);
            }
        }
        finally
        {
            await using (var pending = new NpgsqlCommand(
                "DELETE FROM search_index_pending WHERE payload->>'trigger' = 'catalog_override' AND payload->>'oem_no_1' = @oem", connection))
            {
                pending.Parameters.AddWithValue("oem", oemNo1);
                await pending.ExecuteNonQueryAsync();
            }
            await using (var legacy = new NpgsqlCommand(
                "DELETE FROM products WHERE mr_1 = @oem OR oem_no_display = @oem", connection))
            {
                legacy.Parameters.AddWithValue("oem", oemNo1);
                await legacy.ExecuteNonQueryAsync();
            }
            await DeleteFixtureAsync(oemNo1, batchId);
        }
    }

    private static async Task<IHost> CreatePublicHostAsync(NpgsqlDataSource dataSource) =>
        await new HostBuilder().ConfigureWebHost(webBuilder =>
        {
            webBuilder.UseTestServer();
            webBuilder.ConfigureServices(services =>
            {
                services.AddRouting();
                services.AddSingleton(dataSource);
                services.AddSingleton(new OemCatalogImageService(dataSource, Mock.Of<IObjectStorage>(), new ConfigurationBuilder().Build()));
            });
            webBuilder.Configure(app =>
            {
                app.UseRouting();
                app.UseEndpoints(endpoints => endpoints.MapPublicOemCatalogEndpoints());
            });
        }).StartAsync();

    private static async Task<IHost> CreateHostAsync(NpgsqlDataSource dataSource) =>
        await new HostBuilder()
            .ConfigureWebHost(webBuilder =>
            {
                webBuilder.UseTestServer();
                webBuilder.ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddAuthentication("AuthenticatedTest")
                        .AddScheme<AuthenticationSchemeOptions, AuthenticatedAuthHandler>("AuthenticatedTest", _ => { });
                    services.AddAuthorization(options => options.AddPolicy("Admin", policy => policy.RequireAuthenticatedUser()));
                    services.AddSingleton(dataSource);
                });
                webBuilder.Configure(app =>
                {
                    app.UseRouting();
                    app.UseAuthentication();
                    app.UseAuthorization();
                    app.UseEndpoints(endpoints => endpoints.MapAdminOemCatalogEndpoints());
                });
            })
            .StartAsync();

    private async Task<long> CreateFixtureAsync(string oemNo1)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var batch = new NpgsqlCommand(
            "INSERT INTO staging.import_batches (id, status) OVERRIDING SYSTEM VALUE SELECT COALESCE(MAX(id), 0) + 1, 'completed' FROM staging.import_batches RETURNING id",
            connection, transaction);
        var batchId = (long)(await batch.ExecuteScalarAsync())!;
        await using (var syncBatchSequence = new NpgsqlCommand(
            "SELECT setval(pg_get_serial_sequence('staging.import_batches', 'id'), @id, true)", connection, transaction))
        {
            syncBatchSequence.Parameters.AddWithValue("id", batchId);
            await syncBatchSequence.ExecuteScalarAsync();
        }
        await using var product = new NpgsqlCommand("""
            INSERT INTO catalog.oem_products
                (oem_no_1_normalized, oem_no_1_display, spec_payload, source_batch_id)
            VALUES (@oem, @oem, '{"d4":"42.0 mm","h4":"55 mm","media_model":"Element-22"}'::jsonb, @batch_id)
            """, connection, transaction);
        product.Parameters.AddWithValue("oem", oemNo1);
        product.Parameters.AddWithValue("batch_id", batchId);
        await product.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
        return batchId;
    }

    private static async Task InsertTypeaheadFixturesAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string oemNo1, long batchId)
    {
        await using (var crossReference = new NpgsqlCommand("""
            INSERT INTO catalog.oem_cross_references
                (oem_product_id, source_batch_id, product_name_key, product_name_1, oem_brand_key, oem_brand,
                 oem_no_3_key, oem_no_3, source_row_nos, merged_source_row_count)
            SELECT p.id, @batch_id, 'typeahead-test', 'Typeahead Test', brands.brand_key, brands.brand,
                   brands.brand_key, brands.brand, ARRAY[1], 1
            FROM catalog.oem_products p
            CROSS JOIN (VALUES ('zzq-test', 'ZZQ TEST'), ('a-zzq-test', 'A-ZZQ TEST')) AS brands(brand_key, brand)
            WHERE p.oem_no_1_normalized = @oem
            """, connection, transaction))
        {
            crossReference.Parameters.AddWithValue("oem", oemNo1);
            crossReference.Parameters.AddWithValue("batch_id", batchId);
            await crossReference.ExecuteNonQueryAsync();
        }

        await using var application = new NpgsqlCommand("""
            INSERT INTO catalog.oem_machine_applications
                (oem_product_id, source_batch_id, source_application_id, source_row_no, machine_brand, row_hash, raw_payload)
            SELECT id, @batch_id, 1, 1, 'KUBOTA TEST', repeat('a', 64), '{}'::jsonb
            FROM catalog.oem_products WHERE oem_no_1_normalized = @oem
            """, connection, transaction);
        application.Parameters.AddWithValue("oem", oemNo1);
        application.Parameters.AddWithValue("batch_id", batchId);
        await application.ExecuteNonQueryAsync();
    }

    private async Task DeleteFixtureAsync(string oemNo1, long batchId)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var product = new NpgsqlCommand(
            "DELETE FROM catalog.oem_products WHERE oem_no_1_normalized = @oem", connection, transaction);
        product.Parameters.AddWithValue("oem", oemNo1);
        await product.ExecuteNonQueryAsync();
        await using var batch = new NpgsqlCommand(
            "DELETE FROM staging.import_batches WHERE id = @id", connection, transaction);
        batch.Parameters.AddWithValue("id", batchId);
        await batch.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
    }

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
