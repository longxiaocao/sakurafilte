using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using SakuraFilter.Api.Endpoints;
using SakuraFilter.Api.Services;
using SakuraFilter.Core.Interfaces;
using Moq;
using Xunit;

namespace SakuraFilter.Api.Tests.Integration;

[AttributeUsage(AttributeTargets.Method)]
public sealed class RequiresIsolatedOemCatalogDatabaseFactAttribute : FactAttribute
{
    public RequiresIsolatedOemCatalogDatabaseFactAttribute()
    {
        var configured = Environment.GetEnvironmentVariable("PG_TEST_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(configured))
        {
            Skip = "需要 PG_TEST_CONNECTION_STRING 指向隔离数据库 sakurafilter_int_tests；集成验证已跳过，不能记为通过。";
            return;
        }

        try
        {
            if (new NpgsqlConnectionStringBuilder(configured).Database != "sakurafilter_int_tests")
                Skip = "拒绝对非 sakurafilter_int_tests 数据库运行 OEM catalog 集成验证。";
        }
        catch (ArgumentException)
        {
            Skip = "PG_TEST_CONNECTION_STRING 格式无效，OEM catalog 集成验证已跳过。";
        }
    }
}

[Trait("Category", "Integration")]
[Collection("PgSequential")]
public sealed class PublicOemCatalogSearchIntegrationTests
{
    private readonly string? _connectionString;

    public PublicOemCatalogSearchIntegrationTests()
    {
        var configured = Environment.GetEnvironmentVariable("PG_TEST_CONNECTION_STRING");
        if (!string.IsNullOrWhiteSpace(configured)
            && new NpgsqlConnectionStringBuilder(configured).Database == "sakurafilter_int_tests")
            _connectionString = configured;
    }

    [RequiresIsolatedOemCatalogDatabaseFact]
    public async Task SearchReturnsOemNo1AsPublicKeyAndDoesNotSerializeMr1()
    {
        var connectionString = GetRequiredConnectionString();

        var suffix = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var normalized = $"SH56212{suffix}";
        var display = $"SH 56212 {suffix}";
        long? batchId = null;
        await using var dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();
        try
        {
            batchId = await CreateFixtureAsync(normalized, display);
            await CreateMachineFixturesAsync(normalized, batchId.Value, suffix);
            var oem3Alias = $"OEM-3-{suffix}";
            await CreateOem3AliasFixtureAsync(normalized, batchId.Value, oem3Alias);

            using var host = await CreateHostAsync(dataSource);
            using var response = await host.GetTestClient().PostAsync("/api/public/oem-catalog/search",
                new StringContent(JsonSerializer.Serialize(new { q = $"SH-56212 {suffix}", page = 1, pageSize = 10 }), Encoding.UTF8, "application/json"));

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var hit = body.RootElement.GetProperty("hits").EnumerateArray().Single();
            hit.GetProperty("key").GetString().Should().Be(normalized);
            hit.GetProperty("oemNo1Display").GetString().Should().Be(display);
            hit.TryGetProperty("mr1", out _).Should().BeFalse();
            hit.GetProperty("oemList").GetArrayLength().Should().Be(1);
            hit.GetProperty("oemList")[0].GetProperty("oemNo3").GetString().Should().Be(oem3Alias);
            hit.GetProperty("productName2").GetString().Should().Be($"VISIBLE-NAME-{suffix}");
            var visibleMachine = hit.GetProperty("machineList").EnumerateArray().Single();
            visibleMachine.GetProperty("machineBrand").GetString().Should().Be($"VISIBLE-{suffix}");
            visibleMachine.GetProperty("machineCategory").GetString().Should().Be("agriculture");

            foreach (var equivalentQuery in new[] { $"SH 56212 {suffix}", $"SH56212{suffix}" })
            {
                using var equivalentResponse = await host.GetTestClient().PostAsync("/api/public/oem-catalog/search",
                    new StringContent(JsonSerializer.Serialize(new { q = equivalentQuery, page = 1, pageSize = 10 }), Encoding.UTF8, "application/json"));
                equivalentResponse.StatusCode.Should().Be(HttpStatusCode.OK);
                using var equivalentBody = JsonDocument.Parse(await equivalentResponse.Content.ReadAsStringAsync());
                equivalentBody.RootElement.GetProperty("total").GetInt64().Should().Be(1);
                var equivalentHit = equivalentBody.RootElement.GetProperty("hits").EnumerateArray().Single();
                equivalentHit.GetProperty("key").GetString().Should().Be(normalized);
                equivalentHit.GetProperty("oemNo1Display").GetString().Should().Be(display);
            }

            using var disabledMachineResponse = await host.GetTestClient().PostAsync("/api/public/oem-catalog/search",
                new StringContent(JsonSerializer.Serialize(new { machineBrand = $"HIDDEN-{suffix}" }), Encoding.UTF8, "application/json"));
            disabledMachineResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            using var disabledMachineBody = JsonDocument.Parse(await disabledMachineResponse.Content.ReadAsStringAsync());
            disabledMachineBody.RootElement.GetProperty("total").GetInt64().Should().Be(0);

            using var disabledCategoryResponse = await host.GetTestClient().PostAsync("/api/public/oem-catalog/search",
                new StringContent(JsonSerializer.Serialize(new { machineCategory = "industrial" }), Encoding.UTF8, "application/json"));
            disabledCategoryResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            using var disabledCategoryBody = JsonDocument.Parse(await disabledCategoryResponse.Content.ReadAsStringAsync());
            disabledCategoryBody.RootElement.GetProperty("total").GetInt64().Should().Be(0);

            using var detailResponse = await host.GetTestClient().GetAsync(
                $"/api/public/oem-catalog/products/{Uri.EscapeDataString(display)}");
            detailResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            using var detailBody = JsonDocument.Parse(await detailResponse.Content.ReadAsStringAsync());
            detailBody.RootElement.GetProperty("oemNoDisplay").GetString().Should().Be(display);
            detailBody.RootElement.TryGetProperty("mr1", out _).Should().BeFalse();
            detailBody.RootElement.GetProperty("machineApplications").GetArrayLength().Should().Be(1);
            detailBody.RootElement.GetProperty("machineApplicationCount").GetInt64().Should().Be(1);
            detailBody.RootElement.GetProperty("machineApplications")[0]
                .TryGetProperty("internalNote", out _).Should().BeFalse("source workbook columns outside the public contract must not be exposed");

            using var applicationsResponse = await host.GetTestClient().GetAsync(
                $"/api/public/oem-catalog/applications/{Uri.EscapeDataString(display)}?page=1&pageSize=10");
            applicationsResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            using var applicationsBody = JsonDocument.Parse(await applicationsResponse.Content.ReadAsStringAsync());
            applicationsBody.RootElement.GetProperty("items").GetArrayLength().Should().Be(1);
            applicationsBody.RootElement.GetProperty("items")[0]
                .TryGetProperty("internalNote", out _).Should().BeFalse("paged applications must expose only the documented public fields");

            using var aliasResponse = await host.GetTestClient().GetAsync(
                $"/api/public/oem-catalog/products/{Uri.EscapeDataString($"OEM 3 {suffix}")}");
            aliasResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            using var aliasBody = JsonDocument.Parse(await aliasResponse.Content.ReadAsStringAsync());
            aliasBody.RootElement.GetProperty("oemNoDisplay").GetString().Should().Be(display);

            using var missingResponse = await host.GetTestClient().GetAsync(
                $"/api/public/oem-catalog/products/MISSING-{suffix}");
            missingResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        finally
        {
            if (batchId is long createdBatchId)
                await DeleteFixtureAsync(normalized, createdBatchId);
        }
    }

    [RequiresIsolatedOemCatalogDatabaseFact]
    public async Task SearchBeyondLastPageReturnsEmptyHitsInsteadOfTimeoutOrServerError()
    {
        var connectionString = GetRequiredConnectionString();

        var suffix = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var normalized = $"SH57212{suffix}";
        var display = $"SH 57212 {suffix}";
        long? batchId = null;
        await using var dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();
        try
        {
            batchId = await CreateFixtureAsync(normalized, display);
            using var host = await CreateHostAsync(dataSource);
            using var response = await host.GetTestClient().PostAsync("/api/public/oem-catalog/search",
                new StringContent(JsonSerializer.Serialize(new { q = display, page = 99999, pageSize = 10 }), Encoding.UTF8, "application/json"));

            // 越界页属于正常分页结果（空页），不是 500，也不能依赖明细查询 OFFSET 数十万行
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            body.RootElement.GetProperty("total").GetInt64().Should().Be(1);
            body.RootElement.GetProperty("page").GetInt32().Should().Be(99999);
            body.RootElement.GetProperty("pageSize").GetInt32().Should().Be(10);
            body.RootElement.GetProperty("totalPages").GetInt32().Should().Be(1);
            body.RootElement.GetProperty("hits").GetArrayLength().Should().Be(0);
        }
        finally
        {
            if (batchId is long createdBatchId)
                await DeleteFixtureAsync(normalized, createdBatchId);
        }
    }

    [RequiresIsolatedOemCatalogDatabaseFact]
    public async Task SearchMatchesAndReturnsManualProductNameOverride()
    {
        var connectionString = GetRequiredConnectionString();
        var suffix = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var normalized = $"OVERRIDE{suffix}";
        var display = $"OVERRIDE {suffix}";
        var productName = $"Manual Name {suffix}";
        long? batchId = null;
        await using var dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();
        try
        {
            batchId = await CreateFixtureAsync(normalized, display);
            await CreateProductNameOverrideFixtureAsync(normalized, productName);
            using var host = await CreateHostAsync(dataSource);
            var client = host.GetTestClient();

            using var searchResponse = await client.PostAsync("/api/public/oem-catalog/search",
                new StringContent(JsonSerializer.Serialize(new { q = $"manualname{suffix}", page = 1, pageSize = 10 }), Encoding.UTF8, "application/json"));
            searchResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            using var searchBody = JsonDocument.Parse(await searchResponse.Content.ReadAsStringAsync());
            var hit = searchBody.RootElement.GetProperty("hits").EnumerateArray()
                .Single(item => item.GetProperty("key").GetString() == normalized);
            hit.GetProperty("productName1").GetString().Should().Be(productName);

            using var detailResponse = await client.GetAsync(
                $"/api/public/oem-catalog/products/{Uri.EscapeDataString(display)}");
            detailResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            using var detailBody = JsonDocument.Parse(await detailResponse.Content.ReadAsStringAsync());
            detailBody.RootElement.GetProperty("productName1").GetString().Should().Be(productName);

            using var compareResponse = await client.GetAsync(
                $"/api/public/oem-catalog/compare?oemNo1={Uri.EscapeDataString(display)}");
            compareResponse.StatusCode.Should().Be(HttpStatusCode.OK);
            using var compareBody = JsonDocument.Parse(await compareResponse.Content.ReadAsStringAsync());
            compareBody.RootElement.GetProperty("count").GetInt32().Should().Be(1);
            var comparedItem = compareBody.RootElement.GetProperty("items").EnumerateArray().Single();
            comparedItem.GetProperty("oemNo1").GetString().Should().Be(normalized);
            comparedItem.GetProperty("productName1").GetString().Should().Be(productName);
        }
        finally
        {
            if (batchId is long createdBatchId)
                await DeleteFixtureAsync(normalized, createdBatchId);
        }
    }

    [RequiresIsolatedOemCatalogDatabaseFact]
    public async Task PublicCatalogCompareResolvesByOemNo1AndReturnsCatalogIdentity()
    {
        var connectionString = GetRequiredConnectionString();
        var suffix = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var normalized = $"CMP{suffix}";
        var display = $"CMP {suffix}";
        long? batchId = null;
        await using var dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();
        try
        {
            batchId = await CreateFixtureAsync(normalized, display);
            using var host = await CreateHostAsync(dataSource);

            using var response = await host.GetTestClient().GetAsync(
                $"/api/public/oem-catalog/compare?oemNo1={Uri.EscapeDataString(display)}");

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            body.RootElement.GetProperty("count").GetInt32().Should().Be(1);
            var item = body.RootElement.GetProperty("items").EnumerateArray().Single();
            item.GetProperty("oemNo1").GetString().Should().Be(normalized);
            item.GetProperty("oemNo1Display").GetString().Should().Be(display);
            item.GetProperty("mr1").ValueKind.Should().Be(JsonValueKind.Null);
        }
        finally
        {
            if (batchId is long id) await DeleteFixtureAsync(normalized, id);
        }
    }

    [RequiresIsolatedOemCatalogDatabaseFact]
    public async Task PublicCatalogCompareResolvesOem3Fallback_AndDeduplicatesByCatalogProduct()
    {
        // ADR #101: SSR 详情页 JSON 数据岛 oemNoDisplay 为首个公开 OEM 3 (PublicProductDetailDto.From),
        //   CompareApp 将其作为 catalog 对比键送入本端点; 必须回退解析到所属 OEM NO 1 并去重。
        var connectionString = GetRequiredConnectionString();
        var suffix = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var normalized = $"CMP3{suffix}";
        var display = $"CMP3 {suffix}";
        var oem3 = $"XREF-{suffix}";
        long? batchId = null;
        await using var dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();
        try
        {
            batchId = await CreateFixtureAsync(normalized, display);
            await using (var c = new NpgsqlConnection(connectionString))
            {
                await c.OpenAsync();
                await using var cmd = new NpgsqlCommand("""
                    INSERT INTO catalog.oem_cross_references
                        (oem_product_id, source_batch_id, product_name_key, product_name_1,
                         oem_brand_key, oem_brand, oem_no_3_key, oem_no_3, source_row_nos, merged_source_row_count)
                    SELECT id, @batch, @pk, 'CMP Filter', @bk, 'CMP BRAND', @nk, @oem3, ARRAY[1]::integer[], 1
                    FROM catalog.oem_products WHERE oem_no_1_normalized=@normalized
                    """, c);
                cmd.Parameters.AddWithValue("batch", batchId.Value);
                cmd.Parameters.AddWithValue("normalized", normalized);
                cmd.Parameters.AddWithValue("pk", $"CMPFILTER{suffix}");
                cmd.Parameters.AddWithValue("bk", $"CMPBRAND{suffix}");
                cmd.Parameters.AddWithValue("nk", oem3.ToUpperInvariant());
                cmd.Parameters.AddWithValue("oem3", oem3);
                await cmd.ExecuteNonQueryAsync();
            }
            using var host = await CreateHostAsync(dataSource);

            // 单独 OEM 3 回退
            using (var r1 = await host.GetTestClient().GetAsync(
                $"/api/public/oem-catalog/compare?oemNo1={Uri.EscapeDataString(oem3)}"))
            {
                r1.StatusCode.Should().Be(HttpStatusCode.OK);
                using var b1 = JsonDocument.Parse(await r1.Content.ReadAsStringAsync());
                b1.RootElement.GetProperty("count").GetInt32().Should().Be(1);
                b1.RootElement.GetProperty("items").EnumerateArray().Single()
                    .GetProperty("oemNo1").GetString().Should().Be(normalized);
            }

            // OEM 1 + 同组 OEM 3 同时提交 → 按目录产品去重, 只返回 1 项
            using (var r2 = await host.GetTestClient().GetAsync(
                $"/api/public/oem-catalog/compare?oemNo1={Uri.EscapeDataString(display + "," + oem3)}"))
            {
                r2.StatusCode.Should().Be(HttpStatusCode.OK);
                using var b2 = JsonDocument.Parse(await r2.Content.ReadAsStringAsync());
                b2.RootElement.GetProperty("count").GetInt32().Should().Be(1, "同属一个 catalog 产品的 OEM 1/OEM 3 不应重复展示");
            }
        }
        finally
        {
            if (batchId is long id) await DeleteFixtureAsync(normalized, id);
        }
    }

    // 🔧 fix(2026-12-31 前端门面走查): 公开详情曾把 oem2/remark/旁通/耐压/温度/包装字段写死 null，
    //   且不识别历史规格键别名（temperature_range / δ_collapse_pressure / bypass_valve_setting_lr/hr），
    //   客户有数据却显示「—」。这里锁定「别名可读 + 覆盖优先 + 公开对比返回真实 MR.1/OEM 2」。
    [RequiresIsolatedOemCatalogDatabaseFact]
    public async Task PublicDetailReadsLegacySpecAliasesAndOverridesAndCompareReturnsMr1Oem2()
    {
        var connectionString = GetRequiredConnectionString();
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var normalized = $"DETAIL{suffix}";
        var display = $"DETAIL {suffix}";
        var oem2 = $"ALT {suffix}";
        var mr1 = $"M{suffix}";
        long? batchId = null;
        await using var dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();
        try
        {
            batchId = await CreateFixtureAsync(normalized, display);
            await using (var connection = new NpgsqlConnection(connectionString))
            {
                await connection.OpenAsync();
                await using var spec = new NpgsqlCommand("""
                    UPDATE catalog.oem_products
                    SET spec_payload = '{"d1":"99.0 mm","temperature_range":"-30 - +100°C","δ_collapse_pressure":"10 bar",
                                          "bypass_valve_setting_lr":"1.5 bar","bypass_valve_setting_hr":"2.0 bar",
                                          "no_check_valves":"2"}'::jsonb
                    WHERE oem_no_1_normalized=@normalized
                    """, connection);
                spec.Parameters.AddWithValue("normalized", normalized);
                (await spec.ExecuteNonQueryAsync()).Should().Be(1);
            }

            using var host = await CreateHostAsync(dataSource);
            var client = host.GetTestClient();

            // 1) 仅历史规格键 + 无覆盖：别名必须仍能读到数值
            using (var legacyDetail = await client.GetAsync(
                $"/api/public/oem-catalog/products/{Uri.EscapeDataString(display)}"))
            {
                legacyDetail.StatusCode.Should().Be(HttpStatusCode.OK);
                using var body = JsonDocument.Parse(await legacyDetail.Content.ReadAsStringAsync());
                body.RootElement.GetProperty("d1Mm").GetDecimal().Should().Be(99.0m);
                body.RootElement.GetProperty("tempRange").GetString().Should().Be("-30 - +100°C");
                body.RootElement.GetProperty("collapsePressureBar").GetDecimal().Should().Be(10m);
                body.RootElement.GetProperty("bypassValveLr").GetDecimal().Should().Be(1.5m);
                body.RootElement.GetProperty("bypassValveHr").GetDecimal().Should().Be(2.0m);
                body.RootElement.GetProperty("noCheckValves").GetInt32().Should().Be(2);
            }

            // 1.1) 无覆盖时对比端点也必须按别名读到历史规格键（公开对比浮层与详情同源）
            using (var legacyCompare = await client.GetAsync(
                $"/api/public/oem-catalog/compare?oemNo1={Uri.EscapeDataString(display)}"))
            {
                legacyCompare.StatusCode.Should().Be(HttpStatusCode.OK);
                using var body = JsonDocument.Parse(await legacyCompare.Content.ReadAsStringAsync());
                var item = body.RootElement.GetProperty("items").EnumerateArray().Single();
                item.GetProperty("d1Mm").GetDecimal().Should().Be(99.0m);
                item.GetProperty("tempRange").GetString().Should().Be("-30 - +100°C");
                item.GetProperty("collapsePressureBar").GetDecimal().Should().Be(10m);
                item.GetProperty("bypassValveLr").GetDecimal().Should().Be(1.5m);
                item.GetProperty("bypassValveHr").GetDecimal().Should().Be(2.0m);
                item.GetProperty("noCheckValves").GetInt32().Should().Be(2);
            }

            // 2) 写入人工覆盖（oem2/remark/新键名规格）+ 生效 MR.1 映射
            await using (var connection = new NpgsqlConnection(connectionString))
            {
                await connection.OpenAsync();
                await using (var overrides = new NpgsqlCommand("""
                    INSERT INTO catalog.oem_product_overrides (oem_product_id, override_values, updated_by, change_reason)
                    SELECT p.id,
                           jsonb_build_object(
                               'oem2', @oem2, 'productName2','Name 2', 'remark','manual remark',
                               'tempRange','-20 - +90°C', 'collapsePressureBar','12 bar',
                               'bypassValveLr','2.5 bar', 'noCheckValves','3', 'qtyPerCarton','10', 'weightKgs','1.2'),
                           'integration-test', 'public detail regression'
                    FROM catalog.oem_products p WHERE p.oem_no_1_normalized = @normalized
                    """, connection))
                {
                    overrides.Parameters.AddWithValue("oem2", oem2);
                    overrides.Parameters.AddWithValue("normalized", normalized);
                    await overrides.ExecuteNonQueryAsync();
                }
                await using (var mapping = new NpgsqlCommand("""
                    INSERT INTO catalog.oem_mr1_mappings (oem_product_id, mr1, assigned_by, change_reason)
                    SELECT id, @mr1, 'integration-test', 'public compare regression'
                    FROM catalog.oem_products WHERE oem_no_1_normalized=@normalized
                    """, connection))
                {
                    mapping.Parameters.AddWithValue("mr1", mr1);
                    mapping.Parameters.AddWithValue("normalized", normalized);
                    await mapping.ExecuteNonQueryAsync();
                }
            }

            using (var detail = await client.GetAsync(
                $"/api/public/oem-catalog/products/{Uri.EscapeDataString(display)}"))
            {
                detail.StatusCode.Should().Be(HttpStatusCode.OK);
                using var body = JsonDocument.Parse(await detail.Content.ReadAsStringAsync());
                var root = body.RootElement;
                root.GetProperty("oem2").GetString().Should().Be(oem2);
                root.GetProperty("productName2").GetString().Should().Be("Name 2");
                root.GetProperty("remark").GetString().Should().Be("manual remark");
                root.GetProperty("tempRange").GetString().Should().Be("-20 - +90°C");
                root.GetProperty("collapsePressureBar").GetDecimal().Should().Be(12m);
                root.GetProperty("bypassValveLr").GetDecimal().Should().Be(2.5m);
                root.GetProperty("noCheckValves").GetInt32().Should().Be(3);
                root.GetProperty("qtyPerCarton").GetInt32().Should().Be(10);
                root.GetProperty("weightKgs").GetDecimal().Should().Be(1.2m);
            }

            using (var compare = await client.GetAsync(
                $"/api/public/oem-catalog/compare?oemNo1={Uri.EscapeDataString(display)}"))
            {
                compare.StatusCode.Should().Be(HttpStatusCode.OK);
                using var body = JsonDocument.Parse(await compare.Content.ReadAsStringAsync());
                var item = body.RootElement.GetProperty("items").EnumerateArray().Single();
                item.GetProperty("mr1").GetString().Should().Be(mr1);
                item.GetProperty("oem2").GetString().Should().Be(oem2);
                // 历史 spec 值 "99.0 mm" 不能被纯 decimal.TryParse 丢成 null
                item.GetProperty("d1Mm").GetDecimal().Should().Be(99.0m);
                item.GetProperty("productName2").GetString().Should().Be("Name 2");
                item.GetProperty("remark").GetString().Should().Be("manual remark");
                item.GetProperty("tempRange").GetString().Should().Be("-20 - +90°C");
                item.GetProperty("collapsePressureBar").GetDecimal().Should().Be(12m);
                item.GetProperty("bypassValveLr").GetDecimal().Should().Be(2.5m);
                item.GetProperty("noCheckValves").GetInt32().Should().Be(3);
                item.GetProperty("qtyPerCarton").GetInt32().Should().Be(10);
                item.GetProperty("weightKgs").GetDecimal().Should().Be(1.2m);
            }
        }
        finally
        {
            if (batchId is long id) await DeleteFixtureAsync(normalized, id);
        }
    }

    [Fact]
    public async Task PublicCatalogCompareRejectsInvalidNonEmptyItemsInsteadOfSilentlyDroppingThem()
    {
        // WHY: 该请求必须在访问数据库前完成校验；用不可达地址保证测试只验证边界行为。
        await using var dataSource = new NpgsqlDataSourceBuilder(
            "Host=127.0.0.1;Port=1;Database=sakurafilter_int_tests;Username=test;Password=test;Timeout=1")
            .Build();
        using var host = await CreateHostAsync(dataSource);

        using var response = await host.GetTestClient().GetAsync(
            "/api/public/oem-catalog/compare?oemNo1=SH-56212%2C%40%40%40");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("code").GetString().Should().Be("OEM_COMPARE_INVALID_ITEM");
    }

    [Fact]
    public async Task PublicCatalogCompareRejectsMoreThanSixDistinctItemsBeforeDatabaseAccess()
    {
        await using var dataSource = new NpgsqlDataSourceBuilder(
            "Host=127.0.0.1;Port=1;Database=sakurafilter_int_tests;Username=test;Password=test;Timeout=1")
            .Build();
        using var host = await CreateHostAsync(dataSource);

        using var response = await host.GetTestClient().GetAsync(
            "/api/public/oem-catalog/compare?oemNo1=A1%2CB2%2CC3%2CD4%2CE5%2CF6%2CG7");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("code").GetString().Should().Be("OEM_COMPARE_MAX_ITEMS");
    }

    [RequiresIsolatedOemCatalogDatabaseFact]
    public async Task SearchFiltersByD4AndH4WithConfiguredTolerance()
    {
        var connectionString = GetRequiredConnectionString();
        var suffix = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        var normalized = $"D4H4-{suffix}";
        var display = $"D4H4 {suffix}";
        long? batchId = null;
        await using var dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();
        try
        {
            batchId = await CreateFixtureAsync(normalized, display);
            await SetFixtureDimensionsAsync(normalized, 987.25m, 876.5m);
            using var host = await CreateHostAsync(dataSource);

            await AssertFixtureIsReturnedAsync(new { d4 = 987.25m });
            await AssertFixtureIsReturnedAsync(new { h4 = 876.5m });
            await AssertFixtureIsReturnedAsync(new { d4 = 987.25m, h4 = 876.5m, tolerance = 1 });

            using var matching = await host.GetTestClient().PostAsync("/api/public/oem-catalog/search",
                new StringContent(JsonSerializer.Serialize(new { q = normalized, d4 = 987.25m, h4 = 876.5m, tolerance = 1 }), Encoding.UTF8, "application/json"));
            matching.StatusCode.Should().Be(HttpStatusCode.OK);
            using var matchingBody = JsonDocument.Parse(await matching.Content.ReadAsStringAsync());
            matchingBody.RootElement.GetProperty("total").GetInt64().Should().Be(1);

            using var d4Mismatch = await host.GetTestClient().PostAsync("/api/public/oem-catalog/search",
                new StringContent(JsonSerializer.Serialize(new { q = normalized, d4 = 1000m, h4 = 876.5m, tolerance = 1 }), Encoding.UTF8, "application/json"));
            using var d4MismatchBody = JsonDocument.Parse(await d4Mismatch.Content.ReadAsStringAsync());
            d4MismatchBody.RootElement.GetProperty("total").GetInt64().Should().Be(0);

            using var h4Mismatch = await host.GetTestClient().PostAsync("/api/public/oem-catalog/search",
                new StringContent(JsonSerializer.Serialize(new { q = normalized, d4 = 987.25m, h4 = 900m, tolerance = 1 }), Encoding.UTF8, "application/json"));
            using var h4MismatchBody = JsonDocument.Parse(await h4Mismatch.Content.ReadAsStringAsync());
            h4MismatchBody.RootElement.GetProperty("total").GetInt64().Should().Be(0);

            async Task AssertFixtureIsReturnedAsync(object request)
            {
                using var response = await host.GetTestClient().PostAsync("/api/public/oem-catalog/search",
                    new StringContent(JsonSerializer.Serialize(request), Encoding.UTF8, "application/json"));
                response.StatusCode.Should().Be(HttpStatusCode.OK);
                using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                body.RootElement.GetProperty("hits").EnumerateArray()
                    .Any(hit => hit.GetProperty("key").GetString() == normalized).Should().BeTrue();
            }
        }
        finally
        {
            if (batchId is long createdBatchId)
                await DeleteFixtureAsync(normalized, createdBatchId);
        }
    }

    [RequiresIsolatedOemCatalogDatabaseFact]
    public async Task ApplicationsRejectAmbiguousOem3SeparatorAlias()
    {
        var connectionString = GetRequiredConnectionString();
        var suffix = Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        var firstOem = $"APPAMB{suffix} 1/23";
        var secondOem = $"APPAMB{suffix} 12/3";
        var alias = $"ALIAS-{suffix}";
        long? firstBatch = null;
        long? secondBatch = null;
        await using var dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();
        try
        {
            firstBatch = await CreateFixtureAsync(firstOem, firstOem);
            secondBatch = await CreateFixtureAsync(secondOem, secondOem);
            await CreateOem3AliasFixtureAsync(firstOem, firstBatch.Value, alias);
            await CreateOem3AliasFixtureAsync(secondOem, secondBatch.Value, alias);
            using var host = await CreateHostAsync(dataSource);

            using var response = await host.GetTestClient().GetAsync(
                $"/api/public/oem-catalog/applications/{Uri.EscapeDataString(alias)}?page=1&pageSize=10");

            response.StatusCode.Should().Be(HttpStatusCode.Conflict);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            body.RootElement.GetProperty("code").GetString().Should().Be("OEM_CATALOG_OEM_ALIAS_AMBIGUOUS");
        }
        finally
        {
            if (firstBatch is long first) await DeleteFixtureAsync(firstOem, first);
            if (secondBatch is long second) await DeleteFixtureAsync(secondOem, second);
        }
    }

    private string GetRequiredConnectionString()
    {
        if (_connectionString is null)
            throw new InvalidOperationException("集成测试已被特性过滤；若看到此错误，PG_TEST_CONNECTION_STRING 必须指向 sakurafilter_int_tests。");
        return _connectionString;
    }

    private static async Task<IHost> CreateHostAsync(NpgsqlDataSource dataSource) =>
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

    private async Task<long> CreateFixtureAsync(string normalized, string display)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var batch = new NpgsqlCommand("""
            INSERT INTO staging.import_batches (id, status) OVERRIDING SYSTEM VALUE
            SELECT COALESCE(MAX(id),0)+1,'completed' FROM staging.import_batches RETURNING id
            """, connection, transaction);
        var batchId = (long)(await batch.ExecuteScalarAsync())!;
        await using (var syncSequence = new NpgsqlCommand(
            "SELECT setval(pg_get_serial_sequence('staging.import_batches','id'),@id,true)", connection, transaction))
        {
            syncSequence.Parameters.AddWithValue("id", batchId);
            await syncSequence.ExecuteScalarAsync();
        }
        await using (var product = new NpgsqlCommand("""
            INSERT INTO catalog.oem_products (oem_no_1_normalized,oem_no_1_display,source_batch_id)
            VALUES (@normalized,@display,@batch_id)
            """, connection, transaction))
        {
            product.Parameters.AddWithValue("normalized", normalized);
            product.Parameters.AddWithValue("display", display);
            product.Parameters.AddWithValue("batch_id", batchId);
            await product.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
        return batchId;
    }

    private async Task CreateProductNameOverrideFixtureAsync(string normalized, string productName)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            INSERT INTO catalog.oem_product_overrides (oem_product_id, override_values, updated_by, change_reason)
            SELECT id, jsonb_build_object('productName1', @product_name), 'integration-test', 'search override regression'
            FROM catalog.oem_products WHERE oem_no_1_normalized=@normalized
            """, connection);
        command.Parameters.AddWithValue("product_name", productName);
        command.Parameters.AddWithValue("normalized", normalized);
        await command.ExecuteNonQueryAsync();
    }

    private async Task CreateMachineFixturesAsync(string normalized, long batchId, string suffix)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        foreach (var machine in new[]
        {
            (Brand: $"VISIBLE-{suffix}", Model: "ACTIVE-1", Category: "agriculture", Enabled: true),
            (Brand: $"HIDDEN-{suffix}", Model: "DISABLED-1", Category: "industrial", Enabled: false)
        })
        {
            await using (var dictionary = new NpgsqlCommand("""
                INSERT INTO catalog.oem_machine_dictionary
                    (source_batch_id,machine_brand,machine_model,machine_category,oem_product_count,application_row_count,
                     first_seen_at,last_seen_at,is_enabled,disabled_at,disabled_by)
                VALUES (@batch_id,@brand,@model,@category,1,1,now(),now(),@enabled,
                        CASE WHEN @enabled THEN NULL ELSE now() END,
                        CASE WHEN @enabled THEN NULL ELSE 'integration-test' END)
                """, connection, transaction))
            {
                dictionary.Parameters.AddWithValue("batch_id", batchId);
                dictionary.Parameters.AddWithValue("brand", machine.Brand);
                dictionary.Parameters.AddWithValue("model", machine.Model);
                dictionary.Parameters.AddWithValue("category", machine.Category);
                dictionary.Parameters.AddWithValue("enabled", machine.Enabled);
                await dictionary.ExecuteNonQueryAsync();
            }

            await using var application = new NpgsqlCommand("""
                INSERT INTO catalog.oem_machine_applications
                    (oem_product_id,source_batch_id,source_application_id,source_row_no,machine_brand,machine_model,
                     product_name_2,row_hash,raw_payload)
                SELECT id,@batch_id,@row_no,@row_no,@brand,@model,@product_name_2,lpad(@row_no::text,64,'0'),
                       jsonb_build_object('internalNote','fixture-only-secret')
                FROM catalog.oem_products WHERE oem_no_1_normalized=@normalized
                """, connection, transaction);
            application.Parameters.AddWithValue("batch_id", batchId);
            application.Parameters.AddWithValue("row_no", machine.Enabled ? 1 : 2);
            application.Parameters.AddWithValue("brand", machine.Brand);
            application.Parameters.AddWithValue("model", machine.Model);
            application.Parameters.AddWithValue("product_name_2", machine.Enabled ? $"VISIBLE-NAME-{suffix}" : $"HIDDEN-NAME-{suffix}");
            application.Parameters.AddWithValue("normalized", normalized);
            await application.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
    }

    // 🔧 regression(2026-12-14 P0): 带空格的 machine_name 必须能被按类型过滤命中。
    //   WHY: 后端参数 NormalizeText 会把 "Crawler tractor" 归一化为 "crawlertractor"（去掉非字母数字），
    //        若 SQL 列只做 lower()（保留空格 "crawler tractor"）则等值恒不成立 —— 450 个机型类型里
    //        294 个含空格全部点开 0 条，而用户随手点一下就能发现。此测试锁定"列与参数同口径归一化"。
    [RequiresIsolatedOemCatalogDatabaseFact]
    public async Task SearchByMachineNameWithSpacesMatchesNormalizedVariants()
    {
        var connectionString = GetRequiredConnectionString();
        var suffix = Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        var normalized = $"MNRE{suffix}";
        var display = $"MNRE {suffix}";
        // 含空格的机型类型名（真实生产数据如 "Crawler tractor"）
        var machineName = $"Crawler tractor {suffix}";
        long? batchId = null;
        await using var dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();
        try
        {
            batchId = await CreateFixtureAsync(normalized, display);
            await CreateMachineWithNameFixtureAsync(normalized, batchId.Value, suffix, machineName, enabled: true);
            // 对照组：禁用的同类机型，验证 is_enabled 仍生效
            var disabledName = $"Disabled Hauler {suffix}";
            await CreateMachineWithNameFixtureAsync(normalized, batchId.Value, suffix + "D", disabledName, enabled: false);

            using var host = await CreateHostAsync(dataSource);
            var client = host.GetTestClient();

            // 1) 原值（带空格）必须命中 —— 修复前这里恒 0
            await AssertMachineNameHitsAsync(client, machineName, expected: true);

            // 2) 大小写 + 空格归一化变体也应命中（与参数端 NormalizeText 同口径）
            await AssertMachineNameHitsAsync(client, machineName.ToUpperInvariant().Replace(" ", "-"), expected: true);
            await AssertMachineNameHitsAsync(client, machineName.Replace(" ", ""), expected: true);

            // 3) 禁用的机型类型不应命中
            await AssertMachineNameHitsAsync(client, disabledName, expected: false);

            async Task AssertMachineNameHitsAsync(HttpClient httpClient, string name, bool expected)
            {
                using var response = await httpClient.PostAsync("/api/public/oem-catalog/search",
                    new StringContent(JsonSerializer.Serialize(new { machineName = name, page = 1, pageSize = 10 }), Encoding.UTF8, "application/json"));
                response.StatusCode.Should().Be(HttpStatusCode.OK);
                using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                var hits = body.RootElement.GetProperty("hits").EnumerateArray().ToList();
                var found = hits.Any(hit => hit.GetProperty("key").GetString() == normalized);
                found.Should().Be(expected, $"machineName='{name}' 命中应={expected}");
            }
        }
        finally
        {
            if (batchId is long createdBatchId)
                await DeleteFixtureAsync(normalized, createdBatchId);
        }
    }

    // 🔧 regression(2026-12-14 用户体验): 搜索命中的品牌必须能在结果里直接核对。
    //   WHY: 用户按 PIUSI 搜索 → 结果卡片只显示产品名，命中的 PIUSI 只出现在详情页底部的
    //         "替代 OEM" 表格里 → 客户判定「这站没收录 PIUSI」并离开。
    //   覆盖三条通路：oemBrand 字段筛选 / 全局关键词 q / oemNo3 字段筛选，
    //   且命中的是 oemList 的**非首条**引用（真实数据里首个引用常是别的品牌）。
    [RequiresIsolatedOemCatalogDatabaseFact]
    public async Task SearchReturnsMatchedCrossReferenceBrandInHit()
    {
        var connectionString = GetRequiredConnectionString();
        var suffix = Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        var normalized = $"MATCH{suffix}";
        var display = $"MATCH {suffix}";
        var firstBrand = $"AAAFIRST {suffix}";
        var searchedBrand = $"PIUSI {suffix}";
        var searchedOem3 = $"OEM3-{suffix}";
        long? batchId = null;
        await using var dataSource = new NpgsqlDataSourceBuilder(connectionString).Build();
        try
        {
            batchId = await CreateFixtureAsync(normalized, display);
            // 首个引用故意放别的品牌 —— 与生产一致：详情顶部取第一条，客户搜的品牌常在后面
            await CreateCrossReferenceFixtureAsync(normalized, batchId.Value, firstBrand, $"FIRST-{suffix}", 1);
            await CreateCrossReferenceFixtureAsync(normalized, batchId.Value, searchedBrand, searchedOem3, 2);

            using var host = await CreateHostAsync(dataSource);
            var client = host.GetTestClient();
            var keyword = $"piusi-{suffix.ToLowerInvariant()}";

            // 1) OEM Brand 字段筛选
            await AssertMatchAsync(client, new { oemBrand = searchedBrand, page = 1, pageSize = 10 },
                "oemBrand", searchedBrand, searchedBrand);

            // 2) 全局关键词（大小写/连字符不敏感）—— 用户直接打品牌名的主路径
            await AssertMatchAsync(client, new { q = keyword, page = 1, pageSize = 10 },
                "oemBrand", searchedBrand, keyword);

            // 3) OEM 3 字段筛选
            await AssertMatchAsync(client, new { oemNo3 = searchedOem3, page = 1, pageSize = 10 },
                "oemNo3", searchedOem3, searchedOem3);

            async Task AssertMatchAsync(
                HttpClient httpClient, object payload, string expectedField, string expectedValue, string expectedQuery)
            {
                using var response = await httpClient.PostAsync("/api/public/oem-catalog/search",
                    new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));
                response.StatusCode.Should().Be(HttpStatusCode.OK);
                using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                var hit = body.RootElement.GetProperty("hits").EnumerateArray()
                    .Single(item => item.GetProperty("key").GetString() == normalized);
                hit.GetProperty("crossReferenceCount").GetInt32().Should().Be(2);
                var matches = hit.GetProperty("matches").EnumerateArray().ToList();
                matches.Should().NotBeEmpty($"{expectedField} 命中必须回填命中依据，否则客户无法核对");
                var match = matches.SingleOrDefault(m => m.GetProperty("field").GetString() == expectedField);
                match.ValueKind.Should().Be(JsonValueKind.Object, $"命中字段 {expectedField} 未出现在 matches 中");
                match.GetProperty("value").GetString().Should().Be(expectedValue);
                match.GetProperty("query").GetString().Should().Be(expectedQuery);
            }
        }
        finally
        {
            if (batchId is long createdBatchId)
                await DeleteFixtureAsync(normalized, createdBatchId);
        }
    }

    private async Task CreateCrossReferenceFixtureAsync(
        string normalized, long batchId, string brand, string oemNo3, int rowNo)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            INSERT INTO catalog.oem_cross_references
                (oem_product_id,source_batch_id,product_name_key,product_name_1,oem_brand_key,oem_brand,
                 oem_no_3_key,oem_no_3,source_row_nos,merged_source_row_count)
            SELECT id,@batch_id,@brand_key,'Test Product',@brand_key,@brand,@no3_key,@oem_no_3,ARRAY[@row_no],1
            FROM catalog.oem_products WHERE oem_no_1_normalized=@normalized
            """, connection);
        command.Parameters.AddWithValue("batch_id", batchId);
        command.Parameters.AddWithValue("brand_key", brand.ToLowerInvariant());
        command.Parameters.AddWithValue("brand", brand);
        command.Parameters.AddWithValue("no3_key", oemNo3.ToLowerInvariant());
        command.Parameters.AddWithValue("oem_no_3", oemNo3);
        command.Parameters.AddWithValue("row_no", rowNo);
        command.Parameters.AddWithValue("normalized", normalized);
        await command.ExecuteNonQueryAsync();
    }

    private async Task CreateMachineWithNameFixtureAsync(
        string normalized, long batchId, string suffix, string machineName, bool enabled)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var brand = $"NAMEBRAND-{suffix}";
        var model = $"NAMEMODEL-{suffix}";
        await using (var dictionary = new NpgsqlCommand("""
            INSERT INTO catalog.oem_machine_dictionary
                (source_batch_id,machine_brand,machine_model,machine_name,machine_category,oem_product_count,application_row_count,
                 first_seen_at,last_seen_at,is_enabled,disabled_at,disabled_by)
            VALUES (@batch_id,@brand,@model,@name,'agriculture',1,1,now(),now(),@enabled,
                    CASE WHEN @enabled THEN NULL ELSE now() END,
                    CASE WHEN @enabled THEN NULL ELSE 'integration-test' END)
            """, connection, transaction))
        {
            dictionary.Parameters.AddWithValue("batch_id", batchId);
            dictionary.Parameters.AddWithValue("brand", brand);
            dictionary.Parameters.AddWithValue("model", model);
            dictionary.Parameters.AddWithValue("name", machineName);
            dictionary.Parameters.AddWithValue("enabled", enabled);
            await dictionary.ExecuteNonQueryAsync();
        }
        await using (var application = new NpgsqlCommand("""
            INSERT INTO catalog.oem_machine_applications
                (oem_product_id,source_batch_id,source_application_id,source_row_no,machine_brand,machine_model,
                 product_name_2,row_hash,raw_payload)
            SELECT id,@batch_id,@row_no,@row_no,@brand,@model,'NAMEFIXTURE',lpad(@row_no::text,64,'0'),
                   jsonb_build_object('fixture','machine-name-regression')
            FROM catalog.oem_products WHERE oem_no_1_normalized=@normalized
            """, connection, transaction))
        {
            application.Parameters.AddWithValue("batch_id", batchId);
            application.Parameters.AddWithValue("row_no", enabled ? 11 : 12);
            application.Parameters.AddWithValue("brand", brand);
            application.Parameters.AddWithValue("model", model);
            application.Parameters.AddWithValue("normalized", normalized);
            await application.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
    }

    private async Task CreateOem3AliasFixtureAsync(string normalized, long batchId, string alias)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            INSERT INTO catalog.oem_cross_references
                (oem_product_id,source_batch_id,product_name_key,product_name_1,oem_brand_key,oem_brand,
                 oem_no_3_key,oem_no_3,source_row_nos,merged_source_row_count)
            SELECT id,@batch_id,@key,'Test Product',@key,'Test OEM Brand',@key,@alias,ARRAY[1],1
            FROM catalog.oem_products WHERE oem_no_1_normalized=@normalized
            """, connection);
        command.Parameters.AddWithValue("batch_id", batchId);
        command.Parameters.AddWithValue("key", alias.ToLowerInvariant());
        command.Parameters.AddWithValue("alias", alias);
        command.Parameters.AddWithValue("normalized", normalized);
        await command.ExecuteNonQueryAsync();
    }

    private async Task SetFixtureDimensionsAsync(string normalized, decimal d4, decimal h4)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("""
            UPDATE catalog.oem_products
            SET spec_payload = COALESCE(spec_payload, '{}'::jsonb) || jsonb_build_object('d4', @d4, 'h4', @h4)
            WHERE oem_no_1_normalized=@normalized
            """, connection);
        command.Parameters.AddWithValue("d4", d4);
        command.Parameters.AddWithValue("h4", h4);
        command.Parameters.AddWithValue("normalized", normalized);
        (await command.ExecuteNonQueryAsync()).Should().Be(1);
    }

    private async Task DeleteFixtureAsync(string normalized, long batchId)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var product = new NpgsqlCommand(
            "DELETE FROM catalog.oem_products WHERE oem_no_1_normalized=@normalized", connection, transaction))
        {
            product.Parameters.AddWithValue("normalized", normalized);
            await product.ExecuteNonQueryAsync();
        }
        await using (var dictionary = new NpgsqlCommand(
            "DELETE FROM catalog.oem_machine_dictionary WHERE source_batch_id=@id", connection, transaction))
        {
            dictionary.Parameters.AddWithValue("id", batchId);
            await dictionary.ExecuteNonQueryAsync();
        }
        await using (var batch = new NpgsqlCommand(
            "DELETE FROM staging.import_batches WHERE id=@id", connection, transaction))
        {
            batch.Parameters.AddWithValue("id", batchId);
            await batch.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
    }
}
