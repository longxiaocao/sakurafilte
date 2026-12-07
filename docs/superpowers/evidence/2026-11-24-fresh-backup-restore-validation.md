# 2026-11-24 新鲜数据库备份与完整恢复验证

## 范围

- 目标是验证当前运行中的 `sakura-postgres`（PostgreSQL 16.15）可生成新归档，并验证归档能在隔离 PostgreSQL 16.15 中完整恢复。
- `pg_dump` 对源库只读；恢复实例使用一次性 Docker 容器、`--network none`、无宿主端口和只读归档挂载。
- 未访问或写入 R2/MinIO；未改动源数据库、生产容器、卷、网络规则或任务计划。

## 结果

- 新归档：`_backups/sakurafilter_20261124_144011.dump`，233,589,159 字节。
- SHA-256：`CCA63574035402812B33532EF613F8BBD3188C0315A1D24C2E1A2C50BE8ED858`。
- `pg_restore -l` 成功解析 429 个归档对象。
- 在临时 `postgres:16-alpine`（server version `16.15`）中完整恢复成功；恢复后只读核对：`products=48,733`、`cross_references=529,491`、`public.product_images=0`、`catalog.oem_product_images=0`。
- 临时容器 `sakura-pg16-restore-20261124-1440` 已清理；未清理旧备份（运行备份脚本时将保留期限显式设为 365,000 天）。

## 不覆盖的门槛

- 这是同机本地备份，不是独立故障域/异地副本；备份调度、成功告警、保留策略、RPO/RTO 仍未验收。
- 只验证 PostgreSQL 16.15。不能据此推断 PostgreSQL 17 兼容，也没有执行主版本升级。
- 图片表为空；此验证不覆盖 Meilisearch、R2 图片链路、正式 TLS、网络边界或应用回滚。

## 工具与命令

- 使用项目 `scripts/backup-db.sh --verify`，通过 Git for Windows Bash 执行；为避免脚本清理历史文件，显式设置 `KEEP_DAYS=365000`。
- 隔离恢复使用 Docker CLI 与 `postgres:16-alpine`；核对归档使用 `pg_restore -l`，业务数据计数使用 `psql` 只读查询。
