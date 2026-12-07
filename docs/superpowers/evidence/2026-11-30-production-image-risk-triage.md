# 2026-11-30 生产镜像漏洞与暴露面初步分诊

## 方法与边界

- 扫描器：Trivy 0.76.2；漏洞库 `UpdatedAt=2026-11-29 12:59 UTC`，本机 UTC+8 下载时间约 2026-11-29 16:50，扫描时间 2026-11-30 00:50，处于该数据库有效窗口内。
- 对本机正在运行的生产角色对应镜像执行只读扫描；未拉取镜像、修改标签、重建/重启服务或读取环境变量/密钥。
- 扫描匹配数是组件清单风险信号，不等于可利用漏洞数；下面记录代表性 CRITICAL 线索，不替代完整 CVE-by-CVE 处置台账。

## 当前生产角色和可见暴露面

| 容器角色 | 本机镜像 | Docker 发布端口 | 初步可达面 |
|---|---|---|---|
| Web/Nginx | `sakurafilter-web:1.0.58-523eeb6` | `0.0.0.0:80/443`、`:::80/443` | 对所有宿主接口监听；外部访问仍需从受控外部设备验证 |
| API | `sakurafilter-api:candidate-r2-public-20261121-5943647-v2` | 无 | 与 Web 和基础服务同处 `sakura-prod_sakura-net` |
| PostgreSQL | `postgres:16-alpine` | 无 | 无宿主端口；同一 Docker 网络内部可达 |
| Meilisearch | `getmeili/meilisearch:v1.12` | 无 | 无宿主端口；同一 Docker 网络内部可达 |
| MinIO | `minio/minio:latest` | 无 | 无宿主端口；同一 Docker 网络内部可达 |
| Grafana | `grafana/grafana:11.2.0` | `127.0.0.1:3100` | 宿主 loopback 发布；外部设备可达性需结合 Docker/防火墙实测 |
| Prometheus | `prom/prometheus:v2.55.0` | `127.0.0.1:9090` | 宿主 loopback 发布；外部设备可达性需结合 Docker/防火墙实测 |

所有角色当时均报告为 running；API、Web、PostgreSQL、MinIO Docker health 为 healthy。未据容器内网络同网将所有端口假定为公网暴露，也未据 loopback 映射假定 Docker 边界问题已排除。

## 扫描汇总（CRITICAL / HIGH 原始匹配）

| 角色 | Critical | High | 去重 Critical/High ID 数 |
|---|---:|---:|---:|
| API | 0 | 0 | 0 |
| Web | 3 | 74 | 61 |
| PostgreSQL | 1 | 63 | 62 |
| Meilisearch | 2 | 21 | 12 |
| MinIO | 9 | 127 | 78 |
| Grafana | 9 | 137 | 85 |
| Prometheus | 4 | 112 | 56 |

相同漏洞可能匹配镜像内多个包/二进制；原始匹配数不应跨镜像简单相加为独立风险数。

## 代表性 Critical 线索与优先级

| 镜像 | 扫描线索 | 修复版本提示 | 评审重点 |
|---|---|---|---|
| Web/Nginx | `CVE-2026-111497`，Brotli decoder OOB write；另有 OpenSSL 32-bit X.509 heap overflow 告警 | brotli 1.1.1-r0；OpenSSL 3.3.7-r0 | Web 直接暴露 80/443；确认实际压缩模块/输入路径、架构条件及 Alpine 可用补丁。优先级最高 |
| Grafana | `CVE-2024-9264`，SQL Expressions 命令注入/本地文件包含（命中 `usr/share/grafana/bin/grafana`） | 11.2.2+security-01 | 容器 loopback 发布但有 Web UI/管理入口；核对受影响功能是否启用、Grafana 认证和 Docker/防火墙路径，优先升级隔离候选 |
| Grafana | `GHSA-r277-6w6q-xmqw`，kin-openapi 验证处理器认证 fail-open 条件（命中 Grafana 二进制） | kin-openapi 0.144.0 | 确认受影响代码路径及是否被 Grafana API/插件使用，不能仅因非宿主公网端口忽略 |
| PostgreSQL 镜像 | `CVE-2025-68121` 命中的是镜像内 `usr/local/bin/gosu` 的 Go runtime，而非 PostgreSQL 主程序 | Go 1.24.13 / 1.25.7 / 1.26.0-rc.3 | 需核实容器内 gosu 使用路径和 TLS 行为；不可把此项错误描述为 PostgreSQL 服务本身漏洞 |
| MinIO | `CVE-2026-33322` OIDC JWT 算法混淆；`CVE-2026-33419` LDAP 暴力/用户枚举 | 数据库未给出修复版 | 当前 OIDC/LDAP 历史上记录为关闭；需复核运行配置状态与管理接口路径。MinIO 仍有旧对象/兼容消费者，不能贸然停用或移除 |
| MinIO | `CVE-2026-33186` gRPC authorization bypass（命中 `usr/bin/mc` 与 `usr/bin/minio`） | gRPC-Go 1.79.3 | 分别核对 MinIO Server 与附带客户端二进制受影响路径、是否启用对应 gRPC authorization interceptor及可达调用者 |
| Meilisearch | `CVE-2026-31789`，OpenSSL 32-bit X.509 路径 | libcrypto3 3.3.7-r0 | 同步确认架构条件与 TLS 输入路径；搜索服务无宿主端口但被 API 访问 |
| Prometheus | `CVE-2025-68121`、`CVE-2026-33186` Go stdlib/gRPC 告警 | 见上 | 宿主仅 loopback 发布，但需复核 Prometheus 配置/容器网络中是否存在不可信目标或调用者 |

## 可执行结论

1. **阻塞保持**：Web 仍有直接暴露面与扫描器 Critical；Grafana/数据库/MinIO/Meili/Prometheus 的 Critical/High 尚未按真实二进制、功能开关、调用者和修复补丁完成逐项评审。生产 NO-GO。
2. **优先工作**：从可达的可信上游获取 Web/Nginx、Grafana、PostgreSQL 与 Meilisearch 的安全补丁候选（此前 Docker Hub 网络路径有问题，需从经验证的官方/发布者来源取得 digest），仅在隔离栈做兼容构建和扫描；不得直接更新生产容器。
3. 为每个命中补齐：镜像 digest、Trivy 漏洞 ID、受影响包与版本、实际二进制/路径、修复版本、运行功能条件、网络可达性证据、缓解措施、责任人/复查日及风险决定。对数据库镜像尤需核对 OS 包与 PostgreSQL runtime，不把扫描器错误归属当作已验证事实。
4. Grafana/Prometheus 的 loopback 发布和 Web 的全接口绑定均只是 Docker inspect 证据；仍需管理员可用的防火墙/外部设备矩阵闭环。

## 同轮备份保护只读复核

- `Get-BitLockerVolume -MountPoint F:` 无法确认 F: 卷加密：系统报告查询访问被拒绝且 F: 未关联 BitLocker 卷；这不是“已加密”或“未加密”的可靠结论，需要管理员在正确卷/存储加密层核实。
- 当前 `_backups` ACL 继承允许 `Authenticated Users` 修改、`Users` 读取；相较最小权限备份目录仍过宽，不能证明备份具备防篡改保护。
- 按任务名/路径搜索 SakuraFilter/PostgreSQL/backup 未发现项目备份任务；系统自身 Windows Backup/注册表任务不等同于数据库备份调度与成功告警。
- 未读取备份内容以外的机密，也未修改 ACL、BitLocker、任务计划或备份文件。此门槛需管理员收窄 ACL、确认 F: 加密和备份计划/告警，并补充独立故障域副本及恢复演练。

本次仅做只读检查和文档落证，没有改动镜像、容器、卷、网络、数据库、R2、凭据或防火墙。
