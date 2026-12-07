# 2026-12-03 生产配置当前镜像 Trivy 复扫

## 扫描边界

- 只对生产配置栈正在运行的 7 个镜像按不可变 Image ID 执行本地只读扫描；未创建/停止/重启容器，未修改镜像、配置、卷、数据库、网络、凭据或 R2。
- Trivy `0.76.2`，漏洞数据库通过 `ghcr.io/aquasecurity/trivy-db:2` 更新，报告数据库 `UpdatedAt=2026-12-02 19:16:36 UTC`、`NextUpdate=2026-12-03 19:16:36 UTC`。默认镜像源 `mirror.gcr.io` 连接超时后，改用 GHCR 成功下载。
- JSON 原始报告保存在同目录 `2026-12-03-trivy-prod-{api,web,postgres,minio,meilisearch,grafana,prometheus}.json`。
- 计数为 Trivy package finding 项，非去重 CVE 数量、可利用性或风险接受结论。

## 当前运行镜像与结果

| 服务 | Image ID | 镜像 OS | Critical | High | Medium | Low | Unknown |
|---|---|---|---:|---:|---:|---:|---:|
| API | `sha256:fc08f3e63c5869a101d0819cce16480e2f5a76c638eae2d0ce1ff56c359257a5` | Ubuntu 24.04 | 0 | 0 | 124 | 6 | 0 |
| Web | `sha256:199532120bb388c391b32f79981e563250481daee4cfb98dbbc0468a0c6528a4` | Alpine 3.21.3（扫描器提示已不受支持） | 3 | 77 | 109 | 49 | 0 |
| PostgreSQL | `sha256:cf78e76683b9ca8c5733cbbdce6c9262b45b6767934dd0a95e671f9a0fc20685` | Alpine 3.24.1 | 1 | 70 | 61 | 26 | 1 |
| MinIO | `sha256:14cea493d9a34af32f524e538b8346cf79f3321eff8e708c1e2960462bd8936e` | RHEL 9.6 | 9 | 127 | 184 | 33 | 4 |
| Meilisearch | `sha256:c9fac23131cca4db95173d41cc50fd5639121ee381795528fdd7522d7978a7b8` | Alpine 3.20.5（扫描器提示已不受支持） | 2 | 21 | 22 | 29 | 0 |
| Grafana | `sha256:408afb9726de5122b00a2576763a8a57a3c86d5b0eff5305bc994ceb3eb96c3f` | Alpine 3.19.1（扫描器提示已不受支持） | 9 | 137 | 212 | 49 | 4 |
| Prometheus | `sha256:378f4e03703557d1c6419e6caccf922f96e6d88a530f7431d66a4c4f4b1000fe` | Go binary（无 OS 元数据） | 4 | 112 | 132 | 15 | 4 |

## 优先发现

- 公网入口 Web 含 3 个 Critical，其中 `CVE-2026-111497` 命中 `brotli-libs 1.1.0-r2`（报告修复版本 `1.1.1-r0`）。目前不据此认定可从 Nginx 请求触发，也不关闭/抑制告警；应构建隔离候选，移除未使用 Brotli 依赖或升级并复扫，同时验证 gzip、TLS、静态资源和 API 代理。
- Web 的另外两个 Critical package finding 均来自 `CVE-2026-31789` 的 OpenSSL `libcrypto3` / `libssl3`（描述限定 32 位平台）；生产镜像为 amd64，但告警保持开放，待逐项核实适用条件。
- Grafana 有 9 Critical / 137 High；MinIO 9 / 127；Prometheus 4 / 112；PostgreSQL 1 / 70；Meilisearch 2 / 21。该清单显示需按服务进行修复版本、调用路径、配置条件和隔离候选兼容性审查，不能靠端口未发布直接接受。
- Trivy 提示 Web、Meilisearch、Grafana 镜像所含 Alpine 次版本已停止支持，扫描覆盖可能不足；需升级至受支持基础镜像后再作风险评估。

## 结论

- 本次扫描没有改变生产运行状态，也不构成漏洞关闭或上线授权。
- **生产仍为 NO-GO。** 下一优先任务应是公网 Web 隔离候选的依赖收敛/基础镜像修复和功能回归；之后按 MinIO、Grafana、Prometheus、PostgreSQL、Meilisearch 的服务边界逐项处置。

## 工具

- CodeGraph context、CLI `doctor/status/index/setup`；CLI 确认新鲜，但 MCP status 仍报告旧会话快照，需单独恢复 MCP 会话。
- PowerShell、Git 状态、Docker CLI（只读获取运行容器的 Image ID）、Trivy 0.76.2 本地镜像漏洞扫描。Trivy DB 初次访问默认源超时，随后通过 GHCR 成功更新。
