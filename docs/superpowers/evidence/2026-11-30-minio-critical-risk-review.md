# MinIO Critical 风险评估（2026-11-30）

## 范围与证据

- 只读检查生产容器 `sakura-minio`；运行镜像 ID：`sha256:14cea493d9a34af32f524e538b8346cf79f3321eff8e708c1e2960462bd8936e`，标签为 `minio/minio:latest`。
- Trivy 0.76.2 当日扫描报告：`trivy-minio-running-20261130.json`。检测到 High 127、Critical 9。该数量是扫描器发现数，不等同于可利用漏洞数。
- Compose 定义 `minio` 服务未配置宿主机 `ports`，容器仅加入 `sakura-net`；数据挂载到命名卷 `/data`。
- Compose 仅显式设置 `MINIO_ROOT_USER`、`MINIO_ROOT_PASSWORD`。API 的 `Minio__AccessKey` / `Minio__SecretKey` 也复用这组 root 凭据。
- 反向代理的 `/media/sakurafilter/` 只允许 GET/HEAD，并指向产品图片桶。
- 实时 Docker 绑定复核（2026-11-30）：API、PostgreSQL、Meilisearch、MinIO 无宿主机端口映射；Prometheus 仅绑定 `127.0.0.1:9090`，Grafana 仅绑定 `127.0.0.1:3100`；Web 的 80/443 绑定所有地址，作为公开入口。

## 关键 Critical 项

| CVE | 组件/问题 | 扫描器给出的修复版本 | 初步适用性判断 |
| --- | --- | --- | --- |
| CVE-2026-33322 | MinIO OIDC JWT 算法混淆 | 未提供 | Compose/容器环境变量未发现 OIDC 配置；尚未读取 MinIO 持久化身份配置，不能认定功能未启用。 |
| CVE-2026-33419 | MinIO LDAP 用户枚举/缺少登录限速 | 未提供 | Compose/容器环境变量未发现 LDAP 配置；尚未读取 MinIO 持久化身份配置，不能认定功能未启用。 |

其余 Critical 涉及 Go 标准库、gRPC 和 AMQP 依赖；具体受影响调用路径和是否可达尚未完成验证，不在此报告中推断为可利用或安全。

## 结论与后续门槛

- 当前不能据“无宿主机端口映射”直接关闭 MinIO 风险：同一 Docker 私网中的 API 可访问 MinIO S3 API，且 API 复用 root 凭据，影响面仍需按内部服务失陷场景评估。
- OIDC/LDAP CVE 的配置可达性尚未闭环。需要在不输出凭据的前提下，通过只读 MinIO 管理配置查询确认持久化身份源状态；不得仅凭 Compose 环境变量缺少配置就判定不适用。
- 本机访问 Docker Hub 上游清单超时，尚未获得新的上游镜像 digest，也无法证明 `latest` 已包含修复。没有创建/替换生产容器或改动 MinIO 数据卷。
- 当前生产监控宿主机绑定符合 loopback 限制；仍需在主机防火墙/云安全组层核验 9090/3100 不对外开放，容器绑定检查不能替代外部扫描。
- 生产继续保持 NO-GO。解除条件：确认身份源配置；取得可复核的修复版本或有负责人批准的补偿控制；为 API 配置最小权限的非 root 存储身份并在隔离环境验证；重新扫描确切候选 digest 并完成读写/图片回归及回滚演练。

## 继续复核结果

- 使用 Trivy 0.76.2 对同一运行 Image ID 再扫一次：127 条 High 命中、9 条 Critical 命中；按 CVE 去重为 71 个 High、7 个 Critical。无修复版本的 Critical 恰为 `CVE-2026-33322` 与 `CVE-2026-33419`；其余 5 个 Critical 有扫描器标记的修复版本。报告：`trivy-minio-running-20261130.json`。这不能证明构建于 2025-09-07 的当前可变 `latest` 标签在其他主机可复现。
- 试图查询 Docker Hub 当前 `minio/minio:latest` manifest 时，registry 连接超时；没有拉取或重标记镜像。
- 只读运行配置检查确认 API 使用 MinIO root 凭据键，未获取或打印凭据值。生产 API 与 MinIO 同处私有 Docker 网络，因此“没有宿主机端口映射”并不等价于不可达。
- 本轮未能安全、可靠地完成 MinIO 持久化 OIDC/LDAP 配置查询；Compose 与容器环境键缺失不能当作功能关闭的证明。应在运维凭据注入路径明确后再用只读 `mc admin config get` 确认，并对输出做字段级脱敏。
- 生产运行容器来源记录显示 MinIO 和 Meilisearch 由另一工作区 Compose 文件创建；本轮没有读取或改动该工作区。上线前仍须统一并审阅权威部署配置。
- 另建临时 Docker 网络与无持久卷 MinIO 容器，用随机测试凭据创建 `sakurafilter-test`、`other-test` 两个桶和自定义应用策略；非 root 用户成功完成目标桶 PUT/GET/DELETE，并被拒绝访问另一桶。临时容器及网络已在脚本 `finally` 中清理，未使用生产网络/凭据/数据。该试验证明 MinIO RBAC 策略可实现隔离，但并未验证 API 当前是否需要 ListBucket，也未更改生产应用配置。

## 本次变更边界

本记录基于只读容器检查与 Trivy 报告；没有读取或记录任何凭据值，没有修改生产网络、容器、数据卷、存储桶或对象。

## 后续复核（2026-11-30）

- 本地 Trivy 报告的两个 Critical 项 `CVE-2026-33322`、`CVE-2026-33419` 的描述均注明修复于 `RELEASE.2026-03-17T21-25-16Z`；扫描器的 `FixedVersion` 字段仍为空，原因可能是 Go pseudo-version 映射，不能再把它们表述为“上游无修复版本”。修复镜像尚未获取或验证。
- 只读取运行容器环境变量名后，未发现 `MINIO_IDENTITY_OPENID*` 或 `MINIO_IDENTITY_LDAP*` 键；这仍不能排除保存在 MinIO 数据卷里的持久化身份配置，故可达性未闭环。
- 新的上游 manifest 查询仍超时。系统 DNS 与显式指定 `1.1.1.1` 的 A 记录查询都返回 `199.16.156.75`，A/AAAA 结果与 Docker Hub 连接仍不可用；没有切换 DNS、修改网络或尝试非权威镜像源。需先恢复可信的 Docker Hub 解析/出口，再拉取指定修复 release 并独立扫描。
- 隔离策略验证已细化为目标桶 `ListBucket`、对象 `GetObject/PutObject/DeleteObject`；目标桶 list、bucket-check、PUT、HEAD、GET、DELETE 全通过，另一个桶的 list 和 PUT 被拒绝。无生产接触。详情见 `2026-11-30-object-storage-iam-validation.md`。
- 孤儿图片 CLI 已移除 `minioadmin` 凭据兜底；缺少 MinIO/R2/OSS 凭据时均在连接数据库前返回错误。API 测试全量 826/826 通过，solution 构建 0 警告、0 错误。

## 运行 Compose 来源交叉核对（只读）

读取当前运行容器的 Docker Compose 标签（不读取环境变量值）发现，实际运行栈跨工作目录和 Compose 项目：

| 服务 | Compose project | working_dir / config_files |
| --- | --- | --- |
| API、Web | `sakurafilter-real` | `F:\sakurafilter-real` / `F:\sakurafilter-real\docker-compose.prod.yml` |
| MinIO、Meilisearch | `sakura-prod` | `F:\sakurafilter-perf` / `F:\sakurafilter-perf\docker-compose.prod.yml` |
| PostgreSQL、Grafana、Prometheus | `sakura-prod` | `F:\sakurafilter-real` / `F:\sakurafilter-real\docker-compose.prod.yml` |

未读取或修改 `F:\sakurafilter-perf` 中的配置。本工作区的 `docker compose --env-file .env.prod -f docker-compose.prod.yml config -q` 只验证当前文件可插值渲染，不证明运行中的全部服务来自该文件。需要统一权威配置并规划迁移窗口后才能解除该项；禁止直接对现有项目运行 `up/down` 以免替换服务或影响数据卷。
