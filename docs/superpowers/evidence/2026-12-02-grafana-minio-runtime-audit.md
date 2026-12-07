# 2026-12-02 Grafana 与 MinIO 运行时告警复核

## 范围与方法

- 对现有 `sakura-grafana`、`sakura-minio` 容器执行只读检查；未 pull/build/tag 镜像，未重启服务，未修改卷、网络、配置或数据。
- Grafana 使用容器插件 CLI、插件目录、启动日志、配置目录和进程 PATH 检查；日志输出仅保留插件加载行并对可能的密钥字段脱敏。
- MinIO 漏洞明细来自 `2026-11-29-running-sakura-minio-trivy-high-critical.json`；上游漏洞描述与修复版本通过 NVD CVE API 只读查询交叉核对。

## Grafana

- 运行镜像：`grafana/grafana:11.2.0`，Image ID `sha256:408afb9726de5122b00a2576763a8a57a3c86d5b0eff5305bc994ceb3eb96c3f`。宿主机端口绑定为 `127.0.0.1:3100`，不是通配地址。
- `grafana-cli plugins ls` 返回 `no installed plugins found`；`/var/lib/grafana/plugins` 与 `/usr/share/grafana/plugins` 未发现第三方 `plugin.json`；Grafana provisioning 目录未发现配置文件。
- 启动日志显示核心插件加载数为 54；同时有 `xychart is already registered` 注册/初始化错误。因此“未安装第三方插件”不等于没有内置插件，亦不等于所有内置数据源都没有可访问路由。
- 容器 PATH 中没有 `duckdb`；运行配置中未发现启用 SQL Expressions 的配置项（仅匹配到与 SQLite WAL 无关的注释）。NVD 对 CVE-2024-9264 的说明明确要求 SQL Expressions 功能路径和 PATH 中的 `duckdb`；当前缺少后者，因而该漏洞所述攻击链在此容器未满足关键前置条件。仍应在修复候选升级后复扫，不能把“当前条件不满足”当作漏洞修复。
- CVE-2024-8986 描述的是 Grafana Plugin SDK 编译插件时可能把含凭据的 Git 仓库 URI 写进插件二进制。容器没有已安装的第三方插件二进制；本检查未发现该漏洞描述的插件产物泄露场景。Trivy 对 Grafana 主程序中的 SDK 依赖命中不能单独证明已发生凭据泄露。
- 当前 Grafana 11.2.0 的 Trivy 明细为 78 个唯一 High：主要是 `grafana` Go 二进制中记录的依赖（75 个 unique CVE 命中目标），另有 Alpine 基础包命中；`grafana-cli` 与 `grafana-server` 的相同 Go 标准库 CVE 会在目标间重复，统计时按唯一 CVE 去重。没有第三方插件不等于内置数据源/核心二进制的这些告警消失。
- 待跟进：核心插件（MySQL、InfluxDB、CloudWatch、Tempo 等）虽随 Grafana 核心加载，但没有 provisioning 文件不代表管理员 UI 中没有手工创建的数据源；未用管理员凭据列举数据源，因此其配置/可达性仍未确认。`xychart` 重复注册错误需要另列为启动日志质量问题。
- 当前本机 Grafana 镜像缓存只剩 `11.2.0` 与 `11.0.0`；此前复扫记录里的 Grafana `latest` 候选 digest 已不在当前本机 tag 列表，不能继续作为可执行候选。

## MinIO

- 运行镜像：`minio/minio:latest`，Image ID `sha256:14cea493d9a34af32f524e538b8346cf79f3321eff8e708c1e2960462bd8936e`；运行二进制为 `RELEASE.2025-09-07T16-13-09Z`，commit `07c3a429bfed433e49018cb0f78a52145d4bedeb`，Go `1.24.6`。`latest` 是可变标签，不适合作为可追溯发布引用。
- 当前 Trivy 记录中 `/usr/bin/minio` 有 7 个唯一 Critical CVE（`/usr/bin/mc` 的 2 个 Critical 与之重叠，不应再加成 9 个）：

| CVE | 组件/当前版本 | Trivy 修复版本 | 交叉核对 |
| --- | --- | --- | --- |
| CVE-2026-33322 | MinIO，2025-09-07 构建 | 未给出 | NVD/GHSA 描述 OIDC JWT 算法混淆；修复于 `RELEASE.2026-03-17T21-25-16Z` |
| CVE-2026-33419 | MinIO，2025-09-07 构建 | 未给出 | NVD/GHSA 描述 LDAP STS 用户枚举/无速率限制；修复于 `RELEASE.2026-03-17T21-25-16Z` |
| CVE-2026-77405 | `amqp091-go` v1.10.0 | 1.13.0 | NVD 描述 TLS 最低版本配置；修复 1.13.0 |
| CVE-2026-77408 | `amqp091-go` v1.10.0 | 1.13.0 | NVD 描述 AMQP shortstr 长度截断；修复 1.13.0 |
| CVE-2026-77411 | `amqp091-go` v1.10.0 | 1.13.0 | NVD 描述恶意 longstr 导致解析错位；修复 1.13.0 |
| CVE-2026-33186 | gRPC v1.72.0 | 1.79.3 | Trivy 当前漏洞库记录 |
| CVE-2025-68121 | Go stdlib v1.24.6 | 1.24.13（或受支持的更高分支） | Trivy 当前漏洞库记录 |

- 两个 MinIO 自身 CVE 的 Trivy `FixedVersion` 为空，但 NVD 引用的 MinIO 官方 GHSA 明确给出 2026-03-17 修复版本。应以固定上游 release 重新构建/复扫，而不是因 Trivy 字段为空就视为无修复。
- 这 7 个是镜像中组件/二进制的扫描命中，不等价于 7 条均可从公网利用。OIDC/LDAP/AMQP 配置是否启用未确认；MinIO 的容器端口没有发布到宿主机，但这不证明其 Docker 网络内不可达。当前仅检查了环境变量名，没有发现显式 `MINIO_NOTIFY_AMQP_*`、`MINIO_IDENTITY_OPENID_*` 或 `MINIO_IDENTITY_LDAP_*` 项；这不足以排除持久配置中启用相关功能。
- 运行时 Docker 网络检查显示 MinIO 位于 `sakura-prod_sakura-net`，同网包括 `sakura-api`、`sakura-web`、`sakura-grafana` 等服务。因此“未发布宿主机端口”不能作为网络隔离依据；容器间可达性仍存在。
- API 容器同时存在 `Minio__*` 与 `R2__*` 配置键；进一步只读取非敏感的 provider 配置后，确认部署环境 `Storage__Provider=R2`，API 启动日志确认因此跳过数据库内旧存储配置覆盖。`Program.cs` 的 `ApplyStorageConfigOverridesAsync`（80-88 行）也明确了该优先级。因此当前 API 选择 R2，不是 MinIO；但不能据此认定 MinIO 已无其他调用方或可立即删除。
- 本轮从运行中的 `sakura-web` 执行 `nginx -T` 只读检查，确认存在 `minio:9000` 上游和 `/media/sakurafilter/` 到该上游的图片反代。因此生产 Web 配置了 MinIO 图片读取路径；“API 主存储选择 R2”不能推导为“MinIO 无生产用途”。MinIO 仍在 `sakura-prod_sakura-net`，在迁移图片读取并验证前不可移除。过去 24 小时容器日志没有匹配到该路径的访问行，但未确认 Nginx 是否将 access log 写入容器日志，所以这不是零流量证明。
- 运行时隔离检查：MinIO 进程 UID 0；容器未设置 `ReadonlyRootfs`、`CapDrop`、`SecurityOpt` 或 PID 限额，内存限制为 1 GiB。Grafana 进程以 UID 472 运行，宿主机仅绑定回环地址，但同属生产网络。MinIO 这些配置扩大了漏洞被利用后的影响面，应在隔离候选中评估非 root、只读根文件系统、最小 capabilities 和网络收敛；不可直接对当前容器热改。
- 修复方向：在隔离环境选择固定、可追溯且含上游修复的 MinIO release/digest；用独立测试卷和生产备份副本验证启动、现有对象读取、上传/下载、策略/IAM、生命周期和 R2/应用集成，再生成新 SBOM/Trivy 结果。不得直接覆盖当前生产卷或对正式 R2 桶做写入测试。
- NVD 数据引用了 MinIO 官方修复 release 字符串；但 GitHub Releases API 和 Git tag-ref API 对该名称均返回 404，Docker Hub Tags API 与 Registry manifest API 超时。因此本轮确认了 NVD 所记录的修复声明，尚未确认可下载的官方容器 tag/digest 或其源码 tag；没有拉取镜像。候选选择前必须通过可访问的官方制品/源码渠道解决这一证据缺口，不能猜 tag。
- 本机 `minio/minio` 缓存只有 `latest`，digest 与运行镜像相同；没有可立即隔离扫描的已缓存修复候选。

## 2026-12-02 当日复扫与上游版本验证

- 使用本机 Trivy `0.76.2`，漏洞库更新时间 `2026-12-01 19:01:25 UTC`，对现有本地镜像执行 `trivy image --skip-db-update --scanners vuln`，未拉取镜像、未改运行容器。`minio/minio:latest`（Image ID `sha256:14cea493d9a34af32f524e538b8346cf79f3321eff8e708c1e2960462bd8936e`）复扫得到 7 个唯一 Critical、71 个唯一 High；`grafana/grafana:11.2.0`（Image ID `sha256:408afb9726de5122b00a2576763a8a57a3c86d5b0eff5305bc994ceb3eb96c3f`）得到 7 个唯一 Critical、78 个唯一 High。包实例数会因同一 Go 依赖出现在多个二进制而高于唯一 CVE 数；不得相加成唯一漏洞数。
- MinIO Critical 集合含 `CVE-2025-68121`（Go stdlib）、`CVE-2026-33186`（gRPC）、`CVE-2026-33322`、`CVE-2026-33419`（MinIO）及三个 AMQP CVE（`CVE-2026-77405/77408/77411`）。Grafana Critical 集合含 `CVE-2024-8986`、`CVE-2024-9264`、`CVE-2025-68121`、`CVE-2026-33186`、`CVE-2026-33815/33816` 及 `GHSA-r277-6w6q-xmqw`。这些是镜像扫描命中，不等于攻击链前置条件都满足；Grafana 的 duckdb/SQL Expressions、插件产物和 MinIO 的 OIDC/LDAP/AMQP 配置仍需分别判定。
- 通过 NVD API 再次确认 `CVE-2026-33322`、`CVE-2026-33419` 的修复声明均指向 `RELEASE.2026-03-17T21-25-16Z`。但针对该精确名字，GitHub Releases latest 仍返回 2025-10-15，GitHub Git Ref API 和 GitHub GHSA API 返回 404、`git ls-remote --exit-code` 未找到该 tag；Docker Hub tag/manifest 查询超时。因此“NVD 记载存在修复版本”已确认，但可下载的 OSS 源码 tag、官方镜像 tag 和 digest 仍未验证，禁止猜 tag 或部署。
- 当前生产运行态健康端点只读检查：Grafana `/api/health` 返回 200、版本 11.2.0；Prometheus `/-/ready` 返回 200。健康不代表安全项已关闭。生产 API 的非敏感 `Storage__Provider` 当前为 `r2`；Nginx 图片反代仍连接 MinIO。未读取或输出任何密钥值。
- 通过 `mc admin config get` 对运行中的 MinIO 做了只读配置查询，认证客户端配置仅通过临时进程环境传入、没有持久化。输出经过字段级脱敏：OIDC 的 `config_url` 与 `client_secret` 字段均非空，但 `enable` 值无法从当前 CLI 返回格式可靠解析；LDAP 的 `enable` 同样无法可靠解析；AMQP 明确返回 `enable=off`。因此 OIDC/LDAP 必须按“状态未证实、按可能启用处理”，不能用漏洞前置条件不满足为由降低优先级；没有打印或保存任何敏感值。
- CodeGraph 对精确 Compose/证据文件请求仍误命中 `spike-test` 合成数据脚本，未提供目标文件证据。状态诊断确认索引仍 stale；执行一次诊断所给 `codegraph index --root "F:\sakurafilter-real"` 后工具报告 906/906 文件未变更，但随后 freshness 状态仍沿用旧 dirty hash。CodeGraph 暂不能作为本轮这些文件的证据源；本节仅记录独立运行时和 NVD/Trivy 结果，未把错误索引命中当作配置依据。

## 2026-12-02 后续只读复核

- 对当前运行镜像再次执行 `trivy image --skip-db-update --scanners vuln`，漏洞库仍在有效期内，结果与 `2026-12-02-trivy-current-db-runtime-rescan.md` 的 Critical/High 汇总一致。7 个生产网络服务镜像均已覆盖：API 0/0、Web 2/59、PostgreSQL 1/62、Meilisearch 1/11、MinIO 7/71、Grafana 7/78、Prometheus 2/54（前项 Critical、后项 High，按唯一 CVE ID 计数）。API/Web/监控之外的 Critical 还包括 Web/Meilisearch 的 OpenSSL 命中、PostgreSQL `gosu` 二进制内的 Go stdlib 命中，以及 Prometheus 的 Go stdlib/gRPC 命中；均需按二进制/OS 包分别评估，不能把报告命中直接等同公网可利用。
- 只读检查容器 Compose 标签发现生产网络实际由多个 Compose 来源拼成：API、Web、PostgreSQL、Prometheus、Grafana 的 `config_files` 指向 `F:\sakurafilter-real\docker-compose.prod.yml`；MinIO 与 Meilisearch 的 `config_files` 指向另一工作区 `F:\sakurafilter-perf\docker-compose.prod.yml`。按工作区边界没有读取另一工作区文件。因而生产服务的权威 Compose 来源尚未统一，此项仍阻止 GO。
- 当前运行端口绑定复核：Web 对宿主机 `80/443` 绑定通配地址；Grafana 仅 `127.0.0.1:3100`、Prometheus 仅 `127.0.0.1:9090`；API、PostgreSQL、Meilisearch、MinIO 未发布宿主机端口。前述监控绑定与 `F:\sakurafilter-real\docker-compose.prod.yml` 当前值一致；但这不替代宿主机/云防火墙的外部边界验证。生产网络内服务仍可互相访问。
- MinIO 官方制品可用性再核验：GitHub 官方 release 列表最近版本仍为 `RELEASE.2025-10-15T17-29-55Z`；精确修复名 `RELEASE.2026-03-17T21-25-16Z` 的 release API 返回 404、tag matching-refs 为空，官方二进制下载端点返回 410。Docker Registry manifest 检查因连接超时未完成。故仍没有已验证的源码 tag、可下载官方镜像或 digest；没有拉取镜像或启动候选。
- CodeGraph 对工作区执行 `autoRefresh=true` 后，精确的 `docker-compose.prod.yml` 查询已返回目标文件证据，不再命中 `spike-test`；但独立 `codegraph_status` 仍报告旧 dirty hash（`e519…` 对比当前 `a73…`）和 888 文件旧 artifact。故本轮能够使用明确的文件切片完成 Compose 核验，但 CodeGraph freshness 状态端点仍未闭环；没有重复执行 shell index。
- 上述检查均未修改生产容器、卷、数据库、网络、Cloudflare/R2 或凭据。

## 当前判断

- Grafana 的第三方插件安装面较小，CVE-2024-9264 的已知利用前置条件当前不完整；仍需关闭内置插件告警与版本风险，并确认手工数据源配置。
- MinIO 仍是明确的升级阻塞项：运行版本早于两个 MinIO 官方修复版本，且镜像使用 mutable `latest`。必须先隔离验证新版本兼容性及回滚，再进入发布候选评审。
- 本次审计未更改生产状态；总体仍为 **NO-GO**。

## 参考

- Trivy 复扫汇总：`2026-12-02-trivy-current-db-runtime-rescan.md`
- MinIO/Grafana Trivy 明细：`2026-11-29-running-sakura-minio-trivy-high-critical.json`、`2026-11-29-running-sakura-grafana-trivy-high-critical.json`
- NVD 与其引用的 MinIO 官方 GHSA：`https://nvd.nist.gov/vuln/detail/CVE-2026-33322`、`https://github.com/minio/minio/security/advisories/GHSA-5cx5-wh4m-82fh`、`https://nvd.nist.gov/vuln/detail/CVE-2026-33419`、`https://github.com/minio/minio/security/advisories/GHSA-jv87-32hw-hh99`、`https://nvd.nist.gov/vuln/detail/CVE-2026-77405`、`https://nvd.nist.gov/vuln/detail/CVE-2026-77408`、`https://nvd.nist.gov/vuln/detail/CVE-2026-77411`
- Grafana 安全公告：`https://grafana.com/security/security-advisories/cve-2024-9264/`、`https://grafana.com/security/security-advisories/cve-2024-8986/`
