# 2026-12-02 生产 Compose 来源与容器标签审计

## 方法

- 只读检查 `F:\sakurafilter-real\docker-compose.prod.yml`、`scripts/deploy-prod.sh` 和 Docker 容器的 Compose 标签。
- 未打开或读取其他工作区文件；对 `F:\sakurafilter-perf` 仅记录 Docker 运行时标签中出现的路径。
- 未运行任何 Compose `up/down/restart` 命令；没有更改生产容器、卷、数据库、网络、凭据或端口。

## 运行时来源事实

| 容器 | Compose 项目 | 容器标签记录的配置来源 | 工作目录 |
| --- | --- | --- | --- |
| `sakura-api` | `sakurafilter-real` | `F:\sakurafilter-real\docker-compose.prod.yml` | `F:\sakurafilter-real` |
| `sakura-web` | `sakurafilter-real` | `F:\sakurafilter-real\docker-compose.prod.yml` | `F:\sakurafilter-real` |
| `sakura-postgres` | `sakura-prod` | `F:\sakurafilter-real\docker-compose.prod.yml` | `F:\sakurafilter-real` |
| `sakura-grafana` | `sakura-prod` | `F:\sakurafilter-real\docker-compose.prod.yml` | `F:\sakurafilter-real` |
| `sakura-prometheus` | `sakura-prod` | `F:\sakurafilter-real\docker-compose.prod.yml` | `F:\sakurafilter-real` |
| `sakura-minio` | `sakura-prod` | `F:\sakurafilter-perf\docker-compose.prod.yml` | `F:\sakurafilter-perf` |
| `sakura-meili` | `sakura-prod` | `F:\sakurafilter-perf\docker-compose.prod.yml` | `F:\sakurafilter-perf` |

这证明当前生产服务的实际 Compose 来源分裂：5 个服务由 `sakurafilter-real` 工作区配置标签记录，MinIO/Meilisearch 则记录为 `sakurafilter-perf`。虽然本工作区 `docker-compose.prod.yml` 也声明 MinIO/Meili，但这不能覆盖运行时明确的来源标签，也不能证明两边的镜像、卷、命令、密钥引用或策略一致。

## 部署流程一致性

- `scripts/deploy-prod.sh` 将 `COMPOSE_PROJECT_NAME` 默认设为 `sakurafilter-real`，并总是从当前 checkout 的 `docker-compose.prod.yml` 构造 Compose 命令。
- 部署脚本说明 API/Web 更新时使用 `--no-deps`，基础设施由其他 Compose 项目独立管理；然而 PG、Grafana、Prometheus 容器的标签记录为项目 `sakura-prod`，与该默认项目名不一致。
- MinIO/Meilisearch 运行标签进一步指向另一个工作区。脚本若以当前默认项目执行 API/Web 更新，虽然当前分支显式使用 `--no-deps`，但不能据此认定未来维护命令、配置变更或卷归属已统一。

## 风险和解除条件

- 目前还不能指定唯一的权威生产 Compose 文件，也不能据本工作区配置重建 MinIO/Meili。
- 在变更任何生产编排前，需要获准读取并对比实际标签所指的另一个工作区配置，或由运维负责人提供等价的受控导出；逐服务核对 image digest、网络、卷、端口、命令、环境变量**名称**（不导出值）、健康检查与数据保护策略。
- 随后需制定统一项目/配置迁移方案，在隔离克隆栈验证卷映射与回滚后，才可安排生产维护窗口。当前不执行迁移。
- **生产仍为 NO-GO。** 本审计只确认配置来源分裂，不代表服务当前故障。

## 工具

- CodeGraph context（返回无关索引结果后转为精确只读检查）。
- PowerShell 文件读取；Docker CLI `ps`/`inspect` 查看运行时标签、镜像及端口映射；未读取 `.env.prod` 或任何凭据值。
