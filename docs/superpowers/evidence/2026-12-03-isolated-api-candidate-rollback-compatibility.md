# 2026-12-03 隔离恢复栈 API 候选回滚兼容性只读验收

## 范围与隔离

- 目标仅为 Docker 网络 `sakurafilter-restore-go-20261130` 中的三代 API：r3、r4、r5。
- 三个 API、恢复 PostgreSQL `sakurafilter_restore` / `sakurafilter_reindex_trial` 和 Meilisearch 都处于同一隔离恢复网络；未连接生产网络。
- 没有停止、重启、重建或修改任何容器、卷、数据库、镜像标签或配置；没有读取密钥或环境文件，也没有访问正式 R2。
- 该栈使用镜像 `postgres:16-alpine`，仅用于此前建立的数据恢复演练。本次只读核实两个库的目录计数。

## 现场核对

| 候选 | 容器 | 镜像 | 镜像 revision | 状态 | Readiness |
|---|---|---|---|---|---|
| r5 | `sakurafilter-restore-api-go-20261130-r5` | `sakurafilter-api:candidate-go-20261130-r5` | `1cac14f52a3baa598345ea8df7562332c37742e6` | healthy，重启数 0 | HTTP 200，PG/Meili/fallback/backgroundServices 全部 healthy |
| r4 | `sakurafilter-restore-api-go-20261130-r4` | `sakurafilter-api:candidate-go-20261130-r4` | `1cac14f52a3baa598345ea8df7562332c37742e6` | healthy，重启数 0 | HTTP 200，PG/Meili/fallback/backgroundServices 全部 healthy |
| r3 | `sakurafilter-restore-api-go-20261130` | `sakurafilter-api:candidate-go-20261130-r3` | `1cac14f52a3baa598345ea8df7562332c37742e6` | healthy，重启数 0 | HTTP 200，PG/Meili/fallback/backgroundServices 全部 healthy |

- 三个 API 容器都仅加入网络 `sakurafilter-restore-go-20261130`，使用各自隔离网络别名 `restore-api-r5`、`restore-api-r4`、`restore-api`。
- PostgreSQL `sakurafilter-restore-postgres-go-20261130` 为 healthy；Meilisearch `sakurafilter-restore-meili-go-20261130` 仍运行。
- 恢复数据库 `sakurafilter_restore` 与 `sakurafilter_reindex_trial` 均只读核实为 `products=48,733`、`cross_references=529,491`。

## API 只读请求结果

分别在每个 API 容器内部请求 `GET /health/ready` 和 `POST /api/public/search/aggregate`（`q=filter`、`pageSize=1`，页码 1 和 2）。所有请求均成功：

| 候选 | Ready | 搜索页 1 | 搜索页 2 |
|---|---|---|---|
| r5 | HTTP 200，healthy | HTTP 200，total=1000，key=`HY 15267` | HTTP 200，total=1000，key=`HY 15225` |
| r4 | HTTP 200，healthy | HTTP 200，total=1000，key=`HY 15267` | HTTP 200，total=1000，key=`HY 15225` |
| r3 | HTTP 200，healthy | HTTP 200，total=1000，key=`HY 15267` | HTTP 200，total=1000，key=`HY 15225` |

## 结论与限制

- 当前证据支持：r3/r4/r5 在这套隔离恢复数据上均能连接 PostgreSQL 与 Meilisearch，完成聚合搜索及基础分页；三个候选返回的计数与样例键一致。
- 这不是生产切换或真实回滚演练：没有验证生产 Compose、生产网络、生产卷、生产数据迁移兼容性或流量切换，也没有对历史版本执行数据库迁移/降级。
- 不能仅凭相同 revision 标签推断镜像内容完全相同；本次记录的是镜像 ID 不同而 revision 标签相同。
- 整体生产结论仍是 **NO-GO**。Compose 来源统一、CVE 风险处置、干净候选 digest、独立 R2/TLS/网络/备份和正式维护/回滚验收仍需闭环。

## 工具

- CodeGraph 上下文查询；本任务索引返回内容与隔离 Compose/候选容器不相关，随后针对性检查了精确现场。
- PowerShell、Docker CLI（ps/inspect/exec）、容器内 curl、PostgreSQL `psql` 只读查询、Git 状态只读核对。
