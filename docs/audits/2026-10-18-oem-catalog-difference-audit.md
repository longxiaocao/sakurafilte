# OEM Catalog 差异审计（2026-10-18）

## 结论

本次生产 Catalog 没有发现因发布过程丢失 OEM NO 1 锚点的证据。三份附件的非空 OEM NO 1 原始并集为 48,878 个展示形式；按生产目录的 `catalog.normalize_oem_no1()` 规则（忽略空白和格式差异）收敛后为 48,733 个唯一锚点，与 `catalog.oem_products` 的 48,733 行完全一致。

因此，原始并集与 Catalog 的差值 145 是同一 OEM NO 1 的不同书写形式，不是少导入 145 个产品。示例包括 `SH 63061` 与 `SH63061`、`SC 60123 CA` 与 `SC60123CA`。

## 只读核对结果

| 项目 | 数量 | 说明 |
| --- | ---: | --- |
| `data0827` 数据行 | 22,229 | 10,020 个唯一 OEM NO 1 |
| `OEM NUMBER0827` 数据行 | 529,630 | 529,501 行有 OEM NO 1，46,729 个唯一 OEM NO 1 |
| `dataa0827` 数据行 | 738,086 | 11,760 行缺 OEM NO 1，18,646 个非空唯一 OEM NO 1 |
| 三张来源表非空展示值并集 | 48,878 | 未做生产键归一化 |
| 三张来源表生产键归一化并集 | 48,733 | `catalog.normalize_oem_no1()` 后 |
| `catalog.oem_products` | 48,733 | 与归一化并集一致 |
| `catalog.oem_cross_references` | 529,499 | 与 `oem_numbers_clean` 一致 |
| `catalog.oem_machine_applications` | 709,843 | 仅挂接有 OEM NO 1 的 clean 行 |

## 异常归因

### 空 OEM NO 1

`staging.validation_issues` 共 11,889 条，全部为 `OEM_NO_1_EMPTY`：OEM 交叉号码来源 129 条、车型应用来源 11,760 条。它们保留在 raw/validation 层，没有被猜测性地挂到某个产品，因此不会进入 Catalog 主表。当前锚点策略是正确的；后续若业务允许，需要单独建设人工回填队列。

### 规格冲突

`staging.product_spec_field_conflicts` 共 245 条，字段全部为 `product_name_1`，涉及 980 条来源行。245 条候选值在忽略大小写和首尾空白后均只剩一个值，实际属于大小写格式差异（例如 `DIN Return Filter` / `Din Return Filter`），没有发现同一 OEM 的真实语义冲突。建议清洗层增加仅大小写差异的标记，并保留原始候选值供追溯。

### 车型重复

`applications_clean` 为 721,539 行，与清洗规则一致：只删除完全相同的整行，不按 OEM NO 1 合并车型。`SH 56212` 的多车型信息因此得到保留，不能按产品主表的一行模型来判断车型数量。

## 后续处理顺序

1. 不清空生产库，不重新导入当前已验证批次。
2. 为规格冲突增加“仅格式差异”分类，展示时可折叠原始候选值，禁止静默丢弃原文。
3. 为 11,889 条空锚点异常建立待回填队列；在客户确认前不自动补全 OEM NO 1。
4. 产品管理和机型字典继续只读使用 Catalog 数据，MR.1 保持空值，不从旧 `products` 表回填。
5. 下一轮导入前在独立 staging 库重跑上述四项计数，并把归一化并集与 Catalog 唯一键作为发布门禁。

本审计只执行了只读 SQL 和只读 Excel 统计，没有修改生产数据库、Catalog、Meilisearch 或 MinIO。

## 旧 `public.products` 表核对

生产旧表共有 48,733 行，其中 48,732 行可按 OEM 归一化键与当前 Catalog 重合，且这 48,732 行的 `mr_1` 全部非空；另有 1 行 `SC 60089` 没有对应的当前 OEM Catalog 锚点。该结果证明旧表是历史业务数据/测试数据，不能作为本批次正式导入结果，也不能把其中的 MR.1 反向填入当前 Catalog。产品管理页面继续读取 Catalog，并将 MR.1 显示为空，符合客户尚未定义 MR.1 编码的决定。
