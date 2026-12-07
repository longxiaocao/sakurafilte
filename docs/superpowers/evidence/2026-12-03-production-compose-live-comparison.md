# 2026-12-03 生产 Compose 配置与运行容器只读对照

## 范围与安全边界

- 只读比较当前生产容器的 Compose 标签、镜像引用、挂载、端口/网络及环境变量键；仅在进程内比较环境变量值，不打印或保存任何值。
- 解析 `F:\sakurafilter-real\docker-compose.prod.yml` 与容器标签指向的 `F:\sakurafilter-perf\docker-compose.prod.yml`；Compose 在内存中加载 `.env.prod` 做插值比较，但没有直接查看、打印或保存文件文本及任何凭据值。
- 未运行 Compose `up/down/restart`，未变更生产容器、卷、数据库、网络、凭据或对象存储。

## 运行来源和镜像

| 服务 | 运行项目/Compose 标签来源 | 运行镜像 | `F:\sakurafilter-real` 当前解析配置镜像 |
| --- | --- | --- | --- |
| API | `sakurafilter-real` / `F:\sakurafilter-real\docker-compose.prod.yml` | `candidate-r2-public-20261121-5943647-v2` | `1.0.60-a73d0a6` |
| Web | `sakurafilter-real` / `F:\sakurafilter-real\docker-compose.prod.yml` | `1.0.58-523eeb6` | `1.0.67-061833c` |
| PostgreSQL | `sakura-prod` / `F:\sakurafilter-real\docker-compose.prod.yml` | `postgres:16-alpine` | `postgres:16-alpine` |
| Grafana | `sakura-prod` / `F:\sakurafilter-real\docker-compose.prod.yml` | `grafana/grafana:11.2.0` | `grafana/grafana:11.2.0` |
| Prometheus | `sakura-prod` / `F:\sakurafilter-real\docker-compose.prod.yml` | `prom/prometheus:v2.55.0` | `prom/prometheus:v2.55.0` |
| MinIO | `sakura-prod` / `F:\sakurafilter-perf\docker-compose.prod.yml` | `minio/minio:latest` | `minio/minio:latest` |
| Meilisearch | `sakura-prod` / `F:\sakurafilter-perf\docker-compose.prod.yml` | `getmeili/meilisearch:v1.12` | `getmeili/meilisearch:v1.12` |

当前工作区 `master` 的 HEAD 为 `1cac14f`，且工作区仍有大量未提交/未跟踪内容。当前 real 配置解析出的 API/Web 目标 tag 对应本机镜像创建时间分别为 2026-10-30 和 2026-10-24；检查的四个 API/Web 运行及目标镜像均缺少 `org.opencontainers.image.revision`。本轮只记录本机 image ID，没有证明这些镜像对应当前 HEAD、dirty worktree 或可拉取的注册表 digest。

## 发现

1. 运行 Compose 来源仍分裂。虽然 `F:\sakurafilter-real` 文件声明全部服务，运行中的 MinIO 与 Meilisearch 标签仍指向 `F:\sakurafilter-perf`。不能仅凭另一份文件也声明同名服务就把运行来源认定为已统一。
2. 当前 real 配置下 API/Web 目标镜像与运行镜像不同；这只是配置/运行漂移证据，不授权或建议在生产直接更新。
3. API 运行容器仍有只读 `/tmp/etl` 挂载，当前 real Compose 已不再声明该路径。需要在隔离演练中确认重建 API 后的 ETL 行为，不应在生产直接改变容器。
4. MinIO 与 Meilisearch 的 real/perf 当前 Compose 中，镜像、命令、端口、网络、健康检查、重启策略和卷目标一致；但两份解析配置的环境变量值在 `MINIO_ROOT_USER`、`MINIO_ROOT_PASSWORD`、`MEILI_MASTER_KEY` 上不同。仅运行容器的值与 real 配置做了内存比较，未发现这些键的值不一致；本记录不保存具体值。Perf 配置不应被用于重建这些容器。
5. Compose 配置均可解析；生产入口脚本仍默认以 `sakurafilter-real` 项目更新 API/Web，并使用 `--no-deps`，因此本轮没有触发基础设施重建。
6. 目标 API/Web tag 虽能在本机找到，但没有源码 revision 标签，且创建时间明显早于本轮验收；不能作为本次 dirty worktree 的可追溯候选镜像。

## 判定与下一步

- 生产仍为 **NO-GO**。源码/镜像可追溯门槛未满足，且 API/Web 标签落后于当前 `.env.prod` 解析出的目标标签；这些差异必须进入明确的候选冻结和隔离回归流程。
- Compose 来源问题仍未闭环：须确定唯一权威配置，设计同项目名/现有卷的隔离克隆演练，并在受控窗口后才能协调容器标签来源；禁止现在对生产执行重建。
- 候选冻结仍未完成：先审阅/冻结源码差异并确定提交 revision，再以该 revision 构建 API/Web 镜像、校验 OCI revision 与不可变 digest，并在隔离栈验证；不得使用本机已有旧 tag 冒充候选。
- 镜像漏洞、R2、受信 TLS、备份恢复及回滚演练等阻塞仍独立存在。

## 工具

- CodeGraph context 返回 `spike-test` 无关结果后，按项目规则使用定向文件读取。
- PowerShell、Git、Docker CLI `compose config`/`inspect`；所有密钥值仅在进程内比较，未打印、保存或写入证据。
