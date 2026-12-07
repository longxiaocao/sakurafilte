# 2026-11-30 运行时风险前提与宿主端口复核

## 范围

- 只读复核当前 Docker 容器元数据、运行中 Nginx/Grafana/PostgreSQL 状态，并用 Trivy 0.76.2、本机 2026-11-29 漏洞库扫描现存精确生产角色镜像。
- 未读取环境变量值、数据库内容、Grafana/MinIO 持久卷数据；未拉取镜像、启动/停止/重建容器、修改网络或防火墙、访问 R2 或生产业务数据。
- 下列扫描命中是需要结合前提判断的组件风险，不直接等同于可利用性。

精确镜像的 CRITICAL/HIGH Trivy JSON 已保存为同目录 `2026-11-30-trivy-{api,web,postgres,meilisearch,minio,grafana,prometheus}-critical-high.json`。本机 Trivy 数据库更新时间为 `2026-11-29 12:59 UTC`；按去重后的 `漏洞 ID + 严重性` 计数：API 0/0、Web 2/59、PostgreSQL 1/61、Meilisearch 1/11、MinIO 7/71、Grafana 7/78、Prometheus 2/54（Critical/High）。这仅为每个精确镜像的扫描快照，不代表漏洞可利用数量。

## 漏洞适用条件核查

| 线索 | 本轮运行时证据 | 当前判断 | 未闭环项 |
| --- | --- | --- | --- |
| Web Brotli `CVE-2026-111497` | Web 镜像含 `brotli-libs 1.1.0-r2`；运行中的 `nginx -T` 仅配置 gzip，没有 Brotli 指令；`nginx -V` 未列出 Brotli 模块，Nginx 主进程映射中也未见 Brotli 库 | 当前 Nginx 请求处理路径未证明会调用 Brotli 解码器，直接利用前提显著降低；但镜像仍携带未修复组件，需在候选中升级/移除并复扫 | 完整容器 SBOM 中是否还有其他可执行消费者；候选补丁/重建验证 |
| Web/Meilisearch OpenSSL `CVE-2026-31789` | 受影响镜像架构均为 `linux/amd64`；该公告描述的溢出条件为 32 位系统 | 本批镜像不满足公告所述 32 位架构条件，不计作本批 amd64 可利用漏洞 | 后续若发布支持 64 位的新公告/修订，应重新评估；两镜像其他高危项仍未关闭 |
| Grafana SQL Expressions `CVE-2024-9264` | 命中真实 `usr/share/grafana/bin/grafana`；Grafana 运行镜像未安装外部插件；只读 `/api/plugins` 请求返回 401；默认配置中的 feature toggle `enable` 未启用，容器无 `GF_FEATURE_TOGGLES_ENABLE` 覆盖变量；容器内 `command -v duckdb` 确认 DuckDB 不存在 | 公告明确要求 DuckDB 可执行文件位于 Grafana `$PATH`；当前功能开关未启用且 DuckDB 不存在，已知利用前提均不满足，可将该 CVE 对当前运行容器的可利用性标记为 **not applicable (runtime)**；仍建议升级镜像，不代表组件包已修复 | 若后续加入 DuckDB、打开 feature toggle 或更换镜像，重新评估。Grafana 其他 Critical/High 仍需单独处理 |
| Grafana Plugin SDK `CVE-2024-8986` | 新鲜报告命中 `usr/share/grafana/bin/grafana` 中的 `grafana-plugin-sdk-go v0.241.0`，修复版为 0.250.0；公告影响条件是插件构建元数据中的 Git remote URI 带凭据。本机镜像来源标签为 Grafana 上游镜像；未安装外部插件 | 未发现本项目自建插件或带凭据 Git URI 的证据；不应直接把该包命中解释成生产 Grafana 已泄露密钥 | 没有对二进制构建元数据做明文打印/检查以避免意外输出敏感 URI；若继续评审，应通过仅返回“是否包含 URI userinfo”的本地脱敏检查确认，再按新版本修复 |
| PostgreSQL 镜像 Go TLS `CVE-2025-68121` | Trivy 的精确目标为 `usr/local/bin/gosu`，不是 PostgreSQL 服务端二进制；运行进程表仅显示 PostgreSQL 进程，没有 gosu 常驻进程 | 不应描述成 PostgreSQL 服务本身受此 Go TLS 问题影响；扫描命中属于镜像内启动辅助工具。当前运行的 PostgreSQL 不使用该工具处理 TLS 会话 | 若要彻底关闭镜像风险，仍应在后续基线/候选中更新或替换该辅助工具并复扫 |
| MinIO OIDC/LDAP `CVE-2026-33322` / `CVE-2026-33419` | 命中 `/usr/bin/minio`；本容器环境变量名中没有 `MINIO_IDENTITY_OPENID_*` 或 `MINIO_IDENTITY_LDAP_*` 配置项。2026-11-18 的先前只读查询曾确认 identity_openid/identity_ldap 关闭，但不是本轮状态证明 | 暂无证据显示通过环境变量启用；历史状态支持“可能关闭”，但不能当作当前确认 | MinIO 配置可能存于其数据卷；本轮未读取卷内配置，运维需在不暴露密钥的安全方式下重新核实 |
| MinIO RabbitMQ AMQP client `CVE-2026-77405` / `CVE-2026-77408` / `CVE-2026-77411` | 新鲜报告命中 `/usr/bin/minio` 内 `github.com/rabbitmq/amqp091-go v1.10.0`；修复版 1.13.0。公告分别要求 AMQPS/TLS 旧版本协商、异常短字符串或恶意 broker 长字符串输入 | 只有配置并使用 AMQP bucket-event notification 的对应代码路径才相关；宿主未发布 MinIO 端口不代表可信 Docker 网络中的 AMQP 目标不存在 | AMQP notification 配置可持久化于 MinIO 数据卷；本轮未检查，运维确认是否配置/活跃前维持 needs_review |
| Grafana/MinIO/Prometheus gRPC `CVE-2026-33186` | Trivy 命中对应服务端/客户端二进制；对应服务未向宿主发布其 gRPC 端口 | Docker 宿主映射未直接暴露这些 gRPC 端口，但同一受信 Docker 网络中的调用路径仍需评估 | 尚未确认具体 gRPC 服务/interceptor 与可达调用方；维持待核查 |

本轮本地复扫还确认 PostgreSQL 的 `CVE-2025-68121` 目标是 `usr/local/bin/gosu`、Grafana SQL Expressions 告警命中 Grafana 主二进制、MinIO OIDC/LDAP 告警命中 MinIO 服务端二进制。扫描器目标路径与运行时服务名称应在风险台账中分别记录。

## 宿主端口与边界

正式角色端口复核与上一轮一致：Web 的 80/443 绑定 `0.0.0.0` 和 `::`；Grafana 3100、Prometheus 9090 仅绑定 `127.0.0.1`；PostgreSQL、Meilisearch、MinIO、API 未发布宿主端口。

另发现多套非正式开发/审计/E2E Compose 容器目前也绑定所有宿主接口（IPv4 `0.0.0.0` 与 IPv6 `::`）：

| 容器组 | 当前可见宿主端口 | 风险说明 |
| --- | --- | --- |
| `sakurafilter-real-*` | PostgreSQL 5432、API 5148、前端 8080、Meilisearch 7700、MinIO 9000/9001、Grafana 3000 | 开发全栈管理/数据服务可从宿主所有接口连接；不应误认为这是生产正式角色端口 |
| `sakurafilter-audit-20261111-*` | API 56149、前端 58082、PostgreSQL 56433、Meilisearch 57702、MinIO 59022/59023 | 审计栈包含数据库与对象存储端口 |
| `sakurafilter-browser-e2e-*` | API 55149、前端 58081、PostgreSQL 55433、Meilisearch 57701、MinIO 59002/59003、Grafana 53001 | 浏览器 E2E 栈的数据/管理服务端口也绑定所有接口 |

`audit-20261111` 和 `browser-e2e` 两组容器的 Compose 标签指向 `C:\Users\C\.codex\worktrees\production-readiness-e2e\sakurafilter-real` 下的不同 override 文件。该 worktree 不属于本次读写范围；没有检查文件或 dirty 状态，也没有停止/归档这些容器或 worktree，避免破坏仍在使用的数据。

当前工作区 `docker-compose.yml` 对 MinIO、Meilisearch、Backend、Frontend、Grafana 的宿主映射明确写成 `127.0.0.1`；但 `sakurafilter-real-*` 运行容器的 Compose 标签仍指向该文件，实际 Docker inspect 却显示这些服务绑定 `0.0.0.0`/`::`，并且还在运行配置中没有发布的 PostgreSQL 5432。此为**配置文件与已运行容器漂移**：源码安全收窄并未应用到活动容器。根目录 Compose 服务目前未做重建或重启，避免打断使用中的服务；上线前须确认并应用受控的端口绑定变更。

宿主网络/防火墙只读复核补充：当前 WLAN 网络类别为 `Public`；Windows Defender Firewall 的 Domain/Private/Public profile 均启用且默认入站策略为 `BlockInbound`。但 ActiveStore 同时存在启用的 `Docker Desktop Backend` Public 入站 Allow 规则，TCP 与 UDP 均为 `LocalPort=Any`、`RemoteAddress=Any`；它不是按项目/端口细分的限制规则。另有 `SakuraFilter.Api` Public 入站 Any-port/Any-remote 规则，程序路径指向旧 `F:\sakurafilter-perf\...`，应核实是否仍有用途。当前 Windows TCP 监听表显示 `com.docker.backend` 持有 `::` 通配监听器，覆盖上述多组已发布容器端口。

这些证据显著提高 Docker 已发布端口可从外部到达的可能性，但仍没有从独立外部设备完成真实连通验证；不能把 Windows 默认 BlockInbound 当成足够隔离，因为 Docker Backend 有更具体的 Public Allow 规则。该项升级为宿主暴露面的 **P1 立即处置项**。在确认规则用途并确定安全边界前，不能作生产 GO。不得通过停容器、删除防火墙规则或改端口来“验证”，避免中断正在使用的工作栈或切断正式 Web。

## 判定与后续

- 生产仍为 **NO-GO**：Web 暴露面上的未修复依赖仍需候选升级；Grafana 持久配置、MinIO 持久身份配置、gRPC 调用路径、外部网络边界及备份防护尚未形成可复核闭环。
- Prometheus 只读 `/api/v1/targets` 当前显示 2 个活动抓取目标，均为 HTTP、无 HTTPS 目标；因此当前没有观察到 `CVE-2025-68121` 所涉 TLS 客户端会话路径，但配置可变，仍须随配置变更复评。
- 公共上游 release API 当前给出的最新稳定版仍是 Grafana `v13.3.2` 与 Prometheus `v3.16.0`；两者已有固定 digest 的 11-29 候选扫描，分别仍有 7 个 High 与 1 个 High。本轮未找到更新稳定版，不拉取/部署候选，也不把已有镜像的 `latest` 标签当发布引用。
- 本轮将若干扫描命中精确归属到镜像内二进制/功能条件，缩小了可利用性判断范围；未把这些条件性判断当作 CVE 已修复，也未降低整个镜像的升级要求。
- 后续顺序：先由系统/网络管理员确认 Docker Desktop Backend 和旧 `SakuraFilter.Api` 入站规则是否必须作用于 Public 网络，决定端口级最小放行策略并由授权管理员实施；随后用独立外部设备验证应开放的 Web 端口和应被拒绝的管理/数据端口 → 运维安全核对 MinIO 持久身份配置和 Grafana 持久数据卷状态 → 在隔离候选中针对支持中的基础镜像逐项升级并按 fresh Trivy 数据复扫。
- 所有生产数据库、镜像、网络、凭据、R2、容器和现有工作区改动均保持原状。
