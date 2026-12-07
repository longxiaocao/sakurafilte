# 基础设施候选镜像离线筛查（2026-12-03）

## 范围与方法

- 只读检查本机已有镜像；未修改生产配置、容器、镜像标签、依赖或持久卷。
- Trivy 0.76.2，漏洞数据库更新时间 `2026-12-02T19:16:36Z`；扫描器跳过数据库更新，扫描镜像本地副本。
- 镜像版本通过 `docker run --rm --network none --read-only` 查询；容器无端口、无卷、无网络、退出即删除。
- 报告计数为 package finding 项，不等价于去重 CVE 数、可利用性结论或风险接受。

## 结果

| 本地候选 | 镜像 ID | 容器内版本 | Critical | High | Medium | Low | Unknown |
|---|---|---|---:|---:|---:|---:|---:|
| Grafana | `sha256:1b8b4d34bde1e7c95dd639523a0dab6481f4d4e4b9727022c66f28cf3c708060` | 13.3.2 | 0 | 23 | 55 | 9 | 4 |
| Prometheus | `sha256:89c1a644817e9ad70fa2af76c84898e327c1de7063735f962e8313b1e28672c3` | 3.16.0 | 0 | 2 | 4 | 0 | 2 |
| Meilisearch | `sha256:91bf09897482c17205c8faeca8daa8d57999fb9de20d862763cdfa92ba4ec790` | 1.57.0 | 0 | 7 | 12 | 8 | 0 |

候选 Trivy JSON 原始结果已归档：Grafana [`2026-12-03-trivy-candidate-grafana-13.3.2.json`](2026-12-03-trivy-candidate-grafana-13.3.2.json)、Prometheus [`2026-12-03-trivy-candidate-prometheus-3.16.0.json`](2026-12-03-trivy-candidate-prometheus-3.16.0.json)、Meilisearch [`2026-12-03-trivy-candidate-meilisearch-1.57.0.json`](2026-12-03-trivy-candidate-meilisearch-1.57.0.json)。Trivy DB `UpdatedAt=2026-12-02T19:16:36Z`。MinIO 生产镜像 `sha256:14cea493d9a34af32f524e538b8346cf79f3321eff8e708c1e2960462bd8936e` 的 2026-12-03 报告为 9 Critical / 127 High / 184 Medium / 33 Low / 4 Unknown；当前本机没有已确认的新 MinIO 候选，因此未用未经扫描/兼容验证的任意镜像替代。

同库对照：本地 Grafana 13.3.1 镜像 `sha256:0615ec4fbd4072004b7d86b46ded63013a74b7d6eb1119273dd89e8fa25c13cf` 复扫结果归档在 [`2026-12-03-trivy-candidate-grafana-13.3.1.json`](2026-12-03-trivy-candidate-grafana-13.3.1.json)，为 0 Critical / 28 High / 64 Medium / 9 Low / 6 Unknown。13.3.1 与 13.3.2 扫描到相同的 11 个去重 High CVE；条目数差异主要来自不同插件二进制中的重复命中，不能以总条目数单独决定采用哪版。

### 高危项初步归类（未关闭）

- Grafana 13.3.2 的 23 个 High package finding 去重后为 11 个 CVE：Alpine BusyBox/OpenSSL（3 个 CVE）和 Grafana 主程序/捆绑 datasource 插件 Go 二进制中的 OpenFGA、Tempo、Go stdlib、`golang.org/x/net`（8 个 CVE）。每个 package 的目标路径和版本见归档 JSON。仅凭镜像包含插件二进制无法证明其已加载或不可达；也不能据此关闭告警，需核对 Grafana 实际启用插件、上游影响范围和已修复 Grafana 构建版本。
- Prometheus 3.16.0 的两个 High package finding 去重后是一个 CVE：`CVE-2026-78661`，`golang.org/x/net v0.61.0`，报告修复版本 `v0.62.0`，分别位于 `prometheus` 与 `promtool`。这是嵌入式 Go 依赖；镜像层替换 Alpine 包不能修复，需确认上游是否发布带修复依赖的 Prometheus 构建。
- Meilisearch 1.57.0 的 7 个 High package finding 去重后为 3 个 CVE：OpenSSL QUIC 两项和 BusyBox httpd 一项。仅有系统包扫描命中，不足以证明 Meilisearch 可达这些代码路径；需以实际链接/运行组件和上游修复版本证据决定是否可接受。
- 隔离容器动态链接检查：Grafana 主程序及抽查的 Tempo、MySQL datasource Go 二进制不是动态程序；Meilisearch 主程序只链接 musl 与 libgcc，没有链接镜像中的 OpenSSL libssl/libcrypto。Grafana/Meilisearch 的 OpenSSL QUIC finding 因此不像是主服务可达依赖；但仍需确认镜像内其它辅助进程是否实际运行，不能仅凭这一项关闭扫描 finding。BusyBox CVE 描述要求 OpenRC 启动 httpd，而候选镜像按应用程序入口启动；仍须确认没有额外启动脚本开启该服务。
- 生产 MinIO 当前扫描中的 Critical 共 7 个去重 CVE；其中 `CVE-2026-33322`（OIDC JWT algorithm confusion）和 `CVE-2026-33419`（LDAP brute-force/user enumeration）直接指向 MinIO Go module `v0.0.0-20250907161309-07c3a429bfed+dirty`，报告没有提供修复版本。其余 Critical 包括 Go stdlib、gRPC 和 RabbitMQ AMQP client。
- MinIO 上游状态已重新只读核验：GitHub API 返回仓库 `archived=true`；最新 release 为 `RELEASE.2025-10-15T17-29-55Z`（发布于 2025-10-16）；Trivy 所关联的 `RELEASE.2026-03-17T21-25-16Z` release tag 查询返回 404。Docker Hub 的只读 manifest 查询超时，Daocloud manifest 查询返回 `denied`；没有拉取任何镜像。故当前没有可验证的上游修复镜像。
- 既有 [`2026-11-18-minio-security-mitigation.md`](2026-11-18-minio-security-mitigation.md) 记录 MinIO 运行时 OIDC/LDAP 关闭、当前 API 主存储使用 R2、但 MinIO 仍有旧图片兼容代理/管理测试用途。该是 11 月 18 日历史运行证据，本轮未读取生产凭据或配置，也未重验运行态；即使认证选项确实关闭，也不足以关闭该镜像其余 Critical/High findings。

## 结论与后续门槛

- Grafana / Prometheus / Meilisearch 镜像身份和版本已核对，扫描计数显著低于当前生产基线的报告计数，但三者仍有未处置 High finding；Prometheus 唯一 High 的上游版本与可达性分流见 `2026-12-03-prometheus-cve-2026-78661-triage.md`，风险仍未关闭。不能据此冻结或上线。
- MinIO 上游仓库归档且无公开可验证的新修复 release，官方 registry 当前也不可达；该项需要取得供应商可验证修复版本/适用性说明，或制定并验证替代对象存储迁移与 MinIO 退役方案。不能把已禁用 OIDC/LDAP 当成对整个镜像的风险接受。
- 本地镜像筛查不是部署验收；后续已在 `2026-12-03-infrastructure-candidate-functional-smoke.md` 完成隔离候选启动和最小 health/index/search 冒烟，但 dashboard/metrics 数据源检查、Meili 与应用兼容/恢复演练、MinIO 读写回归、干净源码构建绑定与回滚演练仍未完成。
- 生产保持 **NO-GO**。Docker Hub/registry 可达性与真实业务正向命中数据仍是独立阻塞，不能通过放宽生产操作来绕过。

## 关联历史证据

- `docs/superpowers/evidence/2026-12-03-trivy-production-current-image-rescan.md`
- `docs/superpowers/evidence/2026-11-29-grafana-13.3.2-candidate-trivy-high-critical.json`
- `docs/superpowers/evidence/2026-11-29-prometheus-3.16.0-candidate-trivy-high-critical.json`
- `docs/superpowers/evidence/2026-12-03-trivy-candidate-grafana-13.3.1.json`
- `docs/superpowers/evidence/2026-12-01-trivy-candidate-meilisearch-1.57.0.json`
- `docs/superpowers/evidence/2026-11-18-minio-security-mitigation.md`

## 工具

- CodeGraph context（主题匹配不佳后按约定回退）；PowerShell、Git、Docker CLI、Trivy 0.76.2。
