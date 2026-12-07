# 2026-11-30 生产运行镜像安全复核

## 范围与方法

- 只读扫描当前生产配置栈中正在运行的 7 个镜像；没有拉取、替换或重启容器，也没有扫描 `.env.prod` 内容。
- Trivy 0.76.2；漏洞库更新时间 `2026-11-29T12:59:24Z`，下次更新时间 `2026-11-30T12:59:24Z`。扫描时本机时间为 `2026-11-30T00:01:44Z`，调试输出确认该库当时是最新库。
- 所有镜像架构为 `linux/amd64`。以下计数是镜像中的漏洞命中行，跨二进制/包的重复 CVE 未去重；命中不等于可利用。

## 当前运行镜像与 HIGH/CRITICAL 命中

| 服务 | 镜像与不可变本地 Image ID | HIGH | CRITICAL | 有修复版本的命中 |
|---|---|---:|---:|---:|
| API | `sakurafilter-api:candidate-r2-public-20261121-5943647-v2` · `sha256:fc08f3e63c5869a101d0819cce16480e2f5a76c638eae2d0ce1ff56c359257a5` | 0 | 0 | 0 |
| Web | `sakurafilter-web:1.0.58-523eeb6` · `sha256:199532120bb388c391b32f79981e563250481daee4cfb98dbbc0468a0c6528a4` | 74 | 3 | 77 |
| PostgreSQL | `postgres:16-alpine` · `sha256:cf78e76683b9ca8c5733cbbdce6c9262b45b6767934dd0a95e671f9a0fc20685` | 63 | 1 | 64 |
| MinIO | `minio/minio:latest` · `sha256:14cea493d9a34af32f524e538b8346cf79f3321eff8e708c1e2960462bd8936e` | 127 | 9 | 130 / 136 |
| Meilisearch | `getmeili/meilisearch:v1.12` · `sha256:c9fac23131cca4db95173d41cc50fd5639121ee381795528fdd7522d7978a7b8` | 21 | 2 | 23 |
| Grafana | `grafana/grafana:11.2.0` · `sha256:408afb9726de5122b00a2576763a8a57a3c86d5b0eff5305bc994ceb3eb96c3f` | 137 | 9 | 145 / 146 |
| Prometheus | `prom/prometheus:v2.55.0` · `sha256:378f4e03703557d1c6419e6caccf922f96e6d88a530f7431d66a4c4f4b1000fe` | 112 | 4 | 112 / 116 |

HIGH/CRITICAL 命中合计 562 行，其中 551 行有扫描器识别的修复版本。该数字不是 562 个不同 CVE，也不能直接作为风险严重度结论。

## 可达性与首要处置

- Web 发布到所有宿主 IPv4/IPv6 网卡的 TCP 80/443，是当前直接外部入口。Web 镜像有 74 HIGH、3 CRITICAL 命中；全部有修复版本，应在隔离候选中更新基础镜像/系统包并回归反向代理、HTTPS 和静态资源。
- Web 的 `CVE-2026-31789` 同时命中 `libcrypto3`/`libssl3`，其描述限定 32 位系统；运行镜像为 amd64，初步不适用，但其余 Web 命中不能据此豁免。
- Meilisearch 的两个 CRITICAL 命中也是同一 `CVE-2026-31789` 在 `libcrypto3`/`libssl3` 上的重复记录；运行镜像同为 amd64，初步不适用，仍需通过升级 Alpine 基础镜像清除此类已修复项。
- PostgreSQL、MinIO、Meilisearch、API 没有宿主端口发布；Grafana/Prometheus 分别只绑定 `127.0.0.1:3100` 和 `127.0.0.1:9090`。此边界降低直接外网可达性，但不替代补丁或内网威胁评估。
- PostgreSQL 的唯一 CRITICAL 命中来自 `/usr/local/bin/gosu` 中 Go TLS 标准库，不是 PostgreSQL 服务二进制；需在候选中确认入口程序是否会以受影响方式处理 TLS，再决定风险是否可接受。
- MinIO 至少有两个无修复版本的 CRITICAL 命中：`CVE-2026-33322`（MinIO OIDC JWT 算法混淆）和 `CVE-2026-33419`（LDAP 用户枚举/缺失限速）。当前未发现 OIDC/LDAP 环境变量键，但配置可能来自持久化配置，不能仅据此判定功能关闭。MinIO `latest` 还是可变标签，当前本地镜像不能证明未来服务器会获得相同镜像。
- Grafana 11.2.0 命中 `CVE-2024-9264`（修复版本扫描结果含 11.2.2）；管理面当前 loopback-only，但仍需在隔离候选升级并验证插件、仪表板、告警和登录。
- Meilisearch、Prometheus 的 HIGH/CRITICAL 命中均有修复版本；应分别在隔离候选固定版本并验证索引重建/查询和指标采集。

## 2026-11-30 运行镜像复扫与 Web 候选

- 重新核验 7 个生产配置容器的 Image ID，与本记录初次检查完全一致；复扫使用 Trivy 0.76.2 与本机漏洞库（更新时间 `2026-11-29T12:59:24Z`），未拉取或重启生产容器。
- 按不同 CVE 去重后的 HIGH/CRITICAL 数：API 0；Web 61（59 High、2 Critical）；PostgreSQL 62（61 High、1 Critical）；MinIO 78（71 High、7 Critical）；Meilisearch 12（11 High、1 Critical）；Grafana 85（78 High、7 Critical）；Prometheus 56（54 High、2 Critical）。重复包命中未按 CVE 重复计数。
- Web 旧镜像内 Alpine 3.21.3 的 `brotli-libs`、`libcrypto3`、`libssl3` 为高风险旧包。经 DaoCloud 镜像只读检查官方 Nginx stable tag，其 amd64 index digest 为 `sha256:8eb04fe3b385090e9aa02961f77398ad09b6bf33ab07f6669a5bb7acce22c0d3`（Nginx 1.30.8 / Alpine 3.24.4）。该基底单独扫描为 6 个 High、0 个 Critical，6 项均有修复版本。
- 将 `docker/Dockerfile.web` 运行阶段改为固定该 stable digest；隔离构建候选 `sakurafilter-web:candidate-security-20261130`，Image ID `sha256:723d43a5d055ad6f95aaa884974b6f59d8b71bd460b8396c46285326ce91c3d2`，标签明确标记源码树 dirty，不能作为正式发布镜像。构建中的 `apk upgrade` 将 `libxml2` 从 `2.13.9-r3` 升至 `2.13.9-r5`。
- 候选镜像 HIGH/CRITICAL 复扫为 0；完整扫描输出见 `trivy-web-candidate-security-20261130.json`。隔离网络（`--network none`）下验证 Nginx 配置语法、容器健康端点、HTTPS 首页和构建 JS 资源均通过；使用只读根文件系统及临时 tmpfs，容器未发布宿主端口。
- 前端构建通过，但有既有 Rollup 注释和动态导入提示。尚未完成浏览器交互矩阵，也未在生产 Compose/目标 Linux 主机演练；没有修改生产容器、配置、数据库、网络或 R2。

## 可追溯性与异地部署影响

- 所有镜像均为 amd64。API/Web 的 OCI revision 标签仍缺失；两者只有本地构建 Image ID，没有可证明的远端发布 digest。外部镜像虽有 RepoDigest，但 PostgreSQL/MinIO/Meilisearch/Grafana/Prometheus 的 RepoDigest 同时出现 Docker Hub 命名和 DaoCloud mirror 别名，需独立核验来源。
- 运行容器 Compose 标签再次确认：API/Web/PostgreSQL/Grafana/Prometheus 来自 `F:\sakurafilter-real\docker-compose.prod.yml`；MinIO/Meilisearch 来自 `F:\sakurafilter-perf\docker-compose.prod.yml`。该差异尚未解决；未读取其他工作区配置，也没有重建任何容器。
- 生产 Compose 没有 Windows 盘符绑定，但不能直接在干净主机启动：它要求预先存在名为 `sakura-prod_sakura-net` 的 external network。原配置还挂载了相对路径 `./spike-test/output/cleaned_customer:/tmp/etl:ro`；精确搜索显示运行时代码只使用 `/tmp/etl-upload`，该目录只在旧 Compose 和 ETL 测试里出现。当前工作树已只移除这条测试目录挂载，并通过 `docker compose ... config --quiet`；未重建运行中的 API，所以运行容器仍保留旧只读挂载，直到未来受控发布才会消失。`./_backups`、Nginx 证书/配置、Prometheus/Grafana provisioning 也需要在新主机按部署包准备。
- 因此部署可迁移到 Linux Docker Engine + Compose，但必须先提供可重复的网络初始化步骤，并在新主机单独配置 `.env.prod`、DNS/TLS、防火墙、持久卷备份和 PostgreSQL 迁移/恢复流程。
- 本次初始检查发现 `scripts/deploy-prod.sh` 依赖 Bash、Git、Docker Compose；Schema 闸门依赖 PowerShell，缺少 `pwsh` 时原先会跳过并只打印警告。该风险已按下面的修复记录改为失败关闭。异地 Linux 主机仍需预装 `pwsh` 并在干净克隆中演练。当前工作树有未提交改动，脚本会默认拒绝部署；未尝试部署。
- 2026-11-30 后续修复：`scripts/deploy-prod.sh` 在找不到 `pwsh`/`powershell` 时现已失败关闭，不再跳过 schema 闸门；发布机需预装 PowerShell 7 (`pwsh`)。另在备份、停机和迁移前检查 `sakura-prod_sakura-net` 是否存在，缺失时仅提示创建命令并安全退出。新增的部署范围回归脚本通过，但本 Windows 环境没有可用的 Bash（系统 Bash 指向缺失的 WSL `/bin/bash`），故本轮未能完成 `bash -n` 语法验证，也未在干净 Linux 克隆中演练。

## 判定

生产仍为 **NO-GO**。Web 的隔离候选已清除扫描器发现的 High/Critical，但需在干净、可追溯源码 revision 上重建并完成完整浏览器回归。其余解除条件：收敛唯一权威 Compose/镜像来源；为 API/Web 固化源码 revision 和镜像 digest；处理基础设施镜像漏洞并对无修复命中完成可达性/配置评估；完成目标 Linux 主机的部署与恢复演练。该扫描未更改生产服务、数据库、凭据、网络或 R2。
