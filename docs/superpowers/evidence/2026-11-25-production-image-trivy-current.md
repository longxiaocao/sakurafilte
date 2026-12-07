# 2026-11-25 运行镜像 Trivy 复扫

## 范围与方法

- Trivy 0.76.2；漏洞库 v2 在 `2026-11-24T19:04:37Z` 更新，`NextUpdate=2026-11-25T19:04:37Z`。首次默认镜像站连接超时，随后从 `ghcr.io/aquasecurity/trivy-db:2` 下载成功。
- 使用 `--scanners vuln --skip-db-update --format json` 扫描当前生产样式容器实际引用的 7 个本地镜像；JSON 原始报告与本文件同目录，文件名为 `2026-11-25-trivy-<service>-production.json`。
- 统计按唯一 Vulnerability ID 去重；Trivy 发现不等于可利用结论，须结合包、架构、配置、网络和调用路径审查。

## 当前运行镜像结果

| 服务 | 镜像 | 唯一 CVE | Critical | High | Medium | Low | 初步暴露面 |
|---|---|---:|---:|---:|---:|---:|---|
| API | `sakurafilter-api:candidate-r2-public-20261121-5943647-v2` | 26 | 0 | 0 | 22 | 4 | 仅 Docker 网络；无宿主端口；镜像无源码 revision label |
| Web | `sakurafilter-web:1.0.58-523eeb6` | 147 | 2 | 52 | 68 | 25 | 宿主 `0.0.0.0` 与 `::` 的 80/443；本机网络类别为 Public |
| PostgreSQL | `postgres:16-alpine` | 114 | 1 | 55 | 46 | 11 | 容器网络内部；未发布宿主端口 |
| MinIO | `minio/minio:latest` | 184 | 7 | 71 | 86 | 18 | 正式样式容器内部端口；本机另有开发 MinIO 绑定宿主 9000/9001 |
| Meilisearch | `getmeili/meilisearch:v1.12` | 37 | 1 | 11 | 11 | 14 | 容器网络内部；未发布宿主端口 |
| Grafana | `grafana/grafana:11.2.0` | 214 | 7 | 78 | 102 | 25 | 仅宿主 `127.0.0.1:3100` |
| Prometheus | `prom/prometheus:v2.55.0` | 127 | 2 | 54 | 62 | 7 | 仅宿主 `127.0.0.1:9090` |

扫描结果显示多项具备修复版本；MinIO、Grafana、Prometheus 部分发现无修复版本。Web 镜像使用 Alpine 3.21.3、Meilisearch 使用 Alpine 3.20.5、Grafana 使用 Alpine 3.19.1，Trivy 提示其基础发行版已停止支持或检测可能不足，应先替换/重建候选再回归。当前生产 Web 有 54 个唯一 High/Critical ID；不能用仅 0 High/Critical 的 dirty Web 候选报告替代生产镜像审查。

## 适用性线索（尚非豁免）

- Web 的两个 Critical 包含 OpenSSL 32 位 X.509 处理问题；需用实际镜像架构及 Nginx/TLS 调用面复核，不能仅凭“可能是 64 位”免除。
- PostgreSQL 的 Critical 命中 `usr/local/bin/gosu` 内静态 Go 标准库；须确认该辅助程序路径和 TLS 功能可达性。
- MinIO 的 OIDC JWT 与 LDAP 用户枚举发现对应可选 provider；已知当前运行配置 LDAP/OIDC/AMQP disabled，但重审前不得据此全面豁免 MinIO 发现。
- Grafana Critical `CVE-2024-9264` 命中版本 11.2.0，扫描器给出 11.2.2+security-01 等修复版本；虽然当前仅 loopback 绑定，仍需修复/复核而非直接忽略。
- Prometheus 与 MinIO 的部分 Go/gRPC/TLS 发现位于二进制中；分别结合监听面、认证、调用路径及已知配置确定风险。

## 本地更新镜像候选（仅静态扫描与版本探针）

下列镜像已经存在于本机缓存，来源 tag 使用 `docker.m.daocloud.io` 代理；执行了 Trivy 扫描及离线 `--version` 探针，没有启动服务、加载配置或挂载数据卷。

| 组件 | 候选版本 | 本地镜像 ID | 唯一 CVE | Critical | High | 版本探针 |
|---|---|---|---:|---:|---:|---|
| Grafana | 13.3.1 | `sha256:0615ec4fbd4072004b7d86b46ded63013a74b7d6eb1119273dd89e8fa25c13cf` | 27 | 0 | 7 | 通过 |
| Prometheus | 3.16.0 | `sha256:e04987641b57704f408e31f6373ba4138ecf27cb4a165d24aabb6c38fddd0f06` | 4 | 0 | 1 | 通过 |
| Meilisearch | 1.57.0 | `sha256:91bf09897482c17205c8faeca8daa8d57999fb9de20d862763cdfa92ba4ec790` | 5 | 0 | 0 | 通过 |

候选原始报告：`2026-11-25-trivy-grafana-latest-candidate.json`、`2026-11-25-trivy-prometheus-latest-candidate.json`、`2026-11-25-trivy-meilisearch-1.57.0-candidate.json`。这些结果远优于对应旧运行 tag，但代理仓库的 tag/`org.opencontainers.image.source` 标签不是签名或官方 digest 证明；暂不升级。Grafana 仍有 7 个 High、Prometheus 仍有 1 个 High。尚未做服务启动、配置加载、API/索引兼容、持久数据迁移、备份恢复或业务回归。当前没有本地 PostgreSQL 17 Alpine 候选；PostgreSQL 16→17 属 major upgrade，不能把换 tag 当作安全修复。

Meilisearch 1.57.0 额外完成一次临时功能冒烟：在 Docker `--internal` 网络中启动候选和一次性 Alpine HTTP 客户端；没有外网、宿主发布端口或数据卷，analytics disabled，使用本轮随机临时 master key。health=available；创建索引、添加文档、task 状态轮询、搜索命中 `SH56212` 均成功。结束后只移除了本轮精确命名的临时容器和专用 internal 网络。第一次探针因错误地在 `--network none` 上使用宿主端口映射而无法连接，检查容器日志确认 Meilisearch 进程正常；改用 internal bridge 后功能测试通过。这仍不验证应用兼容、正式数据迁移/恢复或镜像来源真实性。

## 镜像身份和环境边界

扫描对象为当前运行容器所引用的 tag 对应本地镜像，固定镜像 ID 见运行态检查记录；生产 API 与 Web 镜像均无 `org.opencontainers.image.revision`，生产 API 的 tag 仍是 11 月 21 日候选。不能据此建立从当前 dirty 工作树到运行服务的可复现发布链。

本轮对 Docker 当前运行态补充盘点：共有 43 个运行容器、23 个不同 image ID，分属多套生产样式、开发、E2E、审计和历史候选栈；重复运行的同镜像容器由 Docker 共用 image ID/层，不是 43 份独立镜像。上述七个生产样式服务对应七个不同 image ID，角色是 API、Web、PostgreSQL、Meilisearch、MinIO、Grafana、Prometheus，并非同一服务重复了七次。运行 API 的非敏感选择项 `Storage__Provider=r2`；MinIO 端点仍配置为 `minio`，但当前主存储提供方选择的是 R2。因此 MinIO 是“配置保留但主链路未选用”的潜在冗余项，不应与六个当前主链路服务等同看待。鉴于其持久卷数据、回退用途及去除影响尚未核对，本轮不停止/删除 MinIO 或其数据卷。Grafana 与 Prometheus 也是可替换/外置的监控组合，但各自职责不同，并非互相重复。

## 结论与后续

- 生产仍 **NO-GO**。首要修复顺序：公网入口及宿主 Docker 端口边界；替换并隔离回归 Web 基础镜像；确认 MinIO 可选功能 CVE 适用性和升级候选；升级/验证 Grafana、Prometheus 与数据库/搜索镜像；对每个新镜像重跑有效期内 Trivy 和隔离集成回归。
- MinIO 当前 provider 选择未使用它作为主存储，但需先审查 volume 数据和回退路径，再决定是否从正式样式栈退役；不得以“疑似冗余”为由直接删除。
- Windows 提升进程尝试收窄 Docker 厂商 Public 规则时系统拒绝。另一个仅用于 Public 网络 Internet 远端的独立阻断规则命令被执行环境策略拦截，未运行；检查确认该自定义规则不存在，厂商 TCP/UDP 规则仍为 `RemoteAddress=Any`。本机 HTTPS readiness 和 SEO 返回 200。不要绕过执行环境策略；须通过 Windows 管理界面/受支持的策略管理方式完成。
- 本轮没有更改容器、生产数据库、MinIO/R2 对象或 Cloudflare 设置；没有清理/停止任何容器，也没有提交代码。
