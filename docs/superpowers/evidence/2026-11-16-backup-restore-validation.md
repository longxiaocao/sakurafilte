# 隔离备份恢复与 MR.1 数据核验（2026-11-16）

## 恢复过程

- 源文件：`_backups/sakurafilter-prod-pre049-20261114.dump`，233,566,183 bytes，SHA-256 `8C7C7BD6CC7D1C581BA8588359580580945B7050B971639F9151D22D8221412C`。
- 格式：PostgreSQL custom archive，dump source/version 16.15，418 个 TOC 对象。
- 目标：全新 PostgreSQL 16.15 容器 `sakura-restore-pg-20261116`、全新 named volume `sakura-restore-pgdata-20261116`、Docker internal-only network `sakura-restore-20261116`。无宿主机端口映射，未复用或覆盖候选/生产容器和卷。
- `pg_restore --no-owner --no-privileges --exit-on-error` 成功，耗时 264.8 秒；数据库大小约 3,093 MB。备份迁移记录 38 条，最高 `048_oem_separator_insensitive_search.sql`；当前生产为 39 条，最高 `049_sync_oem_brand_dictionary.sql`。恢复期间没有执行迁移。

## 关键表行数

| 查询对象 | 隔离恢复结果 | 当前生产只读结果 |
| --- | ---: | ---: |
| `catalog.oem_products` | 48,733 | 48,733 |
| `catalog.oem_mr1_mappings` | 0 | 0 |
| `public.products` | 48,733 | 48,733 |
| `public.product_images` | 0 | 0 |
| `catalog.oem_product_images` | 0 | 0 |
| `public.__sakura_migrations` | 38，最高 048 | 39，最高 049 |

## MR.1 语义发现（上线阻塞）

`catalog.oem_mr1_mappings` 当前与备份中均为空，说明新目录的 MR.1 维护映射为空。但旧兼容表 `public.products` 在备份及当前生产中均有 48,733 行 `mr_1` 非空。当前生产只读统计中，48,406 行 `mr_1` 与 `oem_no_normalized` 相同，327 行不同。`mr_1` 当前仍有唯一索引且重复值组为 0；这使旧 SEO 路由兼容有可能按历史值回查，但不能假设旧值一定是 OEM NO 1。迁移 `036_catalog_to_public_cutover.sql` 曾明确将 `catalog.oem_products.oem_key` 同时写入 `public.products.mr_1`，说明旧兼容层曾把 OEM 锚点复用为 MR.1；当前 327 行差异表明这两列后来并非始终同步，须进一步追溯数据来源，不能把所有旧 MR.1 都当作 OEM NO 1 的无害别名。

候选源码当前仍在 `PostgresSearchProvider` 中用 `p.mr_1` 搜索，并在 SEO 详情页按 `Product.Mr1` 查找同组 OEM 交叉号。只把数据库列置空会破坏现有搜索和详情关联；而保留非空又违背客户确认的 MR.1 语义。

客户已确认真实 MR.1 尚未设计、字段必须为空；所以“映射表为空”不足以证明系统遵循该语义。不能只在生产 SQL 中清空 `public.products.mr_1`：旧搜索、索引关联、详情路由或后台旧兼容路径可能依赖该字段。必须先追溯 327 个不同值的来源，并在代码与隔离恢复库中完成 OEM NO 1 作为实际关联键、MR.1 保持 NULL 的兼容迁移和回归，再拟定生产迁移；当前候选不能被判定为满足 MR.1 数据契约，生产保持 **NO-GO**。

本轮在当前正式数据库只执行显式 `BEGIN READ ONLY` 查询并 `COMMIT`，未写入生产。隔离实例、恢复 dump 和卷保留用于后续验证，没有清理。
