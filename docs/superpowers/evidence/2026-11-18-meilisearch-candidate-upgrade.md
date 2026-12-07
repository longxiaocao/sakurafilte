# Meilisearch 候选升级与隔离 API 验证

## 扫描基线

- Scanner: Trivy 0.76.2，DB v2；扫描时 `UpdatedAt=2026-11-17T13:00:16Z`、`NextUpdate=2026-11-18T13:00:16Z`。扫描时间为 `2026-11-18 01:30 +08:00`，数据库当时有效。
- 扫描报告：`trivy-meilisearch-prod-v1.12-20261118-fresh.json`、`trivy-meilisearch-1.16-20261118-fresh.json`、`trivy-meilisearch-1.57.0-20261118-fresh.json`。
- 1.57.0 版本由候选容器内 `meilisearch --version` 确认；官方 GitHub release API 返回 tag `v1.57.0`、发布时间 `2026-11-16T09:22:49Z`：https://github.com/meilisearch/meilisearch/releases/tag/v1.57.0。

## 漏洞结果

| 镜像 | 扫描镜像 ID | Alpine | 唯一 Critical | 唯一 High |
| --- | --- | --- | ---: | ---: |
| 正式镜像 `getmeili/meilisearch:v1.12` | `sha256:c9fac23131cca4db95173d41cc50fd5639121ee381795528fdd7522d7978a7b8` | 3.20.5 | 1 | 11 |
| 候选 `docker.m.daocloud.io/getmeili/meilisearch:v1.16` | `sha256:c0c45cb82a96221d7c855d1cc36ca04ff4b3ce6330fbd8df5ba82e86e632a053` | 3.20.7 | 1 | 9 |
| 候选 `docker.m.daocloud.io/getmeili/meilisearch:latest`（经版本确认是 1.57.0） | `sha256:91bf09897482c17205c8faeca8daa8d57999fb9de20d862763cdfa92ba4ec790` | 3.22.8 | 0 | 0 |

旧镜像基于停止维护的 Alpine 3.20。Trivy 对 1.57.0 报告未检测到语言依赖清单，0/0 仅表示当前有效数据库与扫描器覆盖范围内没有 Critical/High，不能解释为 Meilisearch 二进制已经过完整 SCA 或没有漏洞。正式配置仍固定在 1.12；这里没有改 Compose 或正式服务。

## 隔离功能验证

- 候选容器 `sakura-candidate-meili-1570-20261118` 使用 `--network none`、不发布端口、不挂载卷；仅有临时测试 master key。
- `/health` 返回 `{"status":"available"}`。
- 通过 HTTP API 创建临时索引，更新 searchable/filterable attributes，写入两条合成文档；任务均以 `succeeded` 结束。
- 以 `q="SL 5678"` 和 `type = "Oil Filter"` 过滤查询，准确返回 `fixture-1` 一条记录。
- 临时索引删除任务以 `succeeded` 结束，之后临时候选容器已删除。候选镜像仍保留在本地供后续候选验证。
- 当前工作区 Meili 相关无集成测试回归通过：`MeiliSearchDisplayNumberTests`、`MeiliSanitizeEquivalenceTests`、`MeiliIndexDocumentContractTests`、`MeiliLegacyAggregateCompatibilityTests` 共 21/21。命令使用 `--no-restore`，未连接数据库或远程 Meili。

## SakuraFilter provider 全量验证

- 从隔离恢复库再克隆出独立数据库 `meili1570_provider_smoke_20261118`（48,733 个产品），避免 API `IndexReplayWorker` 消费原恢复库队列。一次性 API、PostgreSQL clone、Meili 1.57.0、无持久卷的 MinIO 全部在 Docker internal network；API 无宿主端口，自动迁移关闭。
- 由 SakuraFilter API 管理端重建接口调用真实 `MeiliSearchProvider` 完成索引初始化和完整重建；耗时约 52 分钟。索引 `products_v3` 最终 48,733 文档，和克隆库产品数一致；API reindex 任务 errors=0，Meili failed/canceled tasks=0，`/health/ready` 全部检查 healthy，Meili `isIndexing=false`。此时长是本机候选实测，不代表生产硬件耗时；上线需预建索引或把重建时间纳入窗口与回滚设计。
- 对克隆库里真实记录 ID `41700`（`oem_no_display="SH 56212"`、MR.1 为 NULL、已发布且未停售）进行 Meili 精确过滤验证：查询 `SH 56212`、`SH-56212`、`SH56212` 均命中同一文档 `id=41700`，`oem_no_1="SH 56212"`。SakuraFilter `/api/public/search/aggregate` 三种写法也均返回 HTTP 200；该接口使用宽松 typo 检索，未据此宣称 top-N 相关性验收通过。
- provider 级测试完成后，一次性 API、Meili、MinIO 和 internal network 已清理；克隆数据库及容器内 dump 删除。原恢复库、正式数据库、正式 Meili volume 和生产容器未修改。

## 验证范围与未关闭事项

本次已验证 1.57.0 的原生 API 和 SakuraFilter .NET provider 完成全量索引及真实目录样本检索；仍未验证生产索引快照原样恢复、与 1.12 同数据集搜索相关性/性能对比、旧版回滚兼容或生产负载。升级生产 Meili 前还需完成上述兼容/回滚评估，并在批准窗口使用固定 digest 执行。

生产 NO-GO 仍由该数据/回滚验证、其他未关闭的安全和网络边界、R2 独立凭据、发布窗口/责任人等门槛共同决定；本次没有访问或修改生产数据库、生产 Meili volume、Compose、容器或索引。

## 2026-11-18 回滚 API 与分隔符输入只读复核

- 对隔离候选 API `sakura-candidate-api-head-20261117` 与旧版回滚 API `sakura-candidate-rollback-api-20261117` 使用相同测试数据库 `sakurafilter_candidate_20261117` 和相同 Meilisearch 1.12 服务执行只读 `POST /api/public/search/aggregate`；未输出或修改任何凭据、生产资源或索引。
- 当前候选 API 对 `SH 56212`、`SH-56212`、`SH56212` 均返回 1 个结果。重复 5 轮共 15 次请求后结果数稳定；空格/连字符输入首显 OEM3 为 `MD-027 A`（ALCO FILTERS），无分隔符输入首显 OEM3 为 `503133082`（IVECO）。恢复副本查询确认这两个 OEM3 都关联同一产品 ID `41700`，其 OEM NO 1 为 `SH 56212`、MR.1 为空。因此本次观测是同一产品下不同 OEM3 别名的首显差异，不是产品主记录错配；不据此声称相关性排序已全面验收。
- 同一三组请求在旧版回滚 API 上均返回 0 个结果。该结果再次证明“仅回退 API/Web 镜像、保留当前数据与索引”不安全；发布回滚必须另有已演练的数据/搜索索引恢复方案，或先修正并验证旧 API 对 MR.1 为空记录的兼容性。
- 候选 API 第一条冷请求 `SH 56212` 耗时约 3.67 秒并返回 5 条；对应 API 日志记录 provider 内 `LoadOemExactBoostHitsAsync` 的 PostgreSQL 查询被 1 秒 linked cancellation 取消，随后控制器执行 PG fallback。预热后 15 次请求（3 种写法各 5 次）均返回 1 条。冷/热路径的结果数与延迟差异尚未通过修复验收，不以预热后的稳定结果掩盖该问题。
- 追查到 `LoadOemExactBoostHitsAsync` 把归一化 OEM3 子串条件与跨表 products.OEM2 精确条件用一个 `OR` 连接。隔离副本 `EXPLAIN ANALYZE` 显示该计划对 cross_references 与 products 采用并行全表扫描，执行约 471 ms；对应 migration 048 的归一化表达式索引实际存在。只读拆分计划中，OEM3 分支使用 `ix_xrefs_oem_no_3_normalized_trgm`（约 0.4 ms），OEM2 分支使用 `ix_products_oem_2_normalized_exact` 并按 product_id 索引关联（约 11.4 ms）。这是计划验证，不代表实现已变更或端到端延迟已修复。
- 建议的最小实现是把两种匹配拆成分别可用索引的查询，合并后按 product_id 去重，并保持原有 sortOrder 语义与 30 个产品上限；需先添加覆盖两个分支及同产品多 OEM3 别名的集成回归，再实现并比较冷/热路径结果与延迟。
- CodeGraph CLI `codegraph index` 显示 `8552bfa20219bb6661db1c18452f147f`、773 个文件且无变化；`codegraph doctor` 显示 fresh。重新执行 setup 后 CLI artifact 创建时间为 `2026-11-17T22:31:37Z`，但 CodeGraph MCP `codegraph_status` 同一 SQLite 路径仍返回数据库 snapshot `ba79fde5e0b920d2a44d62e5d3d2dd0f`；MCP artifact 状态已反映更新。CLI 与 MCP 的数据库 snapshot 仍不同步，不能宣称 MCP 已同步。
- 旧版回滚 Web 容器 `sakura-candidate-rollback-web-20261117-r2` 的 Docker healthcheck 使用 `http://localhost/health`，因此标记 unhealthy；在同一容器内直接对 `http://127.0.0.1/health` 检查退出码为 0，而 `localhost` 检查因连接拒绝退出码为 1。映射的 HTTPS `/health/ready` 与 `/` 也均返回 200。当前正式 Web 使用 `127.0.0.1` healthcheck 且 healthy；所以这不是镜像或页面故障，而是该回滚容器覆盖配置中的地址不匹配。回滚演练需将探针地址改为 `127.0.0.1` 后重建容器，并验证健康状态。

## 2026-11-18 OEM 精确补位查询索引优化复核

- 根因已在 `MeiliSearchProvider.LoadOemExactBoostHitsAsync` 修复：把跨 `cross_references.oem_no_3` 与 `products.oem_2` 的 `OR` 拆成两个可独立使用索引的分支，并以 `UNION` 合并去重；没有新增迁移或修改生产数据/索引。
- 真实 PostgreSQL 集成回归在本轮临时容器的 `sakurafilter_int_tests` 数据库执行：`LoadOemExactBoostHitsAsync` 相关测试 6/6 通过，覆盖 OEM2 三种分隔符、OEM2/OEM3 联合分支去重、xref OEM3 命中、MR.1 为空的 OEM2 命中；整个 `PostgresSearchProviderIntegrationTests` 类 34/34 通过。
- 完整 `SakuraFilter.sln` 构建通过，0 警告、0 错误。完整 solution 非集成测试 794/794 通过（API 720、ETL 74）；`git diff --check` 通过。
- 修复后隔离恢复库 EXPLAIN ANALYZE 为约 1.17 ms，OEM3/OEM2 分支分别使用现存归一化索引；旧 OR 计划约 471 ms。上述是数据库执行计划证据，不是 API 冷启动端到端延迟结果。
- 已基于当前工作区构建本地验证镜像 `sakurafilter-api:meili-union-20261118`（image ID `sha256:7814fdedf589c0d476760b6495a06e8e678517d6dd285f456ba932054d79ec5c`）。这是 dirty workspace 的临时测试镜像，没有 OCI revision label，不是发布候选，也未覆盖既有 tag。Docker Release 构建成功、0 错误，但有 16 条既存 nullable/async 编译警告。
- 新镜像 API 仅绑定 `127.0.0.1:55163`，使用现有隔离候选网络和恢复库；Npgsql 会话设置 `default_transaction_read_only=on`，`Db__AutoMigrateOnStartup=false`。`/health/ready` 返回 200。为避免复制约 3.1 GB 的恢复库，测试直接复用该隔离库的只读会话；索引后台 worker 的 `SELECT FOR UPDATE` 被 PostgreSQL 只读保护拒绝，未能运行后台消费。这些 worker 日志错误是测试隔离措施的结果，不等同于完整生产拓扑的后台服务验收。
- 新镜像实际 HTTP `POST /api/public/search/aggregate` 串行执行 15 次：`SH 56212`、`SH-56212`、`SH56212` 各 5 次均 HTTP 成功、`Total=1`。三种写法均返回同一结果 `key=AT 45810`、`oem2=SH 56212`、`productName1=Hydraulic Filter`。服务启动后的首次请求约 258 ms；其余 14 次约 4–44 ms，持续预热后约 4–6 ms。请求窗口内未发现 `LoadOemExactBoostHitsAsync` 查询取消或 PG fallback 日志。
- 该 HTTP 结果证明当前隔离候选数据集上的别名/分隔符一致性及本次冷启动路径不再复现原 1 秒取消；它不是生产流量压测，也不证明其他查询形态或高并发下的性能。测试 API 容器已移除，本地验证镜像保留；数据库只读保护拒绝索引 worker 写型锁查询。
- CodeGraph CLI 增量索引已返回 snapshot `8552bfa20219bb6661db1c18452f147f`（773 个文件，增量解析 2 个文件）；紧接着 CodeGraph MCP `codegraph_status` 仍报告数据库 snapshot `ba79fde5e0b920d2a44d62e5d3d2dd0f`。因此 CLI 已更新，但 MCP 数据库状态仍不同步，需单独排查，不能宣称两端均已刷新。

## 2026-11-25 Meilisearch 1.57.0 新鲜漏洞库复扫

- 对本机已有镜像 digest `sha256:91bf09897482c17205c8faeca8daa8d57999fb9de20d862763cdfa92ba4ec790`（容器内版本确认 `1.57.0`、amd64）使用 Trivy 0.76.2 和独立缓存中有效 DB v2 复扫；结果 5 个唯一 CVE（0 Critical、0 High、3 Medium、2 Low），均为 Alpine 3.22.8 的 OpenSSL 包。报告：`2026-11-25-trivy-candidate-meilisearch-1.57.0-local.json`。
- 此结果与 2026-11-18 的初扫相比新增了 Medium/Low 项，说明“0 Critical/High”不等于零风险。该镜像仅是本地代理来源的候选；版本和 digest 已固定到报告，但供应链来源核验、与当前 API revision 的回归、生产数据索引恢复/回滚兼容仍未完成。未修改 Compose、生产容器、卷、数据库或索引。
- 只读查询 Docker Hub 官方 manifest `getmeili/meilisearch:v1.57.0` 时连接超时，无法核实代理镜像 digest 与官方 registry manifest 是否完全一致；不把此前官方 release tag 存在等同于镜像来源已验证。

### CodeGraph 索引复核补充

- 本轮 CLI 增量索引返回 snapshot `8552bfa20219bb6661db1c18452f147f`（776 个文件，本次解析 4 个变更文件），`codegraph doctor` 显示 ready/fresh；MCP `get_index_stats` 也读到该 snapshot，但 MCP `codegraph_status` 仍返回旧 ID `ba79fde5e0b920d2a44d62e5d3d2dd0f`。刷新后针对精确 Dockerfile 的 `codegraph_context` 仍把旧 OpenAPI JSON 排在前面，说明工具可调用但状态与相关性仍不一致；精确内容本轮回退到工作区文件核实，不宣称 CodeGraph 已完全修复。

## 2026-11-18 生产 API 构建路径与健康探针验收

- 复核 `docker-compose.prod.yml` 后确认生产 API 实际以 `backend/` 为 build context、使用 `docker/Dockerfile.api`（Compose 中路径为 `../docker/Dockerfile.api`）；之前 Noble 漏洞扫描的 `backend/Dockerfile` 不是生产构建路径。因此此前 `backend/Dockerfile` 的扫描不能代表生产 API 镜像，本节改为直接验证生产实际 Dockerfile。
- `docker/Dockerfile.api` runtime 已从 Alpine 切换为 `mcr.microsoft.com/dotnet/aspnet:8.0-noble`，安装最小运行所需的 `curl`、`wget`、`tzdata`、`libicu74`；复用 Noble 镜像已有的 UID/GID 1000，显式设置 `HOME=/home/sakura`，并预建 DataProtection 路径，以兼容生产 Compose 中 UID 1000 的密钥卷初始化方式。应用仍以 `1000:1000` 非 root 身份运行。
- 生产 Compose 与镜像原健康探针使用 `wget --spider`，它发 HEAD；当前源码 `/health/live` 为 GET-only。隔离容器中 GET 返回 200，而 HEAD 稳定返回 405；旧运行镜像支持 HEAD，解释了旧容器 healthy 但当前源码候选 unhealthy 的差异。已将 `docker-compose.prod.yml` 和 `docker/Dockerfile.api` 探针统一改为 `curl` GET。
- 按生产 Dockerfile 构建的本地候选 `sakurafilter-api:candidate-prod-noble-20261118`，镜像 ID `sha256:bc9b816947cd337a55f218353a3b32ee6cb65501d5d20e141344dd42988cf993`，平台 `linux/amd64`、运行用户 `1000:1000`；无 OCI source revision label，来源为 dirty workspace，不能作为不可变发布产物。
- 隔离网络内以 tmpfs PostgreSQL、Meilisearch、MinIO 和临时 DataProtection volume 启动候选：容器状态 healthy，`/health/live` 与 `/health/ready` 均为 HTTP 200，readiness 中 postgres/meili/fallback/backgroundServices 检查 healthy；UID 1000 成功向挂载的密钥目录写入 DataProtection key。测试未连接生产网络/卷/服务，也未使用生产凭据。
- 该临时 PostgreSQL 只应用 API 自动 EF 迁移，未执行生产 SQL 迁移脚本；数据库缺少 `typeahead_dict` 并产生预期的启动预热告警。因此该结果仅证明基础镜像、用户权限、探针和健康端点可运行，不是全 schema、真实目录搜索或完整预生产验收。临时 API/Postgres/Meili/MinIO 容器、隔离网络和 DataProtection volume 均已移除；本地候选镜像保留。
- Trivy 0.76.2 vulnerability DB 从 GHCR 更新，扫描时 DB `UpdatedAt=2026-11-17T19:04:24Z`、`NextUpdate=2026-11-18T19:04:24Z`，扫描时有效。移除不再需要的 wget 并重建后的最终候选完整扫描显示 Ubuntu 24.04 OS 包 43 项（0 Critical、0 High、37 Medium、6 Low）；API 与 .NET runtime dependency files 均无漏洞项。`--severity CRITICAL,HIGH --exit-code 1` 对最终候选返回 0。JSON 报告保存在系统临时目录，不入仓库。
- `docker compose -f docker-compose.prod.yml --env-file .env.prod config --quiet` 通过；Compose 仅提示顶层 `version` 字段已废弃。`git diff --check` 通过（仅提示现有 Dockerfile CRLF 将转为 LF）。
- 最终镜像重建后的再次隔离启动确认：Docker health 为 healthy；容器内 GET `/health/live`=200、`/health/ready`=200，readiness 的 postgres/meili/fallback/backgroundServices 均 healthy；UID 1000 对临时 DataProtection volume 写入成功。最终本地镜像 ID 为 `sha256:0e41c26ac3274673fdc01aa492e474ea9233ba8541cb78c0e9df18481440c78a`。本地复验容器、临时依赖、隔离网络和卷已删除。
- 生产 Compose 当前服务未重建或重载；实际生产网络边界、R2 凭据与对象验收、回滚恢复演练、发布窗口/负责人等门槛仍未关闭。该本地候选不是生产部署，也不改变当前 `NO-GO` 结论。
