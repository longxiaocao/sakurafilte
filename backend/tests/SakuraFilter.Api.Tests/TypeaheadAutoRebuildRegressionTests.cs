using FluentAssertions;
using SakuraFilter.Etl;
using Xunit;

namespace SakuraFilter.Api.Tests;

/// <summary>
/// P1-交付门禁 (2026-08-21): ETL 自动刷新 typeahead_dict 快照 — 回归测试。
///
/// 背景: typeahead_dict 是公开自动补全的唯一数据源, 但 ETL 导入成功后不会自动刷新,
///   新导入数据自动补全长期找不到 (需手动 POST /api/admin/typeahead/rebuild)。
///   修复: TypeaheadDictRebuildService 单一来源；ADR #71 起 legacy EtlImportService 已退役，
///   typeahead 刷新保留手工入口 POST /api/admin/typeahead/rebuild。
///
/// 覆盖:
///   1. RebuildSql 覆盖全部 8 个 typeahead 字段 (oem-brand/oem-no2/oem-no3/machine-brand/
///      machine-model/model-name/engine-brand/engine-type) — 字段漏掉 = 自动补全缺候选
///   2. RebuildSql 幂等 (TRUNCATE + INSERT 开头, 可重复执行)
///   (ADR #71: legacy EtlImportService 已退役，原自动触发/构造函数回归用例一并移除；
///    正式目录导入后如需刷新 typeahead_dict 走 POST /api/admin/typeahead/rebuild 手工入口)
/// </summary>
public class TypeaheadAutoRebuildRegressionTests
{
    [Fact]
    public void FillSql_CoversAllEightTypeaheadFields()
    {
        // 覆盖: 公开自动补全的全部字段 — 任一漏掉, 该字段候选永远为空 (数据陈旧 P1)
        var expected = new[]
        {
            "'oem-brand'", "'oem-no2'", "'oem-no3'",
            "'machine-brand'", "'machine-model'", "'model-name'",
            "'engine-brand'", "'engine-type'"
        };
        foreach (var field in expected)
        {
            TypeaheadDictRebuildService.FillSql.Should().Contain(field,
                because: $"typeahead 字段 {field} 必须出现在重建 SQL 中");
        }
    }

    [Fact]
    public void FillSql_ReferencesAllThreeSourceTables()
    {
        // 覆盖: 数据源覆盖 products + cross_references + machine_applications
        //   products → oem-no2; cross_references → oem-brand/oem-no3;
        //   machine_applications → machine-brand/model-name/engine-brand/engine-type
        var sql = TypeaheadDictRebuildService.FillSql;
        sql.Should().Contain("FROM cross_references");
        sql.Should().Contain("FROM products");
        sql.Should().Contain("FROM machine_applications");
    }

    [Fact]
    public void RebuildAsync_IsAtomicSwap_NoTruncateOfLiveTable()
    {
        // 覆盖: 原子替换设计 — 不 TRUNCATE 线上表 (避免重建期间自动补全空窗),
        //   而是写临时表 + 事务内 DROP/RENAME 交换
        var type = typeof(TypeaheadDictRebuildService);
        var rebuild = type.GetMethod("RebuildAsync", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);
        rebuild.Should().NotBeNull();

        // FillSql 写入的是 typeahead_dict_new (临时表), 不直接碰线上表
        TypeaheadDictRebuildService.FillSql.Should().NotContain("TRUNCATE");
        TypeaheadDictRebuildService.FillSql.Should().Contain("typeahead_dict_new");
    }

    [Fact]
    public void IndexSql_UsesNewSuffix_ToAvoidSchemaWideIndexNameClash()
    {
        // 覆盖: 2026-08-21 实测踩坑 — PG 索引名 schema 级唯一, 线上 typeahead_dict 已有
        //   024 建的 ix_td_*_trgm; 若临时表用同名, CREATE INDEX IF NOT EXISTS 静默跳过,
        //   DROP 旧表时索引随删 → 切换后丢索引。必须用 _new 后缀再改回。
        var sql = TypeaheadDictRebuildService.IndexSql;
        sql.Should().Contain("ix_td_oem_brand_trgm_new");
        sql.Should().Contain("ix_td_engine_brand_trgm_new");
        // 不得在临时表上直接用正式名建索引 (schema 级索引名冲突 → CREATE IF NOT EXISTS 静默跳过)
        //   正确写法是 _new 后缀名 (如 ix_td_oem_brand_trgm_new ON typeahead_dict_new)
        sql.Should().NotContain("ix_td_oem_brand_trgm ON typeahead_dict_new");
        sql.Should().NotContain("ix_td_engine_brand_trgm ON typeahead_dict_new");
    }
}
