# SakuraFilter 生产上线收口计划

> **执行说明：** 逐阶段推进；每个上线门槛都要有可复核证据。候选环境验证通过不代表生产已经发布。生产变更只在明确批准的发布窗口内执行，并保留可回退路径。

**目标：** 在不无限扩大扫描范围的前提下，证明当前应用候选满足业务、数据、存储、安全和回滚门槛，并完成一次可控生产发布。

**方法：** 以当前正式运行拓扑为基准，区分真实生产依赖与仅在本机运行的辅助服务。优先通过只读检查和隔离副本获取证据；任何会写入生产数据库、R2 或替换生产容器的验证均放在批准的发布窗口。对漏洞采取可达性、实际启用、修复可用性和缓解措施驱动的风险决策，不以“所有镜像 CVE 归零”为目标。

**技术栈：** .NET 8、Vue 3、PostgreSQL、Meilisearch、Cloudflare R2、Docker Compose、Playwright、Trivy。

**依据：** `docs/superpowers/plans/2026-11-04-production-readiness.md`、`docker-compose.prod.yml`、当前运行容器配置与本计划中的 Go/No-Go 门槛。

## 全局约束

- 不使用或替换真实生产数据库卷、对象存储数据或生产容器来做候选验证。
- 不输出、复制或提交密钥、JWT、数据库密码、R2 凭据和 `.env.prod` 内容。
- 若生产凭据意外出现在诊断输出或其他非密钥安全通道，立即按已暴露处理：记录受影响凭据类别但不记录值；暂停发布 GO，先获准轮换并在隔离/受控发布窗口验证所有消费者已切换。未轮换前不得继续部署或声称生产就绪。
- 不运行会清空、重建索引或自动应用迁移的命令；生产 Compose 的历史数据迁移服务保持禁用。
- 所有发布镜像使用已验证的不可变 tag 和 digest，并记录 OCI revision。
- 候选配置必须与生产 R2、DataProtection、备份挂载和 ETL 运行配置一致；仅允许主机端口、独立容器名、网络和测试数据卷不同。
- 可接受的剩余漏洞必须记录 CVE、实际组件/路径、可达性、缓解措施、责任人和复查期限；无修复版本不等于自动接受。
- 未取得本次发布窗口与回滚责任人确认前，不替换生产 API/Web 或基础服务容器。

---

## 当前已知基线

- 当前正式样式栈 API 使用 R2，必要配置已注入；`R2__PublicEndpoint` 未显式设置时，代码会回退到 bucket 默认 R2 endpoint。
- 当前正式样式栈 API、Web、PostgreSQL、Meilisearch、MinIO、Grafana、Prometheus 均在运行；API readiness 返回 healthy，API/Web/PostgreSQL/MinIO Docker health 为 healthy。
- 本地正式样式栈仍运行旧 API/Web 镜像；候选 revision `59436475a081` 的 API/Web 镜像在当前 Trivy 数据库下 Critical/High 为 0，隔离候选的管理员只读浏览器矩阵先前为 5/5。
- 生产主库 `catalog.oem_product_images` 与 `public.product_images` 当前均为 0 条；公开产品 `SH56212` 返回 200、图片数组为空。因此 R2 图片链路没有真实图片样本可验证。
- 最近生产数据库备份文件 `_backups/sakurafilter-prod-pre049-20261114.dump` 存在，约 233.6 MB；文件存在尚不能证明可恢复。
- 当前宿主机 registry 出网失败，Trivy 漏洞库刷新失败。最近已缓存扫描发现旧 API/Web 与 PostgreSQL/Meilisearch 多个有修复版本的 CVE；MinIO/Grafana/Prometheus 含扫描器标记为 `affected` 且未给修复版本的二进制漏洞。
- 正式样式栈 Grafana `3100` 与 Prometheus `9090` 绑定所有主机接口；是否可从公网访问取决于防火墙和网络策略，须实测或限制访问。
- 工作区既有生产准备计划含未提交用户修改及两个未跟踪 `.env.prod` 备份；本计划不覆盖或清理它们。

## Go/No-Go 发布门槛

**GO 必须同时满足：**

1. 候选 API/Web 的完整回归通过，镜像带源码 revision，扫描报告可复现。
2. 候选针对隔离恢复的数据副本完成 API、Meili 与 R2 等价配置的关键路径测试；R2 图像读写用独立测试前缀并清理探针，不触碰正式业务对象。
3. 数据备份在隔离数据库成功恢复，记录恢复耗时、表/行数基线及迁移版本；生产发布迁移已明确为无破坏且可前滚，发布前后数据检查 SQL 已准备。
4. 生产 Web/API 暴露面明确；Grafana/Prometheus 不需要公网访问时绑定 loopback/VPN 网段或由防火墙明确阻断公网访问。
5. 运行时依赖漏洞已修复或有经过审查的缓解措施；辅助组件 CVE 已按是否在生产使用、端口可达性、漏洞所在二进制和修复版本形成风险记录。未修复 Critical 若可从不可信网络到达，或可能影响保密性/完整性/可用性且无缓解，则 NO-GO。
6. 当前版本与目标候选的镜像 digest、Compose 差异、回滚命令、回滚数据边界、值守人和发布窗口均记录；回滚演练证明容器版本可恢复，数据库恢复方案与 R2 对象一致性有明确决策。
7. 发布窗口内生产只读冒烟通过，业务负责人确认验收；任一关键检查失败则停止继续发布并按阈值回滚。

## 执行阶段

### 阶段 1：冻结候选与验证材料

- [x] 读取当前 HEAD、工作区状态和候选镜像 OCI revision，确认候选源码确为预期版本；不把现有用户变更纳入候选。
- [x] 导出候选 API/Web 及目标基础镜像的本地 digest、tag、revision、Trivy 版本/数据库更新时间，保存不含密钥的扫描 JSON 与摘要。候选及 API/Web build/runtime 基础镜像 digest 均已记录；Trivy 数据库新鲜度仍有单独未完成门槛，见 `docs/superpowers/evidence/2026-11-16-candidate-freeze.md`。
- [x] 恢复 Docker Registry 访问后，更新 Trivy DB；若无法恢复，使用经批准的离线漏洞库并明确数据库日期，不将过期数据库报告称为当前扫描。默认镜像源超时，已通过 GHCR 更新并以未过期数据库重扫；详见 `docs/superpowers/evidence/2026-11-16-candidate-freeze.md`。
- [x] 对候选 API/Web 执行 `trivy image --scanners vuln --format json` 和 `npm audit --omit=dev`，确认报告与镜像 revision 对应。扫描数据库新鲜度和依赖风险仍需后续处置。
- [x] 产出“候选冻结表”：服务、tag、digest、源码 revision、扫描时间和报告路径。任何构建输入变化都必须重新生成候选与报告。记录见 `docs/superpowers/evidence/2026-11-16-candidate-freeze.md`。

### 阶段 2：确认生产实际依赖与网络边界

- [x] 从脱敏后的 Compose 渲染结果、容器 inspect 和运行环境只读取证，确认 API 的 R2 endpoint/bucket 配置存在；比较变量是否配置时不得显示变量值。已确认正式 API 使用 R2，但候选 API 使用 MinIO，配置不一致，详见 `docs/superpowers/evidence/2026-11-16-runtime-boundary.md`。
- [x] 对照业务调用链确认当前 API 图片读流通过 `IObjectStorage` 与 `/api/public/images/{key}` 代理实现；R2 默认 PublicEndpoint 逻辑与目标候选一致。实现路径和默认值已核实，但候选运行时 provider 未对齐，实际 R2 验证留在阶段 3，详见 `docs/superpowers/evidence/2026-11-16-runtime-boundary.md`。
- [ ] 通过宿主机防火墙规则和外部受控探测确认 3100/9090 是否能从非管理网络访问；若无需公网访问，收紧为 loopback/VPN 并在候选配置中验证。本机检查发现 IPv4/IPv6 全接口绑定，外部可达性未证实；详见 `docs/superpowers/evidence/2026-11-16-runtime-boundary.md`。
- [ ] 确认 MinIO 是否是生产必需服务。若仅为历史遗留且无消费者，记录其隔离/后续退役决策；不得为减少扫描数字直接停容器。正式 API 当前配置为 R2，MinIO 仍在生产 Compose/网络内；其他消费者核查未完成。
- [x] 生成生产与候选 Compose 配置差异清单，仅列值或挂载路径，不包含任何 secret；所有影响数据、鉴权、存储、迁移的差异必须消除或书面说明。已记录存储 provider、挂载、ETL 参数、restart policy、宿主机端口和隔离网络差异；需在进入数据恢复/功能验收前消除或经批准书面说明，详见 `docs/superpowers/evidence/2026-11-16-runtime-boundary.md`。

### 阶段 3：隔离恢复与关键数据验证

- [x] 在独立 PostgreSQL 测试实例恢复 `_backups/sakurafilter-prod-pre049-20261114.dump`，核对 `__sakura_migrations`、关键 catalog 表行数、MR.1 映射和图片表行数，并与当前生产只读基线比较。恢复成功，关键表行数相符；新目录 MR.1 mapping 为 0，但旧 `public.products.mr_1` 有 48,733 非空值，详见 `docs/superpowers/evidence/2026-11-16-backup-restore-validation.md`。
- [x] 记录恢复时间、恢复日志、校验 SQL 与结果；隔离恢复耗时 264.8 秒，详情见 `docs/superpowers/evidence/2026-11-16-backup-restore-validation.md`。
- [ ] 解除 MR.1 契约阻塞：先在候选代码和隔离恢复副本验证 `public.products.mr_1` 不再承载 OEM NO 1、公开搜索/详情/索引继续以 OEM NO 1 为锚点，且 MR.1 保持 NULL；通过后再审查生产迁移。未经验证不得直接清空生产字段。
- [ ] 使用隔离 R2 测试 bucket/前缀及生产等价 API 配置，测试对象 HEAD/GET 与一张专用探针的 PUT/GET/DELETE；探针只能在隔离前缀，验证后检查确已删除。
- [ ] 使用无破坏迁移配置启动候选 API；确认不会自动运行历史迁移，不执行全量索引重建。
- [ ] 对恢复副本运行搜索、详情、图片代理、批量查询、管理员只读产品列表和关键字典查询；保留脱敏请求/响应证据。

### 阶段 4：应用回归与候选功能验收

- [ ] 对最终冻结的候选镜像运行后端 build/test、前端 type-check/lint/unit/contract/build 和 Playwright 公共页面/管理员只读矩阵。
- [ ] 浏览器验收覆盖登录一次并复用 JWT、搜索分隔符归一、批量匹配/未匹配、详情返回上下文、产品管理字段/联想/尺寸筛选、字典启停、分页、图片错误态、窄屏与浏览器控制台错误。
- [ ] 使用真实隔离恢复副本验收，不以 mock fixture 结果替代数据库真实数据；写操作只允许对隔离副本执行并在测试后确认清理。
- [ ] 复核 API readiness、Web health、数据库可查询、Meili 查询、R2 专用探针完成和清理；失败项修复后只重跑受影响测试及其回归集。

### 阶段 5：漏洞风险判定与缓解

- [ ] 对目标候选与生产实际使用的镜像扫描 Critical/High 明细，按唯一 CVE 去重，并记录漏洞包、所在二进制/文件、修复版本、状态和镜像 digest。
- [ ] 对 API/Web/PostgreSQL/Meili 可修复漏洞优先更新受支持补丁版本，隔离回归并固定 digest；数据库只做版本兼容评估，不跨主版本盲升。
- [ ] MinIO 若不是当前生产主存储，不纳入应用数据主链路但保持网络隔离并安排旧对象迁移/退役；若继续运行，必须判定无修复 MinIO 二进制 CVE 的可达性和业务影响，未获缓解审查前不得扩大暴露面。2026-11-18 运行态确认 provider 为 R2、OIDC/LDAP 均关闭、MinIO 无宿主机端口；但旧媒体 Nginx 代理、后台测试入口及 3 个 bucket 对象仍依赖 MinIO。所谓 `candidate-minio-secfix` 与当前 MinIO 完全同 digest，并非修复候选；详见 `docs/superpowers/evidence/2026-11-18-minio-security-mitigation.md`。
- [ ] Prometheus Docker 客户端 CVE 结合实际未启用 Docker 服务发现的配置、端口范围及漏洞攻击前提评估；Grafana 无修复项结合管理端口访问控制评估。不可达且有网络缓解的风险可作为有期限接受项，不能简单忽略。
- [ ] 不以 CVE 总数清零为条件；但任何实际可达且无修复/无有效缓解的 Critical/High，或运行时依赖确认可利用且无修复的漏洞，保持 NO-GO。

### 阶段 6：备份恢复、回滚和发布准备

- [ ] 在隔离环境演练上一版 API/Web 镜像回退，记录 digest、命令、启动耗时、health/readiness 和功能验证结果。
- [ ] 明确数据库 schema 是否向后兼容；若迁移不可逆，要求恢复演练结果、RPO/RTO 界限和负责人确认后方可进入窗口。
- [ ] 明确 R2 变更策略：应用回退不得删除/覆盖既有对象；如果图片 schema/对象 key 变化，必须有兼容读取与回退方法。
- [ ] 生成发布单：变更镜像 digest、Compose 差异、备份标识、操作步骤、只读验收命令、监控指标、回滚阈值、值守联系人和窗口。
- [ ] 负责人确认发布窗口、停止发布条件和回滚授权；未确认前只完成候选准备，不执行正式部署。

### 阶段 7：受控发布与上线后观察

- [ ] 窗口开始后再次检查当前生产镜像 digest、容器健康、数据库连接、磁盘空间、备份文件可读性和 R2 状态；若与发布单基线不一致则取消窗口。
- [ ] 发布 API/Web 时按预先验证的顺序逐项替换；不启动历史 db-init/db-migrate，不重建生产数据库卷，不执行索引清空。
- [ ] 运行 readiness、公开搜索、详情页、登录后的后台只读列表与字典、R2 图片 GET（若有可用样本），并检查日志/错误率/延迟。
- [ ] 任一核心接口连续失败、数据校验不一致、图片访问失败、错误率超过预先登记阈值或 readiness 不健康，即按发布单回滚并保留证据。
- [ ] 观察期结束后记录版本/digest、验收结果、已接受风险和后续期限；继续保留前一版镜像及发布前数据库恢复点至回滚窗口关闭。

## 完成定义

- 所有 GO 门槛均有可复核证据，剩余风险均有明确缓解、责任人和复查期限；当前生产 `.env.prod` 是运行中服务的活动配置源，本轮诊断输出曾暴露展开的生产凭据，凭据轮换及逐服务生效验证尚未完成，故为额外硬阻塞。
- 最终候选镜像不可变并通过隔离恢复数据上的 API、UI、存储和回归验收。
- 回滚演练和发布单完整；生产窗口内的验收通过，或按既定条件完成回滚。
- 只有在以上条件满足后才标记生产上线完成；否则输出明确的 NO-GO 项及其唯一解除条件，不再添加与真实生产路径无关的泛化测试。

### 2026-11-17 干净 revision 候选复建结果

- [x] 核对旧候选相对当前 HEAD 的差异：`665d8c4` 到 `59436475a081` 有 9 个运行时源码/镜像构建文件差异，故从干净 Git archive 复建，不把旧候选测试结果沿用到新 HEAD。
- [x] 从干净提交 `59436475a081636b8fb58b9a4bc3853547526f9d` 构建 API/Web 候选并注入 OCI revision。API digest `sha256:51fa7174602d15ae1d1b347721580121789570bef07deb37b7700b81792e4eee`，Web digest `sha256:2dc2e3dff6b796762ef1d9fee2b9c69024de3fbf7f39b8345dc4c2e7bb6b1e8b`。新候选仅 loopback 发布端口，健康检查通过；旧候选 tag 未覆盖。
- [x] 新候选运行浏览器验收：真实搜索/详情/对比 6/6、公开搜索/批量/高级筛选组 14/14、管理员单次 JWT 只读矩阵 5/5。前端 type-check、lint、build 通过；unit/contract 293/293。后端非集成测试 721/721，容器 Release publish 成功。完整测试命令由 `PG_TEST_CONNECTION_STRING` 安全护栏阻止，未执行数据库集成测试；细节见 `docs/superpowers/evidence/2026-11-17-candidate-browser-and-web-scan.md`。
- [x] 用仍有效的 Trivy DB v2 扫描新 digest：API OS/.NET 0 项，Web OS 0 项。报告 JSON 为 `trivy-api-candidate-59436475a081-20261117.json` 与 `trivy-web-candidate-59436475a081-20261117.json`。结论限定于这两个 digest、Trivy 0.76.2 和记录的 DB 时间。
- [x] 复核 MinIO 消费关系：生产 Nginx `/media/` 仍将图片请求代理到 `minio:9000`，管理存储连通性检查也使用 MinIO SDK；不能将 MinIO 标记为已无消费者或退役。
- [ ] 尚未关闭生产 NO-GO：独立 R2 测试前缀/专用凭据与图片样本缺失；Grafana/Prometheus 仍为全接口端口映射且外部非管理网络可达性未实测；上一版应用回滚演练、发布值守人/时间窗/阈值待确认。旧临时候选 API 曾以 `0.0.0.0:55160` 发布，现已停止且保留容器；新 HEAD 候选为 loopback-only。
- [ ] 管理员写操作仅计划在隔离副本执行；生产变更、限制防火墙、R2 写探针均未做。本轮不部署、不提交、不清理用户改动。
- [ ] 旧生产镜像回滚演练未通过：旧 API/Web 可启动且 readiness 通过，但旧 API 在恢复数据 `SH 56212`（MR.1 空）上的聚合搜索返回 0，新候选返回 1。代码差异显示旧 API 曾跳过 MR.1 空的精确补位记录；生产 Meili 的隔离快照缺失，无法确认该风险在正式索引是否同样表现。必须证明旧 API+当前数据/索引兼容，或演练配套数据库与搜索快照恢复；不得通过回填 MR.1 绕过客户约束。

### 2026-11-17 候选浏览器与新鲜漏洞库复验

- [x] 按生产 `docker/Dockerfile.web` 从当前源码构建独立候选 Web，并在专用候选网络使用一次性证书启动；临时 MinIO 仅承担 Nginx upstream 名称解析，没有数据挂载/宿主端口。候选 Web 静态资源与 `/health/live` API 代理均为 200。
- [x] 调整真实搜索/详情/对比 E2E 的固定数据假设：默认 OEM 从旧演示词 `filter` 改为恢复副本已验证存在的 `SH56212`，支持 `E2E_SEARCH_TERM` 覆盖。首次旧词失败后，`SH56212` 全链 6/6；`SH-56212` 分隔符全链 6/6。
- [x] 公开搜索、批量粘贴/快捷表单和高级筛选浏览器组 14/14；真实管理员单次登录/复用 JWT 的后台模块只读矩阵 5/5。具体范围与 mock/真实数据边界见 `docs/superpowers/evidence/2026-11-17-candidate-browser-and-web-scan.md`。
- [x] 使用 Trivy 0.76.2 独立缓存经 GHCR 刷新到未过期数据库（UpdatedAt `2026-11-16T18:50:18Z`），候选 API OS/.NET 运行时清单与候选 Web OS 包均为 0 项；JSON 见 `trivy-api-candidate-20261117-fresh.json`、`trivy-web-candidate-20261117-fresh.json`。
- [x] 初版候选没有 `org.opencontainers.image.revision` label，且工作区源码 dirty；已另从干净提交 `59436475a081636b8fb58b9a4bc3853547526f9d` 重建带 revision label 的 API/Web 候选并完成受影响回归与扫描，具体 digest 见下方 2026-11-17 干净 revision 候选复建结果。旧候选 tag 保留未覆盖。
- [ ] R2 独立 bucket/prefix/专用凭据尚不可用；不得将生产密钥或正式对象用于候选写探针。候选目前使用 MinIO，不能据其结果关闭生产存储链路验收。
- [ ] 阶段 2 的 3100/9090 非管理网络暴露确认和 Compose 差异闭合尚未完成；MinIO 已确认仍有 `/media/` 代理及后台连通性检查消费者。阶段 6 的回滚演练、发布负责人/窗口/阈值确认未完成。生产继续 **NO-GO**，本轮未部署、未提交、未改生产容器/数据。

### 2026-11-17 后端集成测试补齐

- [x] 使用新建的 loopback-only PostgreSQL 16 临时实例，依次应用 EF migrations 与 `backend/migrations/*.sql`，验证完整后端 `SakuraFilter.Api.Tests` **814/814 通过**，其中 PG 集成组 **94/94 通过**。临时库关闭 fsync 仅为加速可销毁测试实例，不可用于持久化或生产数据；完整过程与原因见 `docs/superpowers/evidence/2026-11-17-candidate-browser-and-web-scan.md`。
- [x] 当前工作区前端 type-check、lint、unit/contract、production build 全部通过；输出有 Element Plus 测试挂载警告但无失败。
- [x] CodeGraph CLI `codegraph index` 执行成功，产生新 snapshot `8552bfa20219bb6661db1c18452f147f`；索引工具报告 756 个文件、无变化文件需要重解析。
- [ ] 生产继续 **NO-GO**：R2 隔离存储探针未完成；3100/9090 Docker 端口虽处于启用且默认入站 Block 的 Windows 防火墙 profile 下，仍映射所有接口，缺少外部受控探测；旧版应用与当前 DB/Meili 的回滚兼容及发布负责人/时间窗/阈值仍未确认。没有部署或修改生产资源。

### 2026-11-17 正式基础设施镜像漏洞复核

- [x] 使用 Trivy 0.76.2 和仍有效的 DB v2 按运行容器实际 image ID 扫描正式 PostgreSQL、Meilisearch、Grafana、Prometheus、MinIO；另对冻结 API/Web 候选复扫，两者仍为 0 项。摘要、去重统计、DB 时间和完整 JSON 路径见 `docs/superpowers/evidence/2026-11-17-production-image-vulnerability-review.md`。
- [ ] 正式服务镜像包含可操作的 Critical/High 项；Grafana 11.2.0 存在 CVE-2024-9264，MinIO 核心 CVE-2026-33322/CVE-2026-33419 在本轮 DB 中无固定版本。其余 Go/OpenSSL 告警仍需按二进制、架构和攻击前提逐项评估，不用扫描总数直接判定可利用。
- [x] 对 Grafana 升级路径做隔离验证：代理提供的 13.3.1 digest `sha256:0615ec4fbd4072004b7d86b46ded63013a74b7d6eb1119273dd89e8fa25c13cf`，在 Trivy 0.76.2 / 有效 DB v2 下旧 CVE-2024-9264 与 Grafana 主程序 Critical/High 均清零；11.2.0 初始化的临时数据卷升级到 13.3.1 后 readiness 和 Prometheus datasource 保持正常。完整结果见 `docs/superpowers/evidence/2026-11-17-grafana-candidate-upgrade.md`。
- [ ] Grafana 13.3.1 仍有 7 个唯一 High CVE，全部位于内置插件 Go 二进制，且当前配置的 Prometheus datasource 在其中；因此版本迁移测试通过不代表安全门槛关闭。镜像代理无法解析 13.3.2/13.4.0，Docker Hub tag API 超时，未猜测可修复版本。需取得包含修复 Prometheus 插件的受支持镜像，或完成有证据的攻击面缓解评审，再验证完整 dashboard/alert/plugin/生产数据兼容。
- [ ] MinIO 有实际消费者，不得未经替代验证直接退役；其核心 CVE-2026-33322/CVE-2026-33419 在当前 DB 无固定版本，仍需上游修复或经审查的隔离/迁移方案。
- [ ] 以上风险与 R2 隔离探针、3100/9090 外部边界、旧版数据/索引回滚兼容、发布窗口及授权一起关闭前，生产维持 **NO-GO**；本轮没有更改生产容器、镜像、网络或数据。

### 2026-11-18 Prometheus 候选评估

- [x] 使用有效 Trivy DB v2（UpdatedAt `2026-11-17T13:00:16Z`）重新扫描正式容器确切 digest：Prometheus 2.55.0 有 2 个 Critical、55 个 High（按唯一 CVE 统计）。此前的过期 DB 输出未用于本结论。
- [x] 从可用镜像代理获取 Prometheus 3.16.0 候选并核对二进制版本；同 DB 下为 0 Critical、1 High。唯一 High `CVE-2026-78661` 位于 `prometheus` 与 `promtool` 的 `golang.org/x/net v0.61.0`，修复版本为 0.62.0。JSON 报告及镜像 digest 见 `docs/superpowers/evidence/2026-11-18-prometheus-candidate-upgrade.md`。
- [x] 生产配置由候选 `promtool check config` 校验成功；隔离容器在 `--network none`、无宿主端口、无持久化数据卷条件下启动完成并通过容器内 `/-/ready`。临时容器已清理。
- [ ] 3.16.0 仍有主程序 High 漏洞；代理无法解析 3.16.1/3.17.0，未更新 Compose。需获取包含 Go 修复的受支持版本并重扫，再做生产 TSDB 的隔离副本兼容性和 Grafana 查询回归。
- [ ] 正式 Prometheus 9090 仍映射所有接口，外部边界未闭合。其余生产阻塞项不变：Grafana 内置插件 High、MinIO 未修复 Critical、无独立 R2 凭据、旧版回滚与搜索索引兼容、发布窗口/责任人未确认。生产继续 **NO-GO**，未更改任何正式服务或数据。

### 2026-11-18 Meilisearch 候选评估

- [x] 修正 Trivy 缓存基线后，使用有效 DB v2（UpdatedAt `2026-11-17T13:00:16Z`）重扫正式 1.12、候选 1.16 与 1.57.0。唯一 CVE 统计分别为 1 Critical/11 High、1 Critical/9 High、0 Critical/0 High；旧镜像 Alpine 3.20 已停止维护。报告见 `docs/superpowers/evidence/2026-11-18-meilisearch-candidate-upgrade.md`。
- [x] 核对官方 GitHub release：`v1.57.0` 于 `2026-11-16T09:22:49Z` 发布；隔离候选容器运行 `meilisearch 1.57.0`，健康检查通过。
- [x] 隔离 API smoke 覆盖索引创建、索引设置、合成文档写入、带 filter 搜索和临时索引删除；所有异步 task 成功。候选容器为 `--network none`、无端口和卷，验证后已删除。
- [x] 当前工作区 Meili 文档契约、显示号、清洗和旧聚合兼容单元测试 21/21 通过；该单测组另不替代下述真实 provider 验证。
- [x] 在隔离恢复库的独立克隆上运行候选 API/真实 `MeiliSearchProvider` 对 Meili 1.57.0 全量重建：48,733/48,733 产品建档，API errors=0、Meili failed/canceled task=0、readiness healthy。关键真实样本 ID 41700（OEM NO 1=`SH 56212`、MR.1 NULL）经空格/连字符/无分隔符三种检索均准确命中；完整证据见 `docs/superpowers/evidence/2026-11-18-meilisearch-candidate-upgrade.md`。
- [ ] 全量重建本机候选耗时约 52 分钟；生产发布计划需决定预建索引/双写切换策略并为重建和回滚留出足够窗口，不能把索引重建当成瞬时操作。
- [ ] 尚未做正式 Meili 1.12 到 1.57 的同数据相关性/性能基准、生产索引快照兼容恢复或旧版回滚索引演练；全量重建通过不代表旧索引可直接迁移，也不证明生产切换可回滚。
- [ ] Trivy 未发现 1.57.0 语言依赖清单，因此 0/0 只代表扫描覆盖内的结果；上线前仍需审查上游安全公告/二进制依赖覆盖，并固定不可变 digest。
- [ ] 未更新生产 Compose 或现网 Meili；上述未关闭事项及其他生产门槛仍在，生产继续 **NO-GO**。

### 2026-11-18 监控端口候选绑定收紧

- [x] 只读复核 Windows 防火墙发现 Docker Desktop Backend 在 Public profile 有 TCP/UDP 任意端口入站允许规则；生产样式容器的 Grafana 3100 与 Prometheus 9090 原先均绑定所有宿主机接口。详细证据见 `docs/superpowers/evidence/2026-11-18-windows-docker-firewall-boundary.md`。
- [x] 将期望部署配置中的 Grafana 3100、Prometheus 9090 限定为 `127.0.0.1`，Compose 渲染结果确认准确；未改防火墙规则，未重启/重建现有容器。
- [ ] 运行中的服务仍是旧全接口绑定，须在获批窗口应用配置并验证本机访问；本地静态校验不等于运行态边界验收。
- [ ] R2 独立凭据/探针、旧 API 与新数据/索引的回滚兼容、基础设施镜像残余安全风险、发布负责人/窗口/停止阈值均未关闭。生产继续 **NO-GO**。

### 2026-11-18 基础设施风险复扫与 MinIO 公开代理收窄

- [x] 用仍有效的 Trivy DB v2 对候选 Grafana/Prometheus 和正式 MinIO 的精确 digest 复扫；Grafana 13.3.1 为 0 Critical/7 High，Prometheus 3.16.0 为 0 Critical/1 High，MinIO 当前 digest 为 7 Critical/72 High。JSON 与适用性说明见 `docs/superpowers/evidence/2026-11-18-minio-security-mitigation.md`。
- [x] 只读查询上游正式发布：Grafana 最新 v13.3.1、Prometheus v3.16.0、MinIO 公共仓库最新 release 为 2025-10-15。Trivy 描述中的 MinIO 2026-03-17 修复版本在公开 GitHub tag/release 查询不到，且部分 CVE 指向 AIStor；适用性/供应商固定镜像仍需证据，不能把它当作已修复或误报。
- [x] 收窄候选 Nginx 公开媒体代理至指定 bucket 的 GET/HEAD，其他 `/media/` 路径拒绝；使用当前 Web 容器对只读挂载配置执行 `nginx -t` 成功。
- [ ] Web Nginx 未 reload，当前运行态仍旧配置；监控容器也尚未应用 loopback 绑定。2026-11-18 确认 MinIO OIDC/LDAP 均关闭、当前 API provider 为 R2、MinIO 无宿主机端口；旧媒体兼容代理/后台测试入口及 3 个对象仍存在，核心 CVE 的适用性或有效缓解尚未闭环。`candidate-minio-secfix` 与当前 MinIO 完全同 digest。另有生产 `.env.prod` 活动凭据曾进入诊断输出，须先经批准轮换并逐服务验证生效。R2 隔离探针、旧版数据/搜索索引回滚、发布窗口与责任人未关闭。生产继续 **NO-GO**。

### 2026-11-21 本机候选 R2 边界复核

- [x] 只读检查发现当前 `sakura-api` 容器实际运行候选镜像 `candidate-r2-public-20261121-5943647-v2`，由 `docker-compose.prod.yml` 和 `.env.prod` 创建，接入 `sakura-prod_sakura-net`，并提供 `api` 网络别名。现有 Nginx 配置将 `/api/` 转发到 `api:8080`，本机 `https://localhost/health/ready` 返回 200；因此该候选不是独立隔离网络中的临时 API，而是生产配置栈当前使用的 API。容器未直接发布宿主机端口，本轮未停止或重启它。
- [x] 脱敏检查确认 API 数据库主机为 `postgres`、数据库为 `sakurafilter`；同网 `sakura-postgres` 提供 `postgres` 别名且其默认库同名。`public.product_images` 与 `catalog.oem_product_images` 当前均为 0 行。
- [x] 候选实际配置 R2 桶 `sakurafilter-images-prod`，R2 凭据已配置但未读取/输出；`R2__Endpoint` 与 `R2__PublicEndpoint` 未设置，使用默认 endpoint 行为。故此前上传/删除探针不能记为“独立测试库 + 独立测试桶”验证，应按正式配置桶上的短暂写入处理；此前记录的探针删除后 404 仍需与实际对象 key 对应复核，禁止为补证再次向正式桶写入。
- [x] 对当前运行 API 镜像执行 Trivy 0.76.2 漏洞扫描；DB v2 更新于 2026-11-21。报告元数据 `Metadata.ImageID` 与容器/本地镜像 ID 一致：`sha256:fc08f3e63c5869a101d0819cce16480e2f5a76c638eae2d0ce1ff56c359257a5`。Ubuntu 24.04 有 48 项（6 Low、42 Medium、0 High/Critical），.NET 依赖清单 0 项；13 项有修复版本，35 项当前无固定版本。JSON 见 `docs/superpowers/evidence/trivy-api-running-candidate-r2-public-20261121.json`。该 tag 对应镜像缺少 `org.opencontainers.image.revision`，故仍不能证明源码 revision 与 tag 后缀一致，也不能当作冻结候选。
- [x] 从干净 Git archive `59436475a081636b8fb58b9a4bc3853547526f9d` 构建独立镜像 `sakurafilter-api:candidate-clean-59436475a081-20261121`，未连接网络/数据库、未运行容器、未替换当前服务。revision 标签精确匹配该提交，镜像 ID `sha256:5cf0e88a33ab08fa67e682f244cd4e8accf11a912d3fac07b89e1b010aa5a376`。Trivy 0.76.2 / 2026-11-21 DB 结果同样为 48 项 Ubuntu 漏洞（6 Low、42 Medium、0 High/Critical），.NET 依赖清单 0 项，13 项有修复版本、35 项无固定版本；报告 `docs/superpowers/evidence/trivy-api-candidate-clean-59436475a081-20261121.json`。这只是干净 HEAD 基线，不含当前未提交改动，不能视为最终候选或用于部署。
- [x] `docker compose -f docker-compose.prod.yml --env-file .env.prod config --quiet` 脱敏静态解析通过（exit 0）；仅提示 Compose `version` 属性已过时。本检查没有渲染或输出 secret，也没有应用配置。
- [x] 通过当前登录的 Cloudflare 控制台只读确认桶 `sakurafilter-images-prod` 显示“已对此存储桶禁用公共开发 URL”；没有提交其他设置。
- [ ] 复测旧 `r2.dev` 样本 URL 的 HTTP 访问。仓库和证据目录未保存该 URL，本轮没有新建对象或猜测地址；取得准确旧 URL 后再做只读 GET 验证。
- [ ] 重新取得独立测试桶/前缀及专用凭据后，才能把 R2 写入、读回和删除列为隔离验收；在此之前不再执行对象写操作。上一轮“隔离 R2 测试已完成”的描述由本节运行态证据更正。
- [ ] 生产继续 **NO-GO**；本轮仅做只读核查和本计划记录，没有更改容器、数据库、对象、Cloudflare 设置或凭据。

### 2026-11-21 PostgreSQL 搜索集成回归

- [x] 不复用任何现存数据库容器；新建只绑定 `127.0.0.1` 临时端口的 PostgreSQL 16 容器与空库 `sakurafilter_int_tests`，按 CI 顺序应用 EF migrations 与 `backend/migrations/*.sql`。
- [x] 目标回归 `LoadOemExactBoostHitsAsync_UsesIndexableUnionForOem3AndOem2` 通过；随后完整 `PostgresSearchProviderIntegrationTests` 测试类通过 34/34、失败 0、跳过 0（约 5 分 44 秒）。
- [x] 临时测试容器已删除；未连接或清理任何既有 PostgreSQL 容器/数据，未触碰正式 R2 对象。生产 API 未重启，`https://localhost/health/ready` 复核为 HTTP 200。
- [ ] 此结果仅关闭本机 PostgreSQL 搜索 provider 集成测试缺口，不代表全后端、浏览器、对象存储或生产发布验收完成；生产继续 **NO-GO**，其他未关闭门槛见上文。

### 2026-11-22 自动化回归与管理员浏览器矩阵

- [x] API 非 Integration 测试：722/722 通过；PostgreSQL 搜索集成测试类：34/34 通过；两者均无失败/跳过。
- [x] 前端 `type-check`、`build`、`lint` 均通过；Vite 仅有第三方 PURE 注释和动态/静态导入提示。Vitest 单元/契约：28 个文件、293/293 通过。
- [x] 在已核实隔离的 `sakurafilter-e2e` Compose 栈上执行 `admin-module-regression.spec.ts`：5/5 通过、单次登录复用 JWT，覆盖产品/目录、8 个字典与排序、运维/ETL/告警/用户、筛选交互、MR.1 空值展示。
- [x] 另一套 `sakurafilter-browser-e2e` 隔离栈因 `users` 表为空，登录返回 401；停止后续尝试，没有对该栈执行 CRUD/修复。此为测试环境种子缺失，不计作产品功能失败；完整页面矩阵由已种子化的 `sakurafilter-e2e` 栈通过。
- [ ] 自动化回归通过不等同于生产 GO。仍需处理 Cloudflare R2 准确公开 URL 只读验证及独立桶/前缀凭据；监控端口运行态收紧；Grafana/Prometheus/MinIO 漏洞评估与缓解；旧版 API+DB+Meili 回滚兼容；生产凭据轮换与生效验证；发布责任人、维护窗口、停止阈值及回滚授权。上述需要明确隔离资源或批准窗口，未擅自操作。

### 2026-11-22 监控镜像风险与端口运行态复核

- [x] Trivy 0.76.2 漏洞 DB v2（UpdatedAt `2026-11-22T01:10:48Z`，本机时区 09:10，扫描时仍有效）按运行容器对应的精确 ImageID 扫描；Grafana 11.2.0 唯一 CVE 215（7 Critical/79 High/102 Medium/25 Low/2 Unknown），Prometheus 2.55.0 唯一 CVE 128（2 Critical/55 High/62 Medium/7 Low/2 Unknown），MinIO 唯一 CVE 184（7 Critical/72 High/86 Medium/17 Low/2 Unknown）。JSON 报告：`trivy-grafana-11.2.0-20261122.json`、`trivy-prometheus-2.55.0-20261122.json`、`trivy-minio-current-20261122.json`。
- [x] 对本机已有候选精确镜像 ID 复扫：Grafana 13.3.1 为 27 唯一 CVE（0 Critical/7 High/18 Medium/1 Low/1 Unknown）；Prometheus 3.16.0 为 4 唯一 CVE（0 Critical/1 High/2 Medium/0 Low/1 Unknown）。二者的 High 项尚未清零，当前候选不能直接称为安全 GO。报告：`trivy-grafana-13.3.1-candidate-20261122.json`、`trivy-prometheus-3.16.0-candidate-20261122.json`。
- [x] 生产 Compose 静态解析显示 Grafana `127.0.0.1:3100`、Prometheus `127.0.0.1:9090`；运行容器实际仍分别是 `0.0.0.0:3100` 和 `0.0.0.0:9090`。期望配置尚未应用。未重启容器、未改 Windows 防火墙；需维护窗口完成替换，并进行授权的外部边界探测。
- [ ] Grafana/Prometheus 候选仍有 High，MinIO 当前运行镜像仍有 Critical/High；应取得修复版本或完成针对实际启用组件的可审计缓解评审，验证监控 dashboard、alert、datasource 及数据兼容后再进入维护窗口。生产继续 **NO-GO**。

### 2026-11-22 浏览器公开流程与旧 SEO 栈差异定位

- [x] 隔离 `sakurafilter-e2e` Chromium 首轮公开流程矩阵曾运行 87 项，85 通过、2 项旧 URL 跳转失败。后续用 Playwright `--list` 复核当前 4 个目标 spec 实际定义 85 项；首轮“87”是摘要计数错误，现以测试运行器实际报告为准。
- [x] 更正此前“旧镜像”根因归因：E2E 栈前后端容器确实较旧且无 revision label，但这不足以解释失败。根因是隔离 E2E 数据库 `sakurafilter_int_tests` 中 `public.products` 与 `catalog.oem_products` 均为空，而 `LegacyRedirect` 按契约对不存在/未发布 OEM 返回 404；测试却固定使用 `SH56212`。
- [x] 在确认后端容器连接 `sakurafilter_int_tests`、目标 OEM 原本不存在后，只在隔离库 `public.products` 插入带唯一 remark 的临时已发布产品 fixture。两条旧路径用例（`SH56212`、空格编码变体）单独通过 2/2；随后 4 个 spec 的完整矩阵通过 85/85。
- [x] 测试后按唯一 fixture remark 删除记录，并复核 fixture 行数为 0、目标 OEM 行数为 0；未创建 xref/image/对象，未触碰生产数据库或 R2。
- [ ] 为最终冻结候选镜像补齐源码 revision 并执行候选完整矩阵；本次测试针对当前运行的隔离 E2E 镜像和路由，不代表候选镜像冻结/扫描门槛已满足。生产继续 **NO-GO**。

### 2026-11-22 运行配置加载状态复核

- [x] 脱敏渲染生产 Compose 配置，确认 Grafana/Prometheus 期望映射为 `127.0.0.1:3100` / `127.0.0.1:9090`；Docker inspect 显示运行容器实际 `HostIp` 为空，即全接口发布。Windows 防火墙 Domain/Private/Public 均启用且策略为 `BlockInbound,AllowOutbound`，但没有外部受控探测，故仅记录为缓解因素，不作为公网不可达的证明。
- [x] 生产 Web 将宿主 `docker/nginx.conf` 只读 bind mount 到 `/etc/nginx/conf.d/sakurafilter.conf`。文件修改时间为 2026-11-18 10:59，容器于 2026-10-27 启动，Nginx master 运行约 25 天、worker 约 9 天；配置文件修改晚于当前 worker 启动。`nginx -t` 成功只验证磁盘配置语法，不代表现存 worker 已 reload。未 reload/restart；媒体代理限制和运行态配置仍属未闭合。
- [x] 当前运行 `sakura-api` 与 `sakura-web` 均无 `org.opencontainers.image.revision` OCI label；本机有 revision 冻结的 2026-11-17 API/Web 基线镜像，但不能代表包含工作区未提交改动的最终候选。监控升级候选 tag 当前不在本机镜像列表，既有 2026-11-22 Trivy 结果只能作为已记录检查点，需在获取镜像/新鲜 DB 后重验。
- [ ] 以上生产运行态变更需在获批发布窗口应用并验证；本轮未 reload/restart/替换任何生产容器、未更改 Windows 防火墙/DB/R2。

### 2026-11-22 当前差异验证与提交审查

- [x] 对新 Meilisearch SQL 回归使用本轮新建的 PostgreSQL 16 临时空库，绑定 `127.0.0.1` 随机端口；按 EF migrations 与 SQL migrations 顺序初始化。首次真实执行发现 PG 集成测试基类没有复现 API 启动时的 `Npgsql.EnableLegacyTimestampBehavior` 设置，导致共享时间戳种子失败；将兼容开关移到基类静态初始化后，目标 SQL 回归 1/1、完整 `PostgresSearchProviderIntegrationTests` 34/34 通过。
- [x] API 非 Integration 测试 722/722 通过；CLI Release 构建 0 warning/0 error。前端 type-check、lint、unit/contract、production build 均通过；测试挂载 Element Plus 组件时仍有 Vue resolve-component 警告。
- [x] 生产 Compose 使用 `docker compose -f docker-compose.prod.yml --env-file .env.prod config --quiet` 脱敏校验通过；输出只有 Compose `version` 字段过时提示。本项不表示运行容器已应用 loopback 端口或 Nginx 改动。
- [x] Chromium `real-search-compare.spec.ts` 在独立候选 Web/API 与 2026-11-16 隔离恢复数据库上 6/6 通过。另在旧 `sakurafilter-e2e` 栈复现无效失败：其 PG 初始为空而 Meili 返回旧索引中的 `SH 56212`/演示产品，点击将高亮 HTML 当 OEM 请求，故该栈不能用于本用例。两条临时 fixture 曾仅写入该专用 E2E DB，随后删除并确认计数为 0；Meili 索引未修改，未触碰正式库/R2。
- [ ] 已审查代码差异可形成一个受限提交；提交时仅包含 Meili SQL/PG 测试、Npgsql 测试基类兼容、R2 URL 配置与单测、容器/代理/Compose 加固、CLI JSON 补丁锁定、真实搜索 E2E 数据参数适配，以及本计划。未提交 `.env.prod` 备份或 `docs/superpowers/evidence/` 下旧有大体积扫描报告。生产继续 **NO-GO**，未部署/重启/改防火墙/写 R2。
