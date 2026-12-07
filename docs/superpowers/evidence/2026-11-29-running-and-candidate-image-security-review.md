# 2026-11-29 运行镜像与候选镜像安全复核

## 范围和方法

- 只读检查 Docker 容器元数据，并对容器当前引用的精确 image ID 运行 Trivy 漏洞扫描；没有启动、停止或重建容器。
- Trivy 0.76.2，使用本机漏洞库（更新时间 2026-11-28 13:03:49 UTC），本次未更新漏洞库。
- 扫描仅包含 CRITICAL/HIGH；计数按 `漏洞 ID + 严重性` 去重。它代表扫描器命中，不等同于可利用性判断。
- 没有读取容器环境变量、生产凭据、数据库内容或其他工作区配置；没有写入 R2、修改 Compose/网络或提交代码。

## 当前容器精确镜像扫描

复核时七个已运行容器的 image ID 与 2026-11-28 记录相同。健康字段：API、Web、PostgreSQL、MinIO 为 healthy；Meilisearch、Grafana、Prometheus 未配置 Docker healthcheck，状态为 `none`，不能据此断言健康或不健康。

| 服务 | Image ID 前缀 | Critical | High | 报告 |
| --- | --- | ---: | ---: | --- |
| API | `fc08f3e63c58` | 0 | 0 | `2026-11-29-running-sakura-api-trivy-high-critical.json` |
| Web | `199532120bb3` | 2 | 59 | `2026-11-29-running-sakura-web-trivy-high-critical.json` |
| PostgreSQL | `cf78e76683b9` | 1 | 61 | `2026-11-29-running-sakura-postgres-trivy-high-critical.json` |
| Meilisearch | `c9fac23131cc` | 1 | 11 | `2026-11-29-running-sakura-meili-trivy-high-critical.json` |
| MinIO | `14cea493d9a3` | 7 | 71 | `2026-11-29-running-sakura-minio-trivy-high-critical.json` |
| Grafana | `408afb9726de` | 7 | 78 | `2026-11-29-running-sakura-grafana-trivy-high-critical.json` |
| Prometheus | `378f4e037035` | 2 | 54 | `2026-11-29-running-sakura-prometheus-trivy-high-critical.json` |

与 2026-11-28 旧报告逐项数量有变化；本表应作为当前这批精确 image ID 的新基线，不能把旧报告计数继续当作最新值。

## 已有升级候选复扫

候选均按本地 image ID 扫描，并记录仓库 digest；这里的 `latest` 只是本地获取时使用的标签，不能用于发布引用。

| 服务 | 固定候选 digest | Critical | High | 判断 |
| --- | --- | ---: | ---: | --- |
| Grafana | `docker.m.daocloud.io/grafana/grafana@sha256:0615ec4fbd4072004b7d86b46ded63013a74b7d6eb1119273dd89e8fa25c13cf` | 0 | 7 | 不作为最终候选；含 Go 标准库、Tempo、`x/net` 高危项 |
| Grafana 12.3.0 | `docker.m.daocloud.io/grafana/grafana@sha256:793c8719b0043ed885d1e75200a62d8adf63f0eae00f6f12b7a98eb7293a525c` | 6 | 88 | 拒绝；虽为固定 digest，但其发行时间较早，漏洞数显著高于已有 Grafana 候选 |
| Prometheus | `docker.m.daocloud.io/prom/prometheus@sha256:e04987641b57704f408e31f6373ba4138ecf27cb4a165d24aabb6c38fddd0f06` | 0 | 1 | 不作为最终候选；`golang.org/x/net` v0.61.0，扫描库给出的修复版本为 0.62.0 |
| Meilisearch | `sakurafilter-meilisearch@sha256:c2ace308d37ec3703eb8c4fd4b063646fd7204a84370ddcf5344a8098fe0e66b` | 0 | 0 | 仅通过镜像扫描；此前 301 条合成数据功能/重建演练不代表生产规模验收 |
| Grafana 13.3.2 | `docker.m.daocloud.io/grafana/grafana@sha256:1b8b4d34bde1e7c95dd639523a0dab6481f4d4e4b9727022c66f28cf3c708060` | 0 | 7 | 不作为最终候选；与已有 Grafana 候选的去重计数相同，仍包含 Go 标准库、Tempo 与 `golang.org/x/net` 项 |
| Prometheus 3.16.0 | `docker.m.daocloud.io/prom/prometheus@sha256:89c1a644817e9ad70fa2af76c84898e327c1de7063735f962e8313b1e28672c3` | 0 | 1 | 暂不采用；唯一去重 High 为 `CVE-2026-78661`（`golang.org/x/net` v0.61.0，修复版 0.62.0） |

候选扫描报告：`2026-11-29-grafana-candidate-trivy-high-critical.json`、`2026-11-29-grafana-12.3.0-candidate-trivy-high-critical.json`、`2026-11-29-grafana-13.3.2-candidate-trivy-high-critical.json`、`2026-11-29-prometheus-candidate-trivy-high-critical.json`、`2026-11-29-prometheus-3.16.0-candidate-trivy-high-critical.json`、`2026-11-29-meilisearch-candidate-trivy-high-critical.json`。

## 静态配置审查结论

- 生产 Compose 给 Grafana 配置的只读挂载是 `./docker/grafana/provisioning`；其中当前仓库可见的是 Prometheus 数据源配置。另一个 PostgreSQL 数据源配置位于 `monitoring/provisioning/datasources/postgres.yaml`，没有被此生产挂载使用。
- 因 Grafana 使用持久数据卷，仓库 Compose 不能证明卷内没有运维人员手动新增的数据源、插件或其他设置；也没有对生产卷作检查。因此 Grafana `CVE-2024-9264` 仍为 **needs_review**，最小待确认事实是实际运行 Grafana 的 SQL Expressions/DuckDB 可达条件和持久化配置状态。
- MinIO、Prometheus、Grafana 中的 gRPC 相关命中仍需根据对应二进制监听的 gRPC 服务端、具体受影响路径和运行时可达性逐项核实；扫描命中不是可利用性证明。
- Meilisearch/Web 报告中的 `CVE-2026-31789` 依赖 32 位平台，而复核镜像为 linux/amd64；该特定平台前提不适用于本批镜像。但同镜像仍有其他未闭环的高危项。
- Trivy 对部分镜像的 Alpine 3.21.3、3.20.5、3.19.1 发出停止维护警告。即使某些漏洞数量可通过逐项前提判断缩小，这些基础发行版也应通过升级到受支持分支的候选处理，不应以忽略扫描项作为长期方案。

## 判定与下一步

生产保持 **NO-GO**。本次对比的 Grafana 13.3.2 固定 digest 仍有 0 Critical/7 High，未优于已有 Grafana 候选；Prometheus 3.16.0 的 amd64 固定 digest 仍命中 `golang.org/x/net` 0.61.0 的一个去重 High（修复版本为 0.62.0），也不能直接作为最终候选。下一项应沿上游更新继续筛选 Grafana/Prometheus 已修复该依赖的正式版本，并为 Web、PostgreSQL、Meilisearch、MinIO 选择受支持基础并复扫；未达到扫描和风险接受条件前，不启动候选容器。之后才进入 `--network none`/独立 Compose 功能验收。Grafana 持久卷的 SQL Expressions/DuckDB 状态、MinIO/Prometheus/Grafana gRPC 路径、权威 Compose 来源和最终候选浏览器回归仍未关闭。
