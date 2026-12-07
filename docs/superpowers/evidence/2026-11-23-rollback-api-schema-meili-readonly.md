# 2026-11-23 旧 API 对隔离新 schema 的只读回滚兼容演练

## 范围与安全边界

- 本次仅检查并调用现存容器 `sakura-candidate-rollback-api-20261117`、`sakura-restore-pg-20261116` 及其隔离 Meilisearch；不运行迁移、不重建索引、不写数据库、不触碰 R2/MinIO 对象，也不重启或替换任何容器。
- 回滚 API 配置 `Db__AutoMigrateOnStartup=false`、`Storage__Provider=minio`，数据库为独立名称 `sakurafilter_candidate_20261117`，网络包含 `sakura-restore-20261116`。其 Meilisearch 在 `sakurafilter-audit-20261111_default` 网络上的审计栈中，不是生产 `sakura-meili`。
- PostgreSQL 使用专用卷 `sakura-restore-pgdata-20261116`。此证据只能确认运行隔离和专用卷，不能证明该卷来自哪一份生产备份，亦不能替代正式备份恢复演练。

## 只读核验

- 生产 PostgreSQL `sakurafilter`：17 条 EF migration，最新 `20261002235022_SyncTypeaheadAndMr1BindingExclusions`；39 条 SQL migration，最新 `049_sync_oem_brand_dictionary.sql`。
- 隔离候选 PostgreSQL `sakurafilter_candidate_20261117`：同样 17 条 EF migration，最新版本与生产相同；41 条 SQL migration，最新 `051_separate_mr1_from_oem_anchor.sql`。因此隔离库比当前生产 SQL schema 多两条迁移。
- 隔离库 `public.products` 与 `catalog.oem_products` 各约 48,733 行；`public.product_images` 与 `catalog.oem_product_images` 均为 0 行。所有 SQL 查询都在 `default_transaction_read_only=on` 下执行。
- 旧回滚 API `/health/ready` 返回 healthy，PostgreSQL、Meilisearch、fallback 与后台服务检查均 healthy。`GET /api/public/product/SH56212` 返回 HTTP 200。
- 从隔离库只读选取一条已发布 cross-reference OEM（不在记录中保存其值），向旧 API `POST /api/public/search/batch-oem` 发送单项请求，响应 `total=1, hits=1, miss=0`。这是旧 API 在多两条 SQL schema 的隔离数据库和独立 Meilisearch 下的最小读路径兼容证据。

## 结论与限制

- 已验证旧 API 能健康启动并对较新 schema 执行公开详情读取和真实样本批量 OEM 查询；该受限读路径演练通过。
- 未验证写路径、管理员全量路径、正式备份恢复来源/可恢复性、生产当前 Meilisearch 索引内容与旧 API 混合版本一致性、完整浏览器矩阵、R2 图片链路；不等于完整回滚或生产 GO。
- 独立 `release` PostgreSQL 卷来源未验证，未对其执行访问或写入；本轮没有依赖该环境。

## 独立生产备份恢复副本演练

- 只读检查 `_backups/sakurafilter-prod-pre049-20261114.dump`：233,566,183 字节，`pg_restore --list` 可读取 414 个归档对象；仅此检查不代表恢复成功。
- 将该归档恢复到新建的 `sakura-rollback-verify-20261123` PostgreSQL 专用卷。恢复命令首次因临时认证配置不匹配未恢复业务表；发现后停止测试、检查空库，并用一次性随机角色密码重新执行 `pg_restore --exit-on-error`，最终成功。未复用、覆盖或连接现有生产/候选数据库卷。
- 恢复后只读核对：17 条 EF migrations，38 条 SQL migrations，最新 `048_oem_separator_insensitive_search.sql`；`public.products=48,733`、`public.cross_references=529,491`、`catalog.oem_products=48,733`、两张图片表均为 0。
- 在该副本同一 `--internal` Docker 网络中运行旧镜像 `sakurafilter-api:1.0.60-a73d0a6`、临时 Meilisearch 1.12。API 使用一次性随机 JWT/Admin/Meili/MinIO 测试凭据、只读 rootfs、`CapDrop=ALL` 与 `no-new-privileges`，且 `Db__AutoMigrateOnStartup=false`。API readiness healthy；来自恢复库的已发布 OEM 样本批量查询 `1/1` 命中；详情 `SH56212` 返回 HTTP 200。Meili 为干净空索引，因此这些结果证明 API/PG schema 读路径及启动兼容，不证明旧索引内容与生产一致。
- 测试结束后删除本轮创建的 API、Meili、PostgreSQL 容器、恢复卷和 internal 网络，并确认均无残留。恢复源文件未修改。
- 该备份只到 048，而当前生产已到 049、候选隔离库已到 051。故本演练证明旧 API 可在较早恢复点工作，不代表它对生产当前/更高 schema 可完整回滚；仍须在经批准的数据边界内补验生产 049 及新增 050/051 的兼容策略，并核实备份恢复点和 RPO 是否可接受。

## 049 迁移后的旧 API 兼容复验

- 在另一个全新临时卷上重新完整恢复同一归档；等待 `pg_restore --exit-on-error` 完成后才继续，避免把仍在恢复中的数据库误判为完整 schema。
- 在一次性恢复副本上执行仓库原始 `049_sync_oem_brand_dictionary.sql`，事务成功，补录 2,036 个实际引用品牌，OEM 品牌字典总量达到 4,736。迁移只应用于此次临时恢复副本。
- 旧 API 镜像 `sakurafilter-api:1.0.60-a73d0a6` 在新 Meili 空索引及临时配置下启动，`Db__AutoMigrateOnStartup=false`；API readiness healthy，已发布 OEM 真样本批量查询 1/1 命中，详情 `SH56212` 返回 HTTP 200。
- 该次测试的 API、Meili、PG 容器、恢复卷和 internal 网络均已清理确认。此结果只证明旧 API 对 049 后只读路径兼容；不覆盖 050/051、Meili 原索引回滚一致性、写路径及图片链路。
