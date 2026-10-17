# OEM NO 1 导入基线审计

## 审计范围

本次只读取生产 PostgreSQL 的统计信息，并对三份 Excel 执行 ETL dry-run；没有写入生产库、没有清理历史数据、没有执行 catalog cutover。

## 三份正式附件 dry-run

| 来源 | 源行数 | 可暂存行数 | 重复行 | OEM NO 1 为空 | 问题行 |
| --- | ---: | ---: | ---: | ---: | ---: |
| `data0827 - 副本.xlsx`（规格） | 22,229 | 22,229 | 0 | 0 | 0 |
| `OEM NUMBER0827 - 副本.xlsx`（OEM 关系） | 529,630 | 529,630 | 0 | 129 | 129 |
| `dataa0827 - 副本.xlsx`（机型适配） | 738,086 | 721,539 | 16,547 | 11,760 | 11,760 |
| **合计** | **1,289,945** | **1,273,398** | **16,547** | **11,889** | **11,889** |

缺少 OEM NO 1 的行被保留为 validation issue 候选，不能自动归并到任意产品。应用表的重复判定使用完整行哈希；相同 OEM NO 1 下不同机型行仍保留。

## 当前生产库只读快照

执行时间：2026-10-17（本地 Asia/Shanghai）。

```sql
SELECT 'legacy_products', count(*),
       count(*) FILTER (WHERE mr_1 IS NULL),
       count(*) FILTER (WHERE oem_no_normalized IS NULL)
FROM public.products
UNION ALL
SELECT 'catalog_oem_products', count(*), NULL, NULL
FROM catalog.oem_products
UNION ALL
SELECT 'catalog_mr1_active', count(*), NULL, NULL
FROM catalog.oem_mr1_mappings
WHERE ended_at IS NULL;
```

结果：`public.products=48,733`，其中 `mr_1` 非空 48,733；`catalog.oem_products=48,733`；活动 MR1 映射为 0。历史 `public.products.mr_1` 与 OEM 锚点高度重合，不能当作本次正式附件已按新规则导入的证据。

## 处理结论

1. 新正式导入应继续使用 `staging -> clean -> catalog` 管线，按 OEM NO 1 合并，MR1 保持空。
2. 11,889 条缺少锚点的原始行必须在发布前单独处理或明确排除。
3. 旧 `EtlImportService` 的 `products/xrefs/apps` 路径仍按 MR1 关联，不能作为本次正式导入路径。
4. 任何 `public` 清理或 `036_catalog_to_public_cutover.sql` 执行都必须另行备份、审批并提供回滚脚本。

## 隔离演练结果（2026-10-17）

已在独立数据库 `sakurafilter_oem_test_20261017` 完成：

- `stage-import` 成功，批次 1 的三份源行数、重复数和问题数与 dry-run 完全一致。
- `stage-clean` 首次因客户端连接取消中断，数据库日志显示中断发生在复制 721,539 条 applications 到 clean 层时；随后在 `statement_timeout=0` 下重跑成功。
- `stage-publish-oem-catalog` 在写入 catalog 时失败，PostgreSQL 返回 `42501: could not write block ... Read-only file system`，随后数据库容器停止。该失败属于 Docker/数据库卷基础设施故障，不能据此判定发布 SQL 或数据内容失败。

因此本次演练已经验证 staging 导入和 clean 合并，但 catalog 发布仍需在 PostgreSQL 卷恢复可写后重跑并完成行数核验；生产库未被写入。

## 恢复后的 catalog 发布核验

Docker/PostgreSQL 恢复后，隔离批次 1 已从 clean 层继续发布成功：

| 项目 | 数量 |
| --- | ---: |
| catalog OEM 产品 | 48,733 |
| catalog 交叉引用 | 529,499 |
| catalog 机型适配 | 709,843 |
| 活动 MR1 映射 | 0 |
| 规格字段冲突记录 | 245 |
| 同一归一化锚点的展示变体 | 626 |

一致性检查使用 `catalog.normalize_oem_no1` 比较归一化键，结果为：全部 48,733 个有效锚点均可映射到 catalog 产品；交叉引用和机型适配均无有效锚点孤儿。应用 clean 层中的 11,696 条 OEM NO 1 为空的行没有发布到 catalog，符合“不得猜测锚点”的规则。

本次演练未触碰生产库，也未执行 `036_catalog_to_public_cutover.sql`。
