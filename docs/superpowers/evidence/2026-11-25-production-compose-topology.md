# 生产 Compose 拓扑只读核验（2026-11-25）

本记录只来自 Docker inspect、network inspect 和容器内只读 DNS 查询；本轮没有执行 `up`、`down`、`stop`、`rm`、重启、卷操作或数据写入。

## 生产入口实际链路

| 角色 | 容器 | Compose project | 网络/IP | 镜像 |
| --- | --- | --- | --- | --- |
| API | `sakura-api` | `sakurafilter-real` | `sakura-prod_sakura-net` / `172.23.0.7` | `sakurafilter-api:candidate-r2-public-20261121-5943647-v2` |
| Web | `sakura-web` | `sakurafilter-real` | `sakura-prod_sakura-net` / `172.23.0.8` | `sakurafilter-web:1.0.58-523eeb6` |
| PostgreSQL | `sakura-postgres` | `sakura-prod` | `sakura-prod_sakura-net` / `172.23.0.3` | `postgres:16-alpine` |
| Meilisearch | `sakura-meili` | `sakura-prod` | `sakura-prod_sakura-net` / `172.23.0.2` | `getmeili/meilisearch:v1.12` |
| MinIO | `sakura-minio` | `sakura-prod` | `sakura-prod_sakura-net` / `172.23.0.6` | `minio/minio:latest` |

在 `sakura-api` 容器内只读执行 `getent hosts postgres meilisearch minio` 得到 `172.23.0.3`、`172.23.0.2`、`172.23.0.6`，证明生产 API 使用的是上述 `sakura-prod` 基础设施，而不是同机的开发/候选服务。

## 残留/隔离栈

`sakurafilter-real-postgres-1`、`sakurafilter-real-meilisearch-1`、`sakurafilter-real-minio-1` 位于独立 `sakurafilter-real_default`（`172.24.0.0/16`），其服务别名与生产网络隔离。其它 `sakura-candidate-*`、`sakura-release-*`、`sakurafilter-audit-*` 和 `sakurafilter-browser-e2e-*` 属候选、审计或回归用途；本记录不对其做清理判断。

## 仍未闭合的发布风险

- 运行 API/Web 镜像标签与 `.env.prod` 期望标签不一致。
- 运行 API/Web 镜像没有 `org.opencontainers.image.revision`，不能证明源码冻结关系。
- 基础设施由 `sakura-prod`/旧 `F:\\sakurafilter-perf` 编排管理，当前仓库发布脚本只允许 `--no-deps` 更新 API/Web；发布前仍需明确唯一编排责任和候选 digest。

结论：本证据支持“生产入口与残留栈已区分”，不构成生产 GO；不得据此执行部署或删除残留容器/卷。
