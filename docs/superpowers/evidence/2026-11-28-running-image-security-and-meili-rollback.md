# 2026-11-28 运行镜像安全扫描与 Meilisearch 回滚重建演练

## 范围与边界

- 只读扫描当前运行镜像；另在全新隔离网络和临时 tmpfs 容器中演练索引重建。
- 没有停止、重启、替换任何既有容器；没有连接生产数据库卷、写入 R2、读取或修改凭据。
- 临时源仅为 `sakurafilter-e2e` 项目的 `sakurafilter_int_tests` 数据库。该库核验到 `public.products` 与两张图片表均为 0 行；仅复制 schema 到临时 PostgreSQL，再插入 301 条 OEM 合成产品，全部 `mr_1 IS NULL`。
- 演练容器及专属网络销毁后，销毁前后既有运行容器集合一致（43 个）。本机生成的 API 演练镜像只用于本轮隔离验证，完成扫描和演练后已移除；它不是发布候选。

## 镜像漏洞扫描

扫描器为 Trivy 0.76.2，漏洞库 v2 更新于 2026-11-27 01:08 UTC；扫描时 Trivy 判断本地库仍是最新版本。按运行容器的精确 image ID 扫描，仅统计 CRITICAL/HIGH：

| 运行服务 | image ID | CRITICAL | HIGH | 结果文件 |
| --- | --- | ---: | ---: | --- |
| API | `sha256:fc08f3e63c5869a101d0819cce16480e2f5a76c638eae2d0ce1ff56c359257a5` | 0 | 0 | `2026-11-28-running-sakura-api-trivy-high-critical.json` |
| Web | `sha256:199532120bb388c391b32f79981e563250481daee4cfb98dbbc0468a0c6528a4` | 3 | 67 | `2026-11-28-running-sakura-web-trivy-high-critical.json` |
| PostgreSQL | `sha256:cf78e76683b9ca8c5733cbbdce6c9262b45b6767934dd0a95e671f9a0fc20685` | 1 | 63 | `2026-11-28-running-sakura-postgres-trivy-high-critical.json` |
| Meilisearch 1.12.8 | `sha256:c9fac23131cca4db95173d41cc50fd5639121ee381795528fdd7522d7978a7b8` | 2 | 21 | `2026-11-28-running-sakura-meili-trivy-high-critical.json` |
| MinIO | `sha256:14cea493d9a34af32f524e538b8346cf79f3321eff8e708c1e2960462bd8936e` | 9 | 127 | `2026-11-28-running-sakura-minio-trivy-high-critical.json` |
| Grafana 11.2.0 | `sha256:408afb9726de5122b00a2576763a8a57a3c86d5b0eff5305bc994ceb3eb96c3f` | 9 | 137 | `2026-11-28-running-sakura-grafana-trivy-high-critical.json` |
| Prometheus 2.55.0 | `sha256:378f4e03703557d1c6419e6caccf922f96e6d88a530f7431d66a4c4f4b1000fe` | 4 | 112 | `2026-11-28-running-sakura-prometheus-trivy-high-critical.json` |

本轮构建的隔离 API 镜像 `sha256:d546327040c035bda8595a489d8ebfb38f33c4c1f2c112a31e7ee6065bfaa06e` 和既有 Meilisearch 1.57.0 OpenSSL 候选 `sha256:c2ace308d37ec3703eb8c4fd4b063646fd7204a84370ddcf5344a8098fe0e66b` 均为 0 CRITICAL / 0 HIGH；对应报告分别为 `2026-11-28-candidate-api-rollback-rehearsal-trivy-high-critical.json` 和 `2026-11-28-candidate-meilisearch-openssl-minimal-trivy-high-critical.json`。API 演练镜像来自当时含未提交改动的工作区且无源码 revision 标签，不能冻结或部署。

尚未完成漏洞二进制可达性、实际功能启用、缓解措施和责任人/复查期限评审；这些数量不是“全部漏洞可利用”的结论，也不能据此视为风险已接受。

## 实际运行网络边界复核

- Web 的宿主机 80/443 绑定 `0.0.0.0` 与 `::`，为预期公开入口；外部防火墙/公网可达性本轮未探测。
- Grafana 3100 与 Prometheus 9090 仅绑定 `127.0.0.1`；API、PostgreSQL、Meilisearch、MinIO 没有宿主机端口映射。
- 容器虽共享 `sakura-prod_sakura-net`，Compose 元数据却分属多个项目/配置路径：API、Web、PostgreSQL、Grafana、Prometheus 标记为 `F:\sakurafilter-real\docker-compose.prod.yml`，而 Meilisearch、MinIO 标记为 `F:\sakurafilter-perf\docker-compose.prod.yml`。本轮没有读取外部工作区配置，也没有运行 Compose 操作；变更前需由运维核实唯一权威配置及部署归属。

## Meilisearch 候选升级与旧版回滚重建

- 使用当前工作区后端代码构建临时 API，隔离 PostgreSQL 只含 301 条合成记录，随后分别连接候选 Meilisearch 1.57.0 与基线 1.12.8。
- 1.57.0：通过受保护的 `POST /api/admin/etl/reindex-all`，完成 `直接=301、入队=0`，记录耗时约 1.24 秒；索引最终 301 条、停止索引状态正常。
- 模拟回退：销毁候选 Meili 临时实例，以空 tmpfs 启动旧版 1.12.8，并让同一 API 重新连接；调用同一全量重建端点，完成 `直接=301、入队=0`，记录耗时约 1.21 秒。旧索引最终 301 条、停止索引状态正常；按 `id = 731301` 筛选命中 1 条，文档的 `oem_no_1` 正确且 `mr_1` 仍为 null。
- 这证明在合成数据规模下，PostgreSQL 可作为 Meili 回退重建源；不证明生产规模的恢复耗时、真实数据字段覆盖或完整服务回滚。之前已验证的 1.57.0 dump 不兼容 1.12.8 问题仍然存在，回滚方案应依赖从 PostgreSQL 重建而非导入新版本 dump。

## 结论与后续

- 生产继续 **NO-GO**：Web、PostgreSQL、Meilisearch、MinIO、Grafana、Prometheus 运行镜像仍有 CRITICAL/HIGH 发现，风险评审未完成；Meilisearch 全量恢复只在 301 条合成数据上验证；Compose 权威来源需澄清。
- 下一步按 CVE 所属二进制和固定版本评估可达性/利用条件与缓解，再形成隔离候选；随后做真实规模恢复计时、运行配置差异复核及浏览器验收。不得将本记录视作生产变更授权。
