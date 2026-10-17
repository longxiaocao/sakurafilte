# Legacy ETL 边界

当前正式 OEM 数据导入以 OEM NO 1 为业务锚点，必须按以下顺序执行：

`staging -> clean -> catalog`

三份 Excel 的原始行先进入 `staging`，再由清洗函数合并和去重，最后发布到 `catalog`。MR.1 尚未由客户定义，因此正式导入不得生成或填充 MR.1。

`EtlImportService` 以及 `/api/etl/*`、`/api/admin/etl/trigger` 是旧版 JSONL 导入兼容入口，只能用于历史运维任务。它们直接写入 legacy `products/xrefs/apps` 表，不是本次三份 Excel 的正式导入路径。新增导入功能不得复用这些入口。

在 legacy 入口完全下线前，保留鉴权、限流和现有兼容行为；生产导入检查清单必须明确确认没有调用这些端点。
