# engine_brand 脏数据上游清洗（2026-12-17）

## 问题

公开搜索 `engine-brand` 联想里出现非品牌脏值：`2024-01-01`（日期）、`97/68 Ec`（排放标准）、
`4Jj1-Tc` / `404J-E22T`（发动机型号错位）、`0Hv` / `2.7T` / `49 Awf`，共 7 组 45 条源记录。
客户输入对应前缀就会看到假品牌，属于客户可见缺陷。

## 根因（源 Excel + 生产库交叉验证）

客户源 Excel 机型区 `dataa0827.xlsx` 的 `Engine brand` 列本身混入了非品牌值，ETL 忠实导入。
这 45 条记录的 `engine_model` / `co2_emission_standard` / `production_date` 全空，
无法可靠还原到正确列，故采用「置 NULL、保留记录」的保守清洗（不删机器适配关系）。

## 关键发现：客户可见数据源是 catalog schema，不是 public

排查中走过弯路，记录的决定性事实：

| 路径 | 数据源 | 读写方式 |
|---|---|---|
| 公开联想 `/api/public/oem-catalog/typeahead`（engine-brand/model-name/engine-type） | `catalog.oem_machine_applications` | 实时 SQL，无缓存 |
| 公开搜索 / 详情 | `catalog.oem_*` 系列 | 实时 SQL |
| ETL 写入 | `public.machine_applications` | COPY |
| 联想字典 | `typeahead_dict`（ETL 重建） | 由 public 表 distinct 派生 |

数据链路：`源 Excel → staging.applications_raw → staging.applications_clean（清洗层）
→ catalog.oem_machine_applications（客户可见主源）→ public.machine_applications（036 派生）`。

`engine-brand` 联想走 `MachineTypeaheadSql`，直接查 `catalog.oem_machine_applications`
并 join `catalog.oem_machine_dictionary`（要求 is_enabled），**不经 typeahead_dict、不缓存**。
最初只清 `public` 表和 `typeahead_dict` 无效，正是因为它俩都不是联想的数据源。

## 处理（保守、可逆、防复发）

1. **备份**：`pre_cleanup_snapshot.sql`（public 45 行 + typeahead 7 + dict_engine 7 + catalog 45 行），
   `_backups/machine_applications_pre_engine_brand_cleanup_20261217.sql`（public 整表 107M，本地回滚兜底，不入库）。
2. **存量清理**（单事务，全部置 NULL / 删脏行，不删业务记录）：
   - `public.machine_applications`：UPDATE 45
   - `catalog.oem_machine_applications`：UPDATE 45（客户可见主源）
   - `typeahead_dict`：DELETE 7
   - `dict_engine`：DELETE 7（13515 → 13508）
3. **上游防复发**（两道防线）：
   - `backend/migrations/062_engine_brand_sanitize.sql`：在 `staging.applications_clean` 加
     BEFORE INSERT/UPDATE 触发器，命中规则即置 NULL；raw_payload 保留原值供审计。
     已应用到生产并验证（插入 `2024-01-01` → 自动变 NULL，测试事务回滚无残留）。
   - `EtlImportService.WriteAppStageRowAsync`：`SanitizeEngineBrand()` 在写 public 表前拦截。
4. **门禁断言**：`frontend/tests/functional/typeahead-search-consistency.spec.ts` 新增用例，
   断言 7 组脏值不出现在 engine-brand 联想（生产实测 2/2 通过）。

## 清洗规则（全量验证零误伤）

经生产库全量扫描：446 个 distinct engine_brand 中精确命中 7 组 45 行。
- ISO 日期 `^[0-9]{4}-[0-9]{2}-[0-9]{2}$`
- 排放标准 `^[0-9]+/[0-9]+ *ec$`
- 精确黑名单：`0Hv` / `2.7T` / `404J-E22T` / `49 Awf` / `4Jj1-Tc`

不用宽泛正则的原因：合法品牌含数字/斜杠（如 `Cummins QSB6.7`），宽泛规则会误伤。

## 验证

- 生产 API：7 组脏值查询全部返回 `[]`；正常品牌（Cummins/Kubota 等）不受影响。
- 生产 functional 门禁：typeahead-search-consistency 2/2 通过。
- ETL 单测：Etl.Tests 98 passed（含 23 条 SanitizeEngineBrand 用例）。
- 前端单测：372 passed / 1 skipped。
- 生产三容器 healthy，`https://localhost/health/ready` = 200。

## 决策说明

- 7 组脏值保留在 `raw_payload`（原始溯源），只清洗规范化列——审计可追溯，不篡改原始证据。
- `row_hash` 与 catalog 表未同步更新：该字段在 catalog 表无代码引用（仅 staging 层用），
  且 raw_payload 未变，不影响查询与去重。
- perf 库（压测数据）的同类脏值在 machine-brand 等字段，属 Faker 生成数据，与生产无关，未处理。
