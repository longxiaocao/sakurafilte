# OEM 机型字典设计

## 背景

当前 `public.dict_machine` 是早期测试数据，不属于三个 OEM Excel 附件的正式数据。正式数据来自三个附件合并去重后的 `catalog.oem_machine_applications`。

## 目标

建立独立的 OEM 机型字典，作为当前机型树和 OEM 数据相关筛选的唯一来源；清理旧测试字典前保留可恢复备份。

## 数据模型

新增 `catalog.oem_machine_dictionary`：

- `id`：稳定主键
- `machine_brand`、`machine_model`、`machine_name`
- `machine_category`：沿用现有分类值，无法推断时为 `others`
- `oem_product_count`：关联 OEM 产品数
- `application_row_count`：关联适配明细数
- `source_batch_id`：来源导入批次
- `first_seen_at`、`last_seen_at`
- `(source_batch_id, machine_brand, machine_model)` 唯一约束

数据由 `catalog.oem_machine_applications` 聚合生成，刷新必须幂等，不允许后台手工编辑。

## 应用切换

机型树读取新表；旧 `dict_machine` 不再作为当前业务数据源。旧字典相关写接口停止使用，保留只读兼容接口或明确返回已归档提示，避免误写测试数据。

## 清理与回滚

切换前备份 `dict_machine`、`machine_mr1_bindings` 及相关元数据。确认新机型树和 OEM 筛选验证通过后，再清理旧测试数据；数据库备份保留用于回滚，不直接覆盖正式 OEM 数据。

## 验证

- 新字典机型数量、品牌/型号去重结果与 `catalog.oem_machine_applications` 一致；
- 机型树接口只返回新字典；
- OEM 产品与机型适配数量不变；
- 旧测试字典不再出现在默认界面；
- 后端构建、单元测试和相关前端契约测试通过。
