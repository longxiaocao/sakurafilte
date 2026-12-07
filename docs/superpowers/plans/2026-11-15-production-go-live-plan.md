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

- 当前正式栈 API 使用 R2，R2 S3 endpoint/bucket/凭据已注入；运行配置 `R2__PublicEndpoint` 为空时，`GetPublicUrl` 返回 null，图片响应回退到 `/api/public/images/{key}` API 代理，并非 bucket 默认公网 endpoint。因此 R2/CDN 直出和服务器图片流量卸载仍未验收；没有公网自定义域名时可继续其他上线任务，但此门槛保持阻塞。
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

### 2026-11-23 revision 1cac14f 候选扫描与隔离启动

- [x] 核验候选 `sakurafilter-api:candidate-1cac14f-20261123` 的 OCI revision 与当前提交完全一致：`1cac14f52a3baa598345ea8df7562332c37742e6`；image ID 与 RepoDigest 均为 `sha256:a446fb1e7148867b5feccdcd43b0712fb18ba305a86a41df2aa5f9ecf499b538`。
- [x] Trivy 0.76.2 使用 GHCR 成功更新 DB v2（`UpdatedAt=2026-11-22T12:38:44Z`，`NextUpdate=2026-11-23T12:38:44Z`）；默认 `mirror.gcr.io` 超时，因此扫描使用 GHCR 更新后的 DB。候选扫描共 48 项 Ubuntu 24.04 OS 结果：6 Low、42 Medium、0 High、0 Critical；13 项有修复版本，35 项当前无修复版本。API、ASP.NET Core 与 .NET Core 依赖清单均为 0 项。报告：`docs/superpowers/evidence/trivy-api-candidate-1cac14f-20261123.json`。该结论仅适用于报告中的 digest、Trivy 版本及 DB 时间；漏洞适用性与缓解仍按阶段 5 评估。
- [x] 在专用候选 Docker 网络上启动该 digest、临时 PostgreSQL 16 和 Meilisearch 1.12；仅临时 PG 使用本机 loopback 端口，API/Meili 无宿主机端口。临时空库应用 17 个 EF migration 与 39 个 SQL migration；API 生产模式保持 `Db:AutoMigrateOnStartup=false`，root filesystem 只读，并使用一次性测试认证值。`/health/live` 返回 `alive`；`/health/ready` HTTP 200，PostgreSQL、Meili、fallback、后台服务全部 healthy。所有本轮 smoke 容器和专用网络已清理。
- [ ] 本项只证明当前候选能在隔离依赖与空 schema 上启动并达到健康状态，不代表真实数据回归、R2 链路、候选浏览器矩阵或生产运行态安全边界通过。生产仍 **NO-GO**；独立 R2 验收、监控端口运行态收紧、基础设施漏洞审查、旧版 API+DB+Meili 回滚兼容、生产凭据轮换生效验证及发布窗口/责任人仍未关闭。

### 2026-11-23 API Ubuntu 可修复包升级候选

- [x] 在 API runtime 镜像构建步骤中，仅升级 Ubuntu 仓库提供的 `libc6`、`libc-bin`、`perl-base`；目标版本分别为 `2.39-0ubuntu8.12`、`2.39-0ubuntu8.12`、`5.38.2-3.2ubuntu0.7`。新镜像内通过 `dpkg-query` 复核，均达到此前 Trivy 报告列出的修复版本。
- [x] 构建未提交源码候选 `sakurafilter-api:candidate-1cac14f-osfix-dirty-20261123`，OCI revision 标记为 `1cac14f52a3baa598345ea8df7562332c37742e6-dirty`，明确包含未提交 Dockerfile 差异。digest 为 `sha256:98052c8c0080e492baa392e1006c60efe640e5354c2a2f2d3d3df2eeb39d4f16`；没有覆盖既有镜像 tag 或容器。
- [x] 用 Trivy 0.76.2 / DB v2（`UpdatedAt=2026-11-22T19:00:46Z`）按新镜像 digest 扫描：35 项 Ubuntu 24.04 发现，6 Low、29 Medium、0 High、0 Critical；其中没有当前 DB 标记为可修复版本的项目，三个已升级包未再出现在发现中。API 与 .NET 运行时依赖清单各 0 项。报告为 `docs/superpowers/evidence/trivy-api-candidate-1cac14f-osfix-dirty-20261123.json`。这只是当前 DB 和镜像 digest 的扫描结论，不代表全部漏洞均适用或风险已接受。
- [x] 在 `--internal` 临时 Docker 网络中启动该候选、临时 PostgreSQL 16 与 Meilisearch 1.12；API 容器只读根文件系统，测试认证值为临时值，无宿主机端口和持久卷。`/health/live` 与 `/health/ready` 均 HTTP 200，PG、Meili、fallback、后台服务均健康。清理后确认本轮临时容器和网络均为 0。
- [x] 运行 `git diff --check` 通过；CodeGraph 执行增量索引并纳入新扫描报告。CodeGraph 当前未索引 `docker/Dockerfile.api`，因此该 Dockerfile 变更仍以工作区源码和构建日志为依据。
- [ ] 此镜像是未提交的本地安全修复候选，不是可发布镜像。未运行生产容器、数据库、R2、正式 E2E 数据或浏览器矩阵；不得据此宣布上线 GO。其余生产门槛继续保持未关闭，生产 **NO-GO**。

### 2026-11-23 API OS 更新复核候选 r2

- [x] 只读核对发现 Ubuntu Noble 仓库还提供 `libsystemd0` 与 `libudev1` 的更新（`255.4-1ubuntu8.18` → `255.4-1ubuntu8.19`），将其纳入定向升级。最终候选内五个目标包均为仓库当前版本；构建日志显示 `0 not upgraded`。
- [x] 最终本地候选 tag 为 `sakurafilter-api:candidate-1cac14f-osfix-dirty-r2-20261123`，OCI revision 标记 `1cac14f52a3baa598345ea8df7562332c37742e6-dirty-r2`，digest `sha256:d7515653cf772a8c68083b4229f67d1c265fba329e7c8818f5470d538f94d0f1`。未覆盖 r1 tag、既有镜像或容器。
- [x] 同一 Trivy 0.76.2 / DB v2（`UpdatedAt=2026-11-22T19:00:46Z`）扫描仍为 35 项 Ubuntu 24.04 发现：6 Low、29 Medium、0 High、0 Critical；无一项含 fixed version。`libc6`、`libc-bin`、`perl-base` 发现已清零；`libsystemd0`、`libudev1` 各仍有 CVE-2026-121876（Medium）与 CVE-2026-40228（Low），尽管包已更新至 `.19`，所以不记录为风险已消除。最终报告：`docs/superpowers/evidence/trivy-api-candidate-1cac14f-osfix-dirty-r2-20261123.json`。
- [x] 最终候选再次在无外连内部 Docker 网络、临时 PG/Meili 和只读 API 根文件系统下启动：`/health/live`、`/health/ready` 均 HTTP 200，四项依赖/服务检查健康；测试后容器、网络均为 0。生产容器 `sakura-api` 仍指向原镜像 `candidate-r2-public-20261121-5943647-v2`，本轮没有替换或重启。
- [x] 对 CVE-2026-121876 与 CVE-2026-40228 核对 Ubuntu 官方公告（[121876](https://ubuntu.com/security/CVE-2026-121876)、[40228](https://ubuntu.com/security/CVE-2026-40228)）：Ubuntu 24.04 Noble 均标为“Vulnerable, fix deferred”，确认 `.19` 不是这两项 CVE 的修复版，Trivy 仍报并非版本映射过期的证据。最终容器只含 `libsystemd0`/`libudev1` `.19`；systemd、systemd-udev/journald 包及 `systemd-gpt-auto-generator`、`systemd-journald` 可执行文件、journald 配置均不存在。故这两条特定攻击路径在 API 容器内缺少执行组件；没有添加 Trivy ignore，也没有将宿主机风险标成已解决。
- [x] 其余 31 条包发现的第一轮 Ubuntu 状态与组件/调用路径适用性评估已完成；结论与边界见下方 2026-11-23 初审记录。此初审不代表风险豁免或上线批准。

### 2026-11-23 API 候选剩余 CVE 适用性初审

- [x] 将剩余 31 条 Trivy 包记录去重为 17 个唯一 CVE，并逐一读取 Ubuntu 24.04 Noble 状态：12 项标记 `Vulnerable`（包含 `fix deferred`），5 项 GnuTLS CVE 标记 `Not in`。漏洞触发条件、镜像可执行组件、API 源码调用路径及边界判断记录于 `docs/superpowers/evidence/2026-11-23-api-candidate-vulnerability-applicability.md`。
- [x] 对候选 digest 进行只读包清单/可执行文件检查，并搜索 API/Core/Infrastructure 对进程启动、tar 提取、Kerberos/GSSAPI、SASL、LDAP、RTMP 的直接调用：没有命中应用调用点；但 `dash`、`tar`、`mount`、`librtmp`、ICU、GSS/SASL/GnuTLS 相关包仍在候选镜像中，因此将“未找到直接可达路径”与“包级发现已消除”严格区分。
- [x] 补查动态依赖：curl 的链接依赖会加载 librtmp、GSSAPI/Kerberos、LDAP/SASL、GnuTLS；其唯一镜像内调用是固定 loopback HTTP 健康检查，因此记录为库存在/协议触发条件未观察到，而非库未加载。
- [x] 使用 Trivy 0.76.2 对同一候选 digest 复扫；当时可用 DB v2 `UpdatedAt=2026-11-22T19:00:46Z` 且尚未到 `NextUpdate=2026-11-23T19:00:46Z`。仍为 35 条 OS 发现、19 个唯一 CVE，API 与 .NET 依赖清单 0 项；报告 `docs/superpowers/evidence/trivy-api-candidate-1cac14f-osfix-dirty-r2-20261123-latestdb.json`。
- [x] 验证候选镜像 `apt-get -s autoremove` 结果为 0 个可移除包（基础包均为手动标记）；因此不按扫描清单直接删除运行时包。精简基础镜像是另一个需隔离构建和兼容验收的方案，当前未切换。
- [x] `cap-drop ALL` + 只读 rootfs 的进程映射探针已在全新内部隔离网络复测：17 个 EF migration、39 个 SQL migration 后，API 以 `uid=1000:1000`、`ReadonlyRootfs=true`、`CapDrop=ALL`、`no-new-privileges` 启动并就绪；PG、Meili、fallback、后台服务健康。进程映射确认 ICU 加载；未观察到 GnuTLS/GSSAPI/librtmp 映射。仅为空 schema 和 MinIO 占位配置下的加固启动证据，不代表生产或 R2 验收。临时 API/PG/Meili/网络均已清理；详见 `docs/superpowers/evidence/2026-11-23-api-candidate-vulnerability-applicability.md`。
- [x] 重新只读检查正式 `sakura-api`：仍运行旧镜像 `candidate-r2-public-20261121-5943647-v2`，`User=1000:1000`，`ReadonlyRoot=false`、`CapDrop` 为空。仅 inspect，未重启或修改；详见同一证据记录。
- [ ] 仍需评估这些包级残余风险是否应通过有支持的基础镜像更新、精简运行时包或容器权限收敛来处理；不得仅按 CVE 数量盲目删除包，也不得添加 ignore。正式容器的只读 rootfs/capability 收敛须另安排维护窗口并预先定义回滚。
- [ ] 最终候选仍为未提交源码构建；没有完成 R2 独立验收、真实数据/完整浏览器回归、旧版 API+DB+Meili 回滚演练、正式凭据轮换核验和发布窗口责任人确认。生产继续 **NO-GO**。

### 2026-11-23 当前运行镜像复扫

- [x] 使用仍在有效期的 Trivy DB v2（`UpdatedAt=2026-11-22T19:00:46Z`），按本机运行镜像 digest 重扫 API/Web/PostgreSQL/Meili/MinIO/Grafana/Prometheus 七个镜像；报告和按唯一 CVE 汇总结果见 `docs/superpowers/evidence/2026-11-23-running-image-vulnerability-rescan.md`。未拉取、重建、重启或替换容器。
- [ ] API 运行镜像本次没有 High/Critical，但并非当前 dirty OS 修复候选。Web、PostgreSQL、Meili、MinIO、Grafana、Prometheus 仍有 Trivy Critical/High；Web/Meili 还收到 Alpine 支持周期警告。需要针对报告中的唯一 CVE 完成二进制/可达性/修复版本审查；本项不是“扫描通过”。
- [ ] 扫描期间 Docker Hub registry 请求超时，Daocloud 对 Grafana `13.3.2` manifest 返回 `denied`。可信镜像源恢复前无法确认可用修复 tag；不得猜版本或替换运行镜像。

### 2026-11-23 Nginx-MinIO 图片代理运行态复测

- [x] 初始复测确认活跃 Nginx worker 仍连接旧 MinIO IP，导致只读 `/media/` 请求 502；修复动态 DNS upstream 后，经 `nginx -t` 和 graceful reload 生效，同一类随机不存在对象路径由 502 变为 MinIO 404。隔离容器回归覆盖 DNS 地址变化、GET/HEAD、写入拒绝、bucket 隔离及 URI 映射。见 `docs/superpowers/evidence/2026-11-23-nginx-minio-dns-fix-runtime.md`。
- [x] 当前 `sakura-web`、`sakura-minio` healthy；未重启容器，未对 MinIO/R2 上传或修改对象。该修复只关闭 Nginx→MinIO 旧 IP 故障，不代表 R2/CDN 或全站生产 GO。

### 2026-11-23 监控端口与 R2 出图边界复核

- [x] Prometheus `9090` 与 Grafana `3100` 原运行时绑定所有网卡；用生产 Compose 正确项目名 `sakura-prod` 且 `--no-deps --force-recreate` 仅重建两个监控服务，复用原 `sakura-prod` 数据卷后绑定均为 `127.0.0.1`。Prometheus `/-/healthy` 与 Grafana `/api/health` 均 200。
- [x] 旧 rollback Web healthcheck 的 `localhost` 因容器 IPv6 解析误报 unhealthy；容器内 IPv4 `/health`、宿主机 `/health` 和 `/health/ready` 均 200。生产 Compose 已使用 `127.0.0.1`，当前 release Web healthy；旧 rollback 容器保留不动。
- [ ] R2/CDN 直出继续阻塞：当前运行 API `Storage__Provider=r2`，`R2__PublicEndpoint` 为空时应用回退 `/api/public/images/{key}`；生产 Compose 同样没有公开 endpoint。数据库 `public.product_images` 与 `catalog.oem_product_images` 当前均 0 行，缺少真实 fixture。缺公网域名时可继续其余验收，但不能证明浏览器直连 R2 或图片流量卸载。
- [ ] 不对正式 bucket 做上传/删除探针。R2 端到端验收需要自定义公开域名、独立测试 bucket/凭据和 fixture；当前只读随机缺失对象 API 返回 404，因 API 会将存储异常也映射 404，不能证明 R2 可读。

### 2026-11-23 旧 API 对隔离新 schema 的只读回滚兼容演练

- [x] 只读核对旧回滚 API 使用独立 `sakurafilter_candidate_20261117` 数据库、专用 PostgreSQL 卷、审计栈 Meilisearch 和 MinIO；API 自动迁移关闭。未访问未知来源的 `release` 数据卷。
- [x] 比较生产与隔离 schema：EF migration 均为 17；隔离 SQL migration 为 41（最新 051），比生产 39（最新 049）多两条。所有数据库清点在只读事务中完成。
- [x] 旧 API readiness、公开产品详情 GET 通过；从隔离库抽取的已发布 OEM 样本经旧 API 批量查询命中。演练未执行写入、迁移或索引重建。详见 `docs/superpowers/evidence/2026-11-23-rollback-api-schema-meili-readonly.md`。
- [x] 另将 `_backups/sakurafilter-prod-pre049-20261114.dump` 恢复到新建、无外网专用卷；恢复后核实 17 EF/38 SQL migrations（最新 048）、48,733 products、529,491 cross-references。旧 API 镜像 `1.0.60-a73d0a6` 在 `Db__AutoMigrateOnStartup=false` 下对该恢复副本启动 healthy；已发布 OEM 单项批量查询 1/1 命中、`SH56212` 详情 HTTP 200。Meili 是空索引，所以不证明索引内容回滚一致性。详细证据见 `docs/superpowers/evidence/2026-11-23-rollback-api-schema-meili-readonly.md`。
- [x] 已清理本轮临时 API/Meili/PG 容器、专用恢复卷与 internal 网络并确认无残留；生产及原隔离环境未修改。
- [x] 在新隔离恢复副本应用原始 migration 049 后，以旧 API `1.0.60-a73d0a6`（自动迁移关闭、临时凭据、空 Meili）复验：readiness healthy、真实 OEM 单项 1/1 命中、`SH56212` HTTP 200；迁移补录 2,036 品牌，字典总量 4,736。临时资源已全部清理，见同一证据文档。
- [ ] 当前工作区及 Git 历史没有 `050_backfill_catalog_product_name.sql`、`051_separate_mr1_from_oem_anchor.sql` 这两个迁移脚本；仅在旧候选隔离库的 migration 记录中确认了其名称。未取得原始脚本前不能严谨评估其对旧 API 的影响，禁止根据名称臆造脚本或重放。已证明 048 与 049 恢复点上的限定只读兼容；未证明 050/051、Meili 原索引回滚一致性、写路径或图片/R2。生产继续 NO-GO。

### 2026-11-24 数据库备份新鲜度检查

- [x] 检查 `_backups/` 最新数据库归档为 2026-11-14 生成的 `sakurafilter-prod-pre049-20261114.dump`；截至 2026-11-24 没有更新归档。仓库只有手动 `pg_dump` 运维示例，没有匹配的自动备份脚本；Windows 任务计划中同名 Backup 项是 Microsoft 系统任务，未发现 SakuraFilter/PostgreSQL 备份计划。未连接生产执行 `pg_dump`、未读取任务参数/密钥或改变计划任务。
- [ ] 尚无经确认的 RPO/RTO、备份成功告警、保留策略或独立故障域副本证据。需先确认可接受 RPO/RTO，再建立受监控的备份调度、独立加密保存和恢复演练；远端对象存储未就绪时也不能把同主机单份旧 dump 视为充分灾备。证据：`docs/superpowers/evidence/2026-11-24-backup-freshness-review.md`。

### 2026-11-24 Docker 宿主机网络边界复核

- [x] 只读确认当前 Windows 活动网络是 Public，Docker Desktop Backend 在 Public profile 下允许任意来源访问 TCP/UDP 任意端口；同机 E2E、审计、开发服务及数据库/搜索/对象存储有多个所有网卡端口映射。生产样式 Web 本地 health 与 SEO 详情返回 200。外部网络可达性未从独立网络证实；详见 `docs/superpowers/evidence/2026-11-24-docker-host-network-exposure-review.md`。
- [ ] 该主机存在真实网络暴露风险，生产继续 NO-GO。先确认所有者/用途与允许来源，再仅对必要的生产 Web 开放入口，其余测试、管理和数据服务限于 loopback/VPN/受信来源或停止发布；实施前须确保不影响依赖容器的现有工作。
- [ ] 已尝试在 Windows Public profile 对所有网卡发布的非网站 Docker 端口增加入站阻断、保留 80/443；系统返回“拒绝访问”，复查没有规则落地。执行身份缺少防火墙写权限；须在管理员授权会话应用规则或先采用经验证的容器端口绑定收敛。详见 `docs/superpowers/evidence/2026-11-24-docker-host-network-exposure-review.md`。
- [x] 旧回滚 Web 的 health 不通过已定位为容器内 `localhost` 解析/IPv4 listener 不一致：IPv4 `/health` 为 200、`localhost` 失败；该旧回滚容器因此不能作为健康回滚验收通过。正式样式 Web 本地 `/health/live`、`/health/ready` 和 SEO 详情均为 200。
- [x] C: 与 F: 位于不同物理盘，但 F: 未发现 BitLocker 卷且与数据库主机同处一台设备；F: 仅是本机额外副本候选，不构成独立加密灾备。备份调度与副本建立仍需明确 RPO/RTO、加密与保留策略。
- [x] 复核当前正式样式运行容器：Grafana/Prometheus 已限制为 loopback，API/PG/Meili/MinIO 无宿主端口；当前 API 候选镜像与旧 Web 镜像均缺 OCI revision label，且 API/Web/PG/Meili/MinIO 未启用只读 rootfs 或 capability drop。详见同一网络暴露证据；容器未被修改。
- [ ] 候选发布物必须重建为带准确源码 revision 的不可变镜像，并针对运行时服务评估只读 rootfs、capability drop 与非 root 配置；仅在隔离候选完成启动/关键功能验收后才可考虑进入发布窗口。

### 2026-11-24 当前运行镜像新鲜漏洞库复扫

- [x] 从 GHCR 成功更新 Trivy 0.76.2 DB（`UpdatedAt=2026-11-23T19:02:50Z`），并对当前 API/Web/PostgreSQL/Meilisearch/MinIO/Grafana/Prometheus 本机镜像按 image ID 复扫；未拉取、重建、部署或重启。去重摘要与逐镜像 JSON 见 `docs/superpowers/evidence/2026-11-24-running-images-trivy-summary.md`。
- [ ] 最新扫描下 API 0 High/Critical，Web 与辅助镜像仍有多个 High/Critical；扫描结果不是利用性判定。下一步优先复核 Web 对外路径和实际架构、Grafana/Prometheus loopback 边界、PG/Meili/MinIO 内部可达路径及可修复版本，再确定隔离升级候选；不能用总 CVE 数量代替风险分析。
- [ ] 本轮尝试添加 Public profile 的非网站 Docker 端口阻断规则时因系统“拒绝访问”而未生效，复核确认没有新增规则。当前会话缺少 Windows 防火墙写权限；须通过管理员授权执行，或先在隔离栈验证容器绑定 loopback 的替代方案。网络风险证据见 `docs/superpowers/evidence/2026-11-24-docker-host-network-exposure-review.md`。
- [x] Critical 项完成第一轮运行态分层：确认镜像平台、Web Nginx 与 Brotli 动态链接/模块、MinIO OIDC/LDAP 配置状态；部分扫描结果有明确架构或配置缓解，但未把此初筛当作漏洞关闭。详见 `docs/superpowers/evidence/2026-11-24-running-images-trivy-summary.md`。
- [ ] 继续逐项审核其余 High/Critical 的实际组件/触发条件/调用路径与固定版本；更新受支持基础镜像和辅助服务的候选应在隔离栈做构建、功能/性能回归与新鲜 DB 复扫后再进入候选冻结。

### 2026-11-24 Web 镜像隔离升级探针

- [x] 用仓库当前 Web Dockerfile 构建独立探针 `sakurafilter-web:probe-alpine-20261124`（Nginx 1.29.8 / Alpine 3.23.4），前端构建成功；未改动正式样式容器。
- [x] Trivy 0.76.2 对探针镜像报告 0 个漏洞；在无网络隔离容器验证健康、HTTP→HTTPS 重定向和 HTTPS 首页 200。证据与范围限制见 `docs/superpowers/evidence/2026-11-24-running-images-trivy-summary.md`。
- [x] 将生产使用的 Nginx、安全头、证书只读挂载注入同一隔离探针；配置语法、`/health`、HTTP→HTTPS 路由、HTTPS 首页与安全响应头均通过。证书为自签名演练证书，严格 TLS 校验失败；这一项明确保留为 GO 前未完成门槛。
- [ ] 该项只完成基础启动探针；尚未绑定准确源码 revision，也没有在隔离依赖栈覆盖真实 API 代理、媒体、SEO、缓存/安全头、完整浏览器与回滚。不要将探针 tag 用作生产镜像。
- [ ] 下一步：先核验当前 Web Dockerfile、生产 Compose 的 healthcheck/端口/挂载/环境差异，再用不可变 revision-tag 镜像搭建隔离 Web 回归；确认关键路由和安全响应头、窄屏/浏览器控制台、健康检查及回滚后，才能提候选。生产继续 **NO-GO**。

### 2026-11-24 带源码标识 Web 候选

- [x] 已构建本地候选 `sakurafilter-web:candidate-1cac14f52a3b-dirty-20261124`，标签明确其来自 `1cac14f52a3b-dirty` 工作树；候选没有替换运行 Web。
- [x] 在无网络、无宿主端口且生产 Nginx/安全头/证书只读挂载环境下，候选 Docker health 为 healthy，`/health` 返回 ok；Trivy 有效数据库复扫为 0 个唯一 CVE。详见 `docs/superpowers/evidence/2026-11-24-running-images-trivy-summary.md` 与 `2026-11-24-trivy-web-candidate-1cac14f52a3b-dirty.json`。
- [ ] 候选冻结前仍须将当前用户改动整理为可提交 revision，使用准确 revision 重建；在独立依赖栈覆盖 API/媒体/SEO/SSE/完整浏览器路径、正式证书和回滚，才能考虑替换 Web。生产继续 **NO-GO**。
- [x] 候选接入内部生产网络做只读链路验证：健康端点、`/seo/SH56212` 和前端实际 POST `/api/public/search/aggregate` 均通过；搜索返回 87 条总命中、首页 10 条，约 908 ms。测试容器未发布宿主端口，完成后已清理。
- [ ] 仍需媒体/图片、ETL SSE、管理员只读矩阵、完整浏览器/窄屏、正式证书、候选提交冻结与回滚演练；这些完成前不得生产替换。
- [x] 隔离 E2E 使用后端 `http://localhost:55148`、前端 `http://localhost:58080` 和单 worker。只读核验确认隔离库初始 `products`、`cross_references`、`xref_oem_brand` 均为空；仅插入产品不足以让聚合搜索命中，因为公开搜索要求已发布 OEM 交叉引用。按实际契约补入带备注标记的 `SH56212` 产品和 OEM3 交叉引用后，SEO 专项 9/9 通过；旧 `/product/{oem}` 路由行为无需修改。
- [x] 全量 `tests/e2e/` 在设置 `TEST_ENV=isolated`、`E2E_MUTATION_TESTS=1`、`MEILI_CONTAINER=sakurafilter-e2e-meilisearch-1` 后串行回归：207 passed、6 skipped、0 failed（约 6.2 分钟）。此前未设置隔离标记时的 5 个失败是写入型测试安全护栏主动拒绝，不是业务失败；另一个详情链路失败由隔离库缺少 OEM3 xref 引起，补齐产品+xref 并重建隔离 Meili 索引后，真实搜索→详情→对比专项通过。被隔离护栏阻挡的 Meili 故障专项在指定隔离容器后 7/7 通过。
- [x] 回归后仅删除本轮带唯一标记的隔离测试产品、测试 OEM 排序引用/品牌，以及本轮生成的 `E2E-LOCK-*` 产品；检查确认这些标记记录均为 0，并再次重建隔离 Meili 索引。正式数据库、正式容器、正式 MinIO/R2 对象未写入或修改。
- [ ] 上述是本机隔离浏览器回归，不覆盖真实生产图片/R2/CDN、真实 TLS、生产网络边界、备份与灾备、生产数据库/Meili 一致性或正式回滚窗口，不能据此判定生产 GO；生产仍 **NO-GO**。
- [x] 本机 .NET 运行环境已恢复到可执行状态（SDK 8.0.424 / `Microsoft.NETCore.App` 8.0.30）。`dotnet build SakuraFilter.sln --no-restore` 通过（0 警告、0 错误）；`dotnet test SakuraFilter.sln --no-build --no-restore` 通过，Api.Tests 817/817、Etl.Tests 75/75。
- [x] 按 `backend/` 构建上下文生成 API 候选 `sakurafilter-api:candidate-1cac14f52a3b-dirty-20261124`，并以 OCI revision `1cac14f52a3b-dirty` 标记。隔离 E2E 网络启动后容器 healthy，`/health/live` 与 `/health/ready` 通过，PG、Meili、fallback、backgroundServices 全部 healthy；运行身份为 `1000:1000`。正式 API 未替换。
- [x] Trivy 0.76.2 对该 API 候选复扫：35 个 OS 发现（0 Critical、0 High、29 Medium、6 Low），.NET 依赖 0 项；报告为 `docs/superpowers/evidence/2026-11-24-trivy-api-candidate-1cac14f52a3b-dirty.json`。这不是“零漏洞”结论，仍需按既有风险审查和基础镜像升级计划处理。
- [x] API 候选在隔离 E2E 网络以 `uid=1000:1000`、只读 rootfs、`cap-drop=ALL`、`no-new-privileges` 和临时可写目录启动；容器 healthy，`/health/ready` 的 postgres、meili、fallback、backgroundServices 全部 healthy。临时容器已删除，正式 API 未改动。

### 2026-11-24 候选与正式运行态差异复核（只读）

- [x] Compose 使用临时占位变量完成 `docker compose -f docker-compose.yml -f docker-compose.prod.yml config --quiet`；结构校验通过。占位值仅用于插值，未读取或回显任何正式密钥。
- [x] 本地候选镜像均带 `org.opencontainers.image.revision=1cac14f52a3b-dirty`：API digest `sha256:6dae025dd315e374d72f1c087dc6e6d6748eaad73f3d93b5e27f24ef9695b881`，Web digest `sha256:80f0aaa775f3e2ed727dc30bfe3cc40a882e090735af67aad2e5dd2938a0c45e`。两者仍是未提交工作树候选，未替换正式服务。
- [x] 当前正式样式栈只读检查：`sakura-api` 仍为 `candidate-r2-public-20261121-5943647-v2`、`sakura-web` 仍为 `1.0.58-523eeb6`；正式 API/Web 均未启用只读 rootfs 或 capability drop。`/health/live`、`/health/ready` 和首页通过 HTTP 200。
- [x] 监控运行态绑定已复核为 Prometheus `127.0.0.1:9090`、Grafana `127.0.0.1:3100`；API 无宿主端口。Web 仍绑定 `0.0.0.0:80/443`，符合当前网站入口但需配合 Public 网络防火墙策略复核。
- [ ] 当前 Windows 活动网络仍为 Public；本会话没有防火墙写权限，因此非网站 Docker 端口暴露风险和正式候选替换仍未解除。正式发布仍 **NO-GO**。

### 2026-11-24 防火墙权限与端口暴露复核（只读）

- [x] 当前执行身份不是 Windows Administrator；Domain/Private/Public 三个防火墙配置均启用且默认入站为 Block，但 `Docker Desktop Backend` 在 Public profile 有 TCP/UDP、任意远端地址、任意本地端口的 Allow 规则。
- [x] Docker 当前仍有多组开发、E2E、审计和数据服务以 `0.0.0.0`/`[::]` 发布；正式网站 80/443 之外还包括开发 API、Meili、MinIO、PostgreSQL、Grafana 等端口。该结果仅为读取 inspect/防火墙状态，未添加或删除规则、未停止容器。
- [ ] 不能在当前权限下安全收敛规则。需要管理员维护窗口：先保留网站入口，限制或停止非生产发布端口，再从同网段另一台设备验证网站入口可达、管理/数据端口不可达；若必须保留开发栈，应将开发端口绑定 loopback 或放入隔离网络。完成前生产继续 **NO-GO**。

### 2026-11-24 TLS 与备份介质只读复核

- [x] 当前 `sakura-web:443` 呈现证书指纹与仓库只读挂载的 `docker/certs/server.crt` 相同；Subject/Issuer 均为 `CN=sakurafilter.local`，证书含 CA=true，NotAfter 为 2027-08-21。证书尚未过期，但属本地自签名证书，不是公网域名受信任 TLS；生产 TLS 门槛仍未满足。未读取私钥内容。
- [x] 最新数据库归档仍为 `_backups/sakurafilter-prod-pre049-20261114.dump`（2026-11-14，约 233.6 MB）；SHA-256 `8C7C7BD6CC7D1C581BA8588359580580945B7050B971639F9151D22D8221412C`。将目录以只读方式挂载到一次性 `postgres:16-alpine` 容器后，`pg_restore --list` 成功解析 429 行 TOC。此项只验证归档格式可读及哈希，不等于恢复演练或校验业务数据完整性。
- [x] 已确认运行中的 `sakura-release-pg-20261114` 与恢复副本容器没有宿主端口发布；它们处于各自 Docker bridge 网络。未对数据库、容器、卷或备份执行写入。
- [ ] 备份距当前日期已 10 天，需建立自动化/告警/保留策略并在隔离新卷做完整恢复与业务核对；公网域名和受信证书就绪后再做严格 TLS 验收。生产继续 **NO-GO**。
- [x] 对已有 `sakura-restore-pg-20261116` 做只读复核：容器仅在 `sakura-restore-20261116` bridge 网络、无宿主端口；`sakurafilter` 库包含 17 条 EF migrations、41 条 SQL migrations（最新 051）、48,733 products、529,491 cross-references，`public.product_images` 与 `catalog.oem_product_images` 均为 0。`SH56212` 能找到 `SH 56212` / normalized `SH56212` 产品，且对应已发布 OEM xref 281 条。所有查询在 `READ ONLY` transaction 中执行并 rollback。
- [x] 该副本不能单独证明原始归档可恢复，因此另做了下方全新卷恢复；既有 `sakura-restore-pg-20261116` 保持不变。
- [x] 使用本轮新建的 internal-only Docker network、全新 volume 和无宿主端口的 PostgreSQL 16 容器，从 2026-11-14 原始 dump 完整恢复；恢复库体积约 3,093 MB，EF migrations 17、SQL migrations 38（归档恢复点 048）、products 48,733、cross-references 529,491。`SH56212` 命中规范化 OEM `SH56212`（展示值 `SH 56212`），281/281 条交叉引用为 published 且未停售；两张图片表为 0。所有业务核对均在 READ ONLY transaction 中执行并 rollback。
- [ ] 该恢复证明数据库归档可在干净 PostgreSQL 16 环境恢复并保留核心搜索数据，不覆盖 Meilisearch 索引、对象存储图片或完整应用回滚；恢复点是 048，后续迁移 049-051 需独立评估。恢复验证容器、卷和网络已按精确名称清理；既有恢复副本及生产栈未触及。

### 2026-11-24 镜像漏洞分流（静态初筛）

- [x] 读取有效期内 2026-11-23 Trivy DB 的运行镜像报告；High/Critical 原始条目数（含同 CVE 多包重复）为 Web 70、PostgreSQL 58、Meilisearch 23、MinIO 138、Grafana 147、Prometheus 118。此为扫描器条目数，不是可利用漏洞数；完整去重统计见 `2026-11-24-running-images-trivy-summary.md`。
- [x] 对 Web `CVE-2026-111497`（`brotli-libs 1.1.0-r2`，修复版本 `1.1.1-r0`）做静态分流：镜像报告确认组件在旧 Web 镜像中；当前 `docker/Dockerfile.web` runtime 从固定 Nginx Alpine 基础并执行 `apk upgrade`，`docker/nginx.conf` 配置 gzip 而非 Brotli。现有运行态证据记录 Nginx 构建未包含 Brotli 模块且 Nginx 二进制未链接 Brotli。判定 **needs_review / medium confidence**：这些证据降低主请求路径可达性，但尚未覆盖镜像内所有二进制/库消费者和具体漏洞输入条件；不能将 Critical 扫描标签直接等同可利用，也不能据此豁免旧镜像风险。仓库/适用目录未发现 `SECURITY.md`。
- [ ] 下一步需以镜像包/文件归属和静态链接关系继续厘清 Brotli 库消费者；其他镜像 High/Critical 仍待逐组件、按修复版本与实际可达路径分流。候选 `sakurafilter-web:probe-alpine-20261124` 的零漏洞扫描是升级候选线索，不是生产替换许可；生产仍 **NO-GO**。

### 2026-11-24 新鲜数据库备份恢复核验

- [x] 从当前 PostgreSQL 16.15 生成新归档 `_backups/sakurafilter_20261124_144011.dump`（233,589,159 字节，SHA-256 `CCA63574035402812B33532EF613F8BBD3188C0315A1D24C2E1A2C50BE8ED858`），`pg_restore -l` 解析 429 个对象；在无网络、无宿主端口的一次性 PostgreSQL 16.15 容器完整恢复，核对 products 48,733、cross-references 529,491、图片表均 0。临时容器已清理，旧备份未删除。详见 `docs/superpowers/evidence/2026-11-24-fresh-backup-restore-validation.md`。
- [ ] 此项仅关闭“当前 PostgreSQL 16 归档可完整恢复”验证；不代表 PostgreSQL 17 兼容、异地备份、自动调度/告警、RPO/RTO 或图片与搜索索引灾备已就绪。生产仍 **NO-GO**。

### 2026-11-24 PostgreSQL 18 隔离恢复与开发连接核查

- [x] Windows 原生服务为 PostgreSQL 18.4，数据目录为 `F:\PostgreSqldata`；正式样式栈 `sakura-postgres` 实际为 PostgreSQL 16.15。两者是独立实例，不得直接替换镜像并复用 16 的数据目录。
- [x] 拉取 `postgres:18-alpine`（manifest digest `sha256:0115267ab5a509022df9319c77be365cef335adb71556c75f60f5360ee247e71`）；将 2026-11-24 新鲜 PG16 归档只读挂载到无网络、无宿主端口的全新临时 PG18 容器，`pg_restore` 成功，PG 18.7 中核对 products 48,733、cross-references 529,491、EF migrations 17、SQL migrations 39。临时容器已移除；未操作 Windows PG18 数据目录或正式数据库。
- [ ] 此项仅证明 PG16 归档可在隔离 PG18.7 恢复，不证明应用、搜索、排序、性能、图片和回滚兼容；目标版本与迁移方案尚未确定，正式栈继续运行 PG16。
- [ ] `sakurafilter-real-backend-1` 的 Docker healthcheck 仅检查 live；其配置指向容器网络内 `postgres:5432`，而对应网络当前无 PostgreSQL 容器，`http://localhost:5148/health/ready` 在 20 秒内超时。需核实开发栈的预期数据库及实际使用情况，不能把 live 健康当作数据库可用；正式样式栈 `https://localhost/health/ready` 本轮 HTTP 200。

### 2026-11-24 PostgreSQL 18 应用级隔离验证

- [x] 以最新归档在 internal-only 网络、全新卷、无宿主端口的 PostgreSQL 18.7 副本中恢复；恢复后核对 `products=48,733`、`public.cross_references=529,491`。没有连接或改动 Windows 原生 PostgreSQL 18.4、正式 PostgreSQL 16 或其卷。
- [x] 使用候选 API `sakurafilter-api:candidate-1cac14f52a3b-dirty-20261124` 与全新 Meilisearch 1.12 在同一内部网络启动。API 采用只读 rootfs、`cap-drop=ALL`、`no-new-privileges` 和一次性测试凭据；`/health/live`、`/health/ready` 均返回成功，readiness 中 PostgreSQL、Meili、fallback 与 backgroundServices 全部 healthy。
- [x] 从 API 容器调用真实公开接口：`POST /api/public/search/aggregate` 查询 `SH56212` 返回 1 个结果且含规范化 OEM；`GET /api/public/product/SH56212` 同样命中。空 Meili 索引场景下的查询完成，验证了 PostgreSQL 兜底路径。
- [x] 首次演练失败根因已记录：PostgreSQL 18 官方镜像要求数据卷挂载在 `/var/lib/postgresql`，不能沿用 16 的 `/var/lib/postgresql/data`；另一次 API 启动失败来自低于 32 字符的临时 `Auth__DevStaticToken`，是测试参数被应用安全校验拒绝，不是 PostgreSQL 兼容性问题。修正一次性演练参数后验证通过。
- [x] 本轮 API、PG、Meili、卷和 internal network 均已按精确名称清理；未访问 R2、MinIO 正式桶、正式数据库或正式容器。
- [ ] 该验证仅覆盖最新备份恢复后的 API 启动、健康和两条只读公开查询；没有验证 PG18 上的 Meili 全量索引、写路径/ETL、图片/R2、性能、完整浏览器矩阵或旧版 API 与 PG18 数据库回滚。因此 PostgreSQL 18 不是当前发布目标，正式栈继续运行 PostgreSQL 16，生产仍 **NO-GO**。

### 2026-11-24 Nginx-MinIO DNS 回归脚本稳定性

- [x] `scripts/test-nginx-minio-dns.ps1` 首次运行出现模拟后端尚未监听时的间歇性 `ResponseEnded`；复跑能通过，表明是测试夹具启动竞态而不是 Nginx 代理行为失败。
- [x] 在启动每个模拟 MinIO 后新增基于同一隔离 Docker 网络的就绪探测，确认其已返回预期标记再开始代理请求或地址切换验证；没有修改生产 Nginx 配置或运行容器。
- [x] 修复后重复运行通过，覆盖 GET/HEAD、写入拒绝、bucket 路径隔离、URI 映射和 Docker DNS 重新解析；每次均清理临时容器、网络与临时目录。
- [x] 候选 Web 在与生产一致的只读证书挂载下执行 `nginx -t` 成功；使用 `.env.prod` 的生产 Compose 静态解析也通过。首次未挂载证书的语法检查因找不到 `/etc/nginx/certs/server.crt` 正确失败，未被当作候选通过。此项不验证公网受信 TLS，也不替换运行 Web。

### 2026-11-25 正式样式栈只读复核与漏洞库新鲜度

- [x] 当前正式样式 API `/health/ready` HTTP 200，PostgreSQL、Meili、fallback、backgroundServices 均 healthy；`/seo/SH56212` HTTP 200，本机耗时约 14 ms。仅本机 HTTPS 探测并跳过了自签名证书信任校验，不代表受信 TLS。
- [x] 只读 inspect 确认 API、PG16、Meili、MinIO 未发布宿主端口；Grafana `127.0.0.1:3100`、Prometheus `127.0.0.1:9090`；Web 80/443 仍发布到所有 IPv4/IPv6 接口。Windows 当前活动网络是 Public，因此先前的 Docker 端口暴露门槛仍未解除。没有改动容器、Compose、数据库或防火墙。
- [ ] Trivy 本地数据库的 `NextUpdate` 为 2026-11-24 19:02 UTC，已过期；使用独立临时缓存从 GHCR 拉取新库时吞吐极低，未获得一份可用的新数据库，因此没有用过期库生成新的安全结论。API/Web 候选的新鲜漏洞复扫待网络吞吐允许后重试；期间沿用旧报告仅作历史基线，不作为当前 GO 证据。
- [x] CodeGraph CLI 增量索引后 `codegraph status --root F:\\sakurafilter-real` 返回 `ready / up-to-date`；索引统计与当前工作区无 stale 文件提示。

### 2026-11-25 新鲜漏洞库镜像复扫

- [x] Trivy 0.76.2 显式使用独立临时缓存中的有效期内 DB v2（`UpdatedAt=2026-11-24T13:06:50Z`，`NextUpdate=2026-11-25T13:06:50Z`）完成 API/Web 候选及正式样式栈七个镜像的扫描；报告生成于 2026-11-25 01:30–02:03（Asia/Shanghai）。默认 Trivy 缓存仍是过期库，不能用于复现本轮结论。正式样式栈镜像按 ImageID 扫描，未通过可变 tag 重解析，也未重启容器。
- [x] 候选 API 唯一漏洞项 19（0 Critical/0 High/15 Medium/4 Low），候选 Web 5（0/0/3/2）；两者均为未提交工作树 `1cac14f52a3b-dirty` 候选，不是冻结发布镜像。
- [x] 当前运行镜像去重结果：API 26（0/0/22/4/0）、Web 147（2/52/68/25/0）、PostgreSQL 114（1/55/46/11/1）、Meilisearch 37（1/11/11/14/0）、MinIO 184（7/71/86/18/2）、Grafana 214（7/78/102/25/2）、Prometheus 127（2/54/62/7/2），顺序为 Critical/High/Medium/Low/Unknown。完整 JSON 与方法见 `docs/superpowers/evidence/2026-11-25-running-images-trivy-summary.md`。
- [x] 对本机已有管理组件镜像按相同 DB 做只读复扫：Grafana 13.3.1 digest `0615ec4f…` 为 0 Critical/7 High，Prometheus 3.16.0 digest `e0498764…` 为 0/1；Meilisearch 1.16.0 digest `c0c45cb8…` 为 1 Critical/9 High，且镜像基于已停止维护的 Alpine 3.20.7；Web 基础镜像探针不是完整应用镜像，只用于基线比较。候选镜像只做了静态扫描和版本读取，尚未做兼容回归。
- [x] 另复扫已有 Meilisearch 1.57.0 镜像 digest `91bf0989…`：0 Critical/0 High/3 Medium/2 Low（Alpine 3.22.8）。此 digest 曾在 2026-11-18 完成隔离 API provider 全量索引及规范化 OEM 验证；新鲜复扫降低了扫描风险，但未关闭生产索引迁移、回滚或当前 API revision 的复验。
- [ ] Meilisearch 1.57.0 官方 Docker Hub manifest 的只读核验因连接超时未完成；本地代理 digest 的来源对应/签名验证仍需补齐，不可直接作为发布镜像。
- [ ] 当前正式运行 Web、PostgreSQL、Meilisearch、MinIO、Grafana、Prometheus 均存在 High/Critical 扫描发现。逐项适用性、修复版本、可达性与缓解尚未评审；不得把扫描严重度直接等同漏洞可利用，但也不能在审查前豁免。下一步按组件优先级形成可审计分流，选择修复候选并在隔离栈做完整兼容回归与同库复扫，不在生产直接升级。
- [ ] 新 API/Web 候选无 High/Critical 仅是扫描信号；dirty revision、未关闭基础设施高危发现、R2 独立验收、受信 TLS、网络边界/运行态、备份恢复与回滚及发布窗口等阻塞仍在。生产继续 **NO-GO**。
### 2026-11-25 只读运行态与管理员回归复核

- [x] 重新按精确容器 inspect 梳理本机多栈，区分 `sakura-prod` 正式样式栈、公开端口的 E2E/审计/本地开发栈及多套候选/回滚栈。Compose project 标签与容器名历史复用，`docker compose ps` 不足以作为边界依据；本轮未停止或删除任何容器。
- [x] 当前正式 Web `sakura-web` 的 80/443 映射为 IPv4 `0.0.0.0` 与 IPv6 `::`；Windows 当前网络类别为 Public，Windows 防火墙 profile 已启用但入站默认策略为 `NotConfigured`。因此无法以本机防火墙配置证明公网不通，生产入口边界仍 NO-GO。正式 Grafana/Prometheus 当前已绑定 `127.0.0.1:3100/9090`，且本机健康端点分别正常；修正旧记录中“二者全接口绑定”的过时结论。
- [x] 旧回滚 Web 显示 unhealthy 的直接原因是该历史镜像健康检查访问 `localhost` 优先解析到 `::1`，而 Nginx 只监听 IPv4；用容器内 `127.0.0.1` 探测、`nginx -t` 与宿主映射 HTTPS GET 均成功（HTTP 200）。候选 HEAD Web 与当前生产 Web 的健康检查已使用 `127.0.0.1`。这消除了旧容器 healthcheck 假阴性，但未替代完整回滚演练。
- [x] 当前 `https://localhost` `/health/ready` HTTP 200；管理员一次登录、复用 JWT 的正式只读矩阵 Chromium 5/5 通过，覆盖 23 个后台路由、页面接口失败/页面错误检查、产品高级筛选展开/应用/清空，以及 OEM 目录 MR.1 为空约束。此处自签名证书被 Playwright 忽略，不能视为受信 TLS 验收。
- [x] 后端非 Integration 测试 722/722 通过；前端 Vitest 单元/契约 28 文件、293/293 通过；Nginx-MinIO DNS 脚本覆盖 GET/HEAD、拒写、路径隔离与 DNS 重解析并通过。正式 Compose `config --quiet` exit 0，仅有顶层 `version` 过时警告。
- [ ] 前端执行完整 type-check/lint/build 时，`type-check` 与 `lint` 已启动，但串行终端任务在 2 分钟无输出后被中断，前端 build 未执行；应在资源可用时分别重试并记录终态。
- [ ] Registry Hub IPv4 只读探测超时 20 秒，Meilisearch 1.57.0 来源/签名核验仍未闭环；没有使用过期漏洞库更新结论，也未重建报告。
- [ ] 本地 PG16 新鲜归档只验证恢复成功；备份不是异地/独立故障域，图片表为空，R2 独立读写验证、Meili 索引灾备/回滚仍未闭合。候选 revision 仍为 dirty，运行镜像与目标源码/配置的冻结关系未建立。
- [ ] 生产凭据轮换传播验证、外部受信 TLS/公开访问边界、最终 CVE 适用性审查、旧 API+数据库+Meili 的回滚兼容、业务发布负责人/窗口/停止阈值和回滚责任确认仍未满足。无生产写入、Cloudflare/R2 操作、容器重启、数据库/防火墙改动。
- 结论：生产 **NO-GO**。本轮工具：CodeGraph（结果不相关，后续按仓库约定改用窄范围检查）、PowerShell、Docker inspect/exec、curl、Windows 网络/防火墙只读命令、Git、dotnet test、Vitest、Playwright、Compose config、Nginx 脚本。

### 2026-11-25 前端验证重跑与候选镜像冒烟静态验收

- [x] 前端 `npm run type-check`、`npm run lint`、`npm run build` 分别重跑，均 exit 0；构建有 Rollup 对第三方注释及 router 动态/静态导入的非阻塞警告。
- [x] 使用 Trivy 0.76.2 与显式缓存中有效期内 DB v2（`NextUpdate=2026-11-25T13:06:50Z`）扫描候选镜像。当前 dirty API 候选 `sakurafilter-api:candidate-dirty-1cac14f52a3b-20261125-0728` digest `sha256:95a7ebf5872ab74d3a9cbdb1383d41891f342bae905f39b2df4ad79a2bc09b23`：19 个唯一 CVE，0 Critical/0 High/15 Medium/4 Low；镜像 OCI revision 为当前 HEAD `1cac14f52a3baa598345ea8df7562332c37742e6`，另标记 source-state=dirty-working-tree。该 API 镜像仅构建、未运行。
- [x] 对既有 dirty Web 候选 `sakurafilter-web:candidate-1cac14f52a3b-dirty-20261124` digest `sha256:80f0aaa775f3e2ed727dc30bfe3cc40a882e090735af67aad2e5dd2938a0c45e` 用同一有效 DB 扫描：5 个唯一 CVE，0 Critical/0 High/3 Medium/2 Low。将证书目录只读挂载后，在无网络的一次性容器执行配置检查成功；镜像内 Nginx 1.29.8，确认包含 `minio:9000 resolve` 动态 DNS upstream。容器已自动移除。
- [ ] 上述候选包含 dirty source state，未跑 API/Web 镜像组合的真实数据库/Meili兼容矩阵，不能代替冻结发布镜像；Trivy DB 于 2026-11-25T13:06:50Z 后需要刷新，过期库不可作为新的 GO 证据。
- 生产仍 **NO-GO**：公网入口边界、隔离 R2/图片数据、基础设施漏洞评估、凭据轮换传播、回滚演练以及发布窗口责任等阻塞未因本轮构建/扫描而关闭。

### 2026-11-25 dirty 候选 API/Web 组合回归

- [x] 在独立 `sakurafilter-e2e_default` 网络启动候选 API 与 Web；API 仅连接 E2E PostgreSQL/Meilisearch/MinIO，关闭自动迁移，不发布宿主数据库/API 端口（浏览器回归阶段 API 仅临时绑定 loopback 随机端口）。没有连接生产网络或生产数据库。
- [x] 候选 API `/health/ready` 返回 healthy，PostgreSQL、Meili、fallback、backgroundServices 全部 healthy；候选 Web 通过自签证书 HTTPS 服务。
- [x] Chromium 实际浏览器访问候选 `/search/aggregate` 与 `/seo/SH56212` 均 HTTP 200；批量查询 SH56212 与不存在编号显示 1 个命中区、1 个未命中区；浏览器 pageerror=0、API 5xx=0。
- [x] 对同一候选组合运行管理员串行回归：单次登录并复用 JWT，核心产品/目录、八类字典与 OEM 排序、ETL/运维/监控/用户、产品高级筛选手感、OEM 目录 MR.1 约束，5/5 通过；测试只做页面加载和明确的只读交互。
- [x] 所有候选 API/Web 临时容器已按精确名称删除；没有修改 E2E Compose 定义、生产网络、R2、生产数据库或生产容器。
- [ ] 这是 dirty 候选对当前 E2E 测试数据的组合回归；尚非冻结/签名的 GO 镜像，也不能代替隔离恢复的真实备份数据及 R2 图片链路验收。

### 2026-11-25 隔离联测和 R2 运行配置核验

- [x] 候选 API/Web 组合在 E2E 网络的管理员浏览器矩阵 5/5 通过；另在简体中文 UI 下对公开搜索页、SEO 详情页和批量查询做真实 Chromium 交互，批量查询命中/未命中分别为 1/1，pageerror=0，API 5xx=0。
- [x] 脱敏比较当前 `.env.prod` 与运行中 `sakura-api` 的 R2 配置：S3 endpoint、bucket、access key ID 与 secret 均已配置且与运行值相同；`R2_PUBLIC_ENDPOINT` 在配置文件和 API 运行环境均缺失。检查只比较布尔值，不读取/输出 secret 内容。
- [ ] R2 当前无法通过公开 endpoint/CDN 直出；应用仍回退到 API 图片代理。生产图片表为 0，暂无可用真实对象样本；`r2.dev` 状态/独立写权限未通过当前本机配置证明。此前“不再写正式桶”的安全约束保持有效，需先取得独立测试桶或明确隔离前缀及专用凭据，再做对象读写与清理验收。

### 2026-11-25 MinIO 可选认证/通知 CVE 运行配置核验

- [x] 通过当前 MinIO 容器内随附的 `mc`，使用仅在容器 shell 内展开的现有管理员环境变量对 MinIO Admin API 做只读查询；脚本只输出启用状态，不输出配置值/凭据。当前持久配置 `identity_ldap`、`identity_openid`、`notify_amqp` 的 `enable` 均为 disabled。
- [x] 这为需 LDAP、OIDC、AMQP 前置条件的当前 MinIO digest 降低了可达性风险；本结论限定于当前运行容器和持久配置，若日后启用相关 provider/notification 必须重审。未改 MinIO 配置或数据。
- [ ] 其余 MinIO/Prometheus gRPC 路径及 TLS 相关 CVE 尚有 needs_review 项；需完成按精确镜像、配置和端口边界的可达性审查后记录最终缓解决策。

### 2026-11-25 Public 网络 Docker 入站规则复核

- [x] ActiveStore 中 Docker Desktop Backend 有 TCP 与 UDP 入站 Allow 规则，均适用于 Public profile、远端为 Any、程序为 `com.docker.backend.exe`；这意味着 Docker 发布端口不能仅凭 `DefaultInboundAction=NotConfigured` 推断为被防火墙阻断。生产 Web 80/443 及本机其他已发布容器端口的外部边界仍未证明安全。
- [ ] 尝试将 Docker Desktop 原规则收窄为 loopback 时被 Windows 拒绝（该厂商规则的程序过滤器不可由当前 token 修改）；针对 Docker 后端新增 Public 网络 block 规则也因 `Access Denied` 失败。确认没有规则创建或改变；本机 HTTPS readiness 与 SEO 页面仍 HTTP 200。
- [ ] 需要在提升权限的管理终端中，仅对 `com.docker.backend.exe` 配置 Public profile 的远端限制并复测本机 80/443、开发 API 与需要保留的 LAN 访问；不要关闭 Windows Firewall，也不要改变系统级默认策略。未验证前生产继续 NO-GO。

### 2026-11-25 运行镜像新鲜 Trivy 复扫

- [x] Trivy 0.76.2 漏洞库 v2 从 GHCR 更新成功（`UpdatedAt=2026-11-24T19:04:37Z`，`NextUpdate=2026-11-25T19:04:37Z`）；默认镜像站连接超时后切换到文档支持的备用仓库。扫描报告及去重统计见 `docs/superpowers/evidence/2026-11-25-production-image-trivy-current.md` 和同目录 7 份 JSON。
- [x] 对照容器当前镜像重新扫描 API/Web/PostgreSQL/MinIO/Meilisearch/Grafana/Prometheus。API 26 个唯一 CVE、0 High/Critical；Web 147 个（2 Critical/52 High）；PostgreSQL 114（1/55）；MinIO 184（7/71）；Meilisearch 37（1/11）；Grafana 214（7/78）；Prometheus 127（2/54）。这些是待分流的扫描发现，不等于利用性判断；多项有修复版本，部分 MinIO/Grafana/Prometheus 发现没有修复版本。
- [ ] 需先在隔离环境验证并修复候选镜像，不得直接升级运行栈。重点关注仍对宿主公开的旧 Web 镜像和已停止支持的 Alpine 基础层；MinIO LDAP/OIDC/AMQP disabled 只能作为具体发现的适用性证据，不能整体豁免。完整包/CVE 线索见上述报告。
- [ ] Public 网络 Docker 后端入站规则仍为 Any。提升进程拒绝修改 Docker 厂商规则；增加独立 Internet 远端阻断规则的调用被执行环境策略拒绝且未运行。无自定义规则遗留，正式 HTTPS readiness/SEO 仍为 200。须通过 Windows 受支持的管理界面或网络策略完成边界，再验证 localhost、局域网及公网路径。
- 生产仍 **NO-GO**：除漏洞适用性/修复和网络边界外，R2 独立验收、受信 TLS、凭据轮换传播、回滚演练、冻结 revision 和发布窗口/责任仍未闭合。

### 2026-11-25 更新版监控/搜索镜像候选初筛

- [x] 对本机已有的 Grafana 13.3.1、Prometheus 3.16.0、Meilisearch 1.57.0 镜像按不可变本地 image ID 复扫，并在 `--network none`、无挂载条件下仅运行版本探针。候选分别为 0 Critical/7 High、0/1、0/0；报告与 digest 见 `docs/superpowers/evidence/2026-11-25-production-image-trivy-current.md`。
- [x] Meilisearch 1.57.0 候选另在无外网、无数据卷的 Docker internal 网络通过 health、建索引、加文档、任务完成轮询和搜索命中冒烟；临时 master key 与容器/网络均已在本轮清理。该测试不代表应用兼容、升级/回滚数据迁移或来源验证。
- [ ] 这些 tag 来自 Daocloud 镜像代理，source 标签不是签名/官方来源证明；候选尚未启动、装载配置或跑 API/搜索/索引兼容回归，不得替换生产容器。下一步先验证官方 registry manifest/digest与来源，再在全隔离测试栈验证 Meilisearch 1.57、Grafana 13、Prometheus 3 的配置、健康、持久化恢复与应用兼容；对剩余 High 逐个做包与调用路径审查。
- [ ] 目前没有 PostgreSQL 17 候选镜像；生产继续使用 PG16 容器。若考虑对齐开发端 PG17，必须作为单独 major-upgrade 计划，先做独立备份恢复和应用/扩展兼容测试，禁止直接切换生产 tag。
- 生产继续 **NO-GO**；本轮没有替换/重启服务、改写生产数据或提交代码。

### 2026-11-25 生产镜像数量与重复实例澄清

- [x] 精确 inspect 七个生产样式容器：对应七个不同 image ID，职责分别为 API、Web、PostgreSQL、Meilisearch、MinIO、Grafana、Prometheus；并非七份相同应用镜像。Grafana/Prometheus 是不同职责的监控组合，理论上可外置。
- [x] Docker 当前运行 43 个容器、23 个 image ID，存在多套开发/E2E/审计/候选栈重复运行；相同 image ID 的多个容器共用镜像层。未停止/清理任何容器。
- [x] 只读取 API 的非敏感 `Storage__Provider` 值为 `r2`，同时 MinIO endpoint `minio` 仍配置。MinIO 因此不是当前选定的主存储路径，属于潜在可退役服务；持久卷与回退用途未核对前不移除。
- 这一澄清不改变生产 **NO-GO**；下一步应先收敛 Docker Public 网络边界，再逐项镜像来源/CVE/候选兼容验证，MinIO 是否退役另作数据保全审查。

### 2026-11-25 运行栈与 Compose 再核验

- [x] 只读重查得到 43 个运行容器、23 个唯一镜像 ID；七个长期运行的生产角色分别是 API、Web、PostgreSQL、Meilisearch、MinIO、Grafana、Prometheus，另有 `alpine:3.20` 数据保护初始化任务镜像。角色镜像用途不同，不是七份重复应用镜像；重复主要来自并行的 E2E、审计、候选及回滚容器。没有停止或清理容器/卷。
- [x] `docker compose --env-file .env.prod -f docker-compose.prod.yml config --quiet` 通过；唯一配置警告是顶层 `version` 已过时。Compose 声明 8 个服务（含初始化任务），计划 API/Web 标签分别为 `1.0.60-a73d0a6` 与 `1.0.67-061833c`；当前运行 `sakura-api`/`sakura-web` 却分别为 `candidate-r2-public-20261121-5943647-v2` 与 `1.0.58-523eeb6`。此标签差异尚未解释，不能据 Compose 文件直接部署。
- [x] 容器标签显示 API/Web 属 `sakurafilter-real` Compose project，而 PostgreSQL、MinIO、Meilisearch、Grafana、Prometheus 属 `sakura-prod`；其中 MinIO/Meilisearch 的记录工作目录为 `F:\sakurafilter-perf`，服务经 `sakura-prod_sakura-net` 互联。应先建立“目标 Compose 文件—容器—镜像 digest—数据卷”的唯一映射，再冻结候选。
- [x] 进一步核对 `scripts/deploy-prod.sh`：默认项目名明确为 `sakurafilter-real`，且注释说明 API/Web 与 PostgreSQL/Meili 原本跨 Compose project，共享外部网络，并要求更新 API 时 `--no-deps` 防止重建依赖。因此 project 标签不同本身是既定部署策略，不是重复服务或立刻需合并的错误；基础设施容器的 `working_dir=F:\sakurafilter-perf` 仍需查清其部署来源，现有脚本并未解释该目录标签。
- [x] `.env.prod` 当前指定 API `1.0.60-a73d0a6`、Web `1.0.67-061833c`，但运行容器实际分别为 `candidate-r2-public-20261121-5943647-v2` 和 `1.0.58-523eeb6`；运行容器的 Compose 标签仍指向当前仓库文件与 `.env.prod`。确认这是运行实例与当前期望标签的实际漂移，但不能仅凭现状断言历史原因；部署脚本会备份、停止 API、执行迁移并重建服务，故在查明并完成候选/迁移/回滚演练前绝不能直接运行部署脚本。
- [x] 对部署脚本第 7 步的原命令做 Compose `--dry-run`：它会从 `sakurafilter-real` 项目构建/重建 Web、Meili、MinIO、Prometheus、Grafana；其中已运行的 Meili/MinIO 来源于 `F:\sakurafilter-perf`，实际卷属于 `sakura-prod`，dry-run 显示新项目拟使用 `sakurafilter-real_meili-data`/`sakurafilter-real_minio-data`（另有同名 orphan 与网络不匹配警告）。Grafana/Prometheus 也由 `sakura-prod` 管理。dry-run 后核对原容器 ID 未变。原命令存在跨项目卷切换、监控/搜索服务重复或部分替换风险，尚未实际执行；需将部署脚本服务范围修正并回归后，才可作为安全发布工具。
- [x] 已将 `scripts/deploy-prod.sh` 常规更新范围收窄为仅更新 `web`，避免从 `sakurafilter-real` 项目重建由 `sakura-prod` 项目及其命名卷管理的数据库/搜索/对象存储/监控服务。新增 `scripts/test-deploy-prod-scope.ps1`：先在旧命令上验证失败（RED），修改后通过（GREEN）；Git Bash `-n` 语法检查通过。
- [x] 对修正后的 Web-only 命令再次 Compose `--dry-run`：只计划重建 `sakura-web`，没有计划替换其他服务；dry-run 前后 API/Web/PG/MinIO/Meili/Grafana/Prometheus 原容器 ID 与镜像均未改变。Compose 仍提示旧 orphan/network/项目卷警告，但 dry-run 未执行服务变更；本轮未运行生产部署脚本。
- [x] 重新检查 Windows 网络边界：WLAN 仍为 Public，Public 默认入站为 Block，但 Docker Desktop Backend 的 TCP/UDP Public Allow 规则仍为远端 Any、任意端口；不能用默认 Block 抵消显式 Allow。当前 PowerShell 进程非管理员，未尝试修改厂商规则或提权绕过；边界仍待管理员策略处理与实测。
- [x] Registry 连通性只读探测：GHCR 与 Quay 返回未认证 API 的预期 HTTP 401，表示 registry 端点可达；Docker Hub IPv4 请求被 reset。未认证、未拉取、未验证候选仓库/manifest digest，不能因此认为镜像官方来源已闭环。
- [x] 源码确认 `Storage:Provider=r2` 会以 Cloudflare S3 endpoint 建立 `MinioStorage` 客户端；`sakura-api` 当前实际 provider 为 `r2`。MinIO 虽在同一网络并保有 `sakura-prod_minio-data` 卷，但不能因此判定可删除；须先核对桶/对象、数据库图片引用、备份及回退消费者。
- [ ] Docker Hub 官方 manifest 查询及无认证 IPv4 `/v2/` 探测均超时，本机也没有 Meili 1.57/Grafana 13/Prometheus 3 这些候选 tag；镜像来源/digest 尚未独立核实，暂不做拉取或升级。
- [ ] **下一执行顺序：** 1) 由管理员通过受支持的防火墙/网络策略收窄 Docker Public 入站，并验证 localhost、所需 LAN 与不可信外网；2) 查明 `F:\sakurafilter-perf` 旧 Compose、卷归属及 API/Web tag 漂移的历史来源，明确唯一生产编排责任；3) 从可达的可信 registry 取得候选镜像官方来源与 digest，再做隔离兼容回归（Docker Hub 当前连接异常，不能用未经核验的镜像代理代替来源证明）；4) MinIO 数据与消费者核查后再决定保留或退役；5) 补齐独立 R2、备份恢复、凭据轮换、回滚和发布窗口证据。Compose orphan/network 警告未被解释且最终候选未冻结前不运行生产部署脚本；任何门槛未闭环均保持生产 **NO-GO**。
- 本次只读核查未变更容器、镜像标签、网络、防火墙、数据卷、数据库、R2、凭据或 Cloudflare 设置；未提交代码。

### 2026-11-25 MinIO/Meilisearch 依赖归属复核

- [x] API 运行配置包含 `MeiliSearch__Endpoint=http://meilisearch:7700`、索引 `products_v3`；Meilisearch health 正常，`products` 与 `products_v3` 均有 48,733 个文档且当前未索引。因此 Meilisearch 是当前生产搜索依赖，不能作为遗留服务退役。
- [x] MinIO health 正常，专用 `sakurafilter` 桶仍有 3 个对象、总计约 16 KB；生产 PostgreSQL 两张图片表当前均为 0。对象可能是历史数据或回退链路残留，现行 API provider 虽为 R2，仍不能删除 MinIO 卷；需要对象归属、备份和回退决策。
- [x] `F:\sakurafilter-perf\docker-compose.prod.yml` 是旧编排：使用非外部 `sakura-net`、固定 `sakurafilter-api:1.0.0`/`sakurafilter-web:1.0.0`，并声明同名 PG/Meili/MinIO 卷；它解释了基础设施容器的历史工作目录标签，但不能作为当前发布配置，也不能直接在该目录执行 `up`。
- [x] 用当前数据库字段核对 MinIO 3 个对象 key：`products/primary/06202/06202-1.jpg`、`330083836-1.jpg`、`MD-453-1.jpg` 均未在 `public.products.image_key`、`public.product_images` 或 `catalog.oem_product_images` 中找到对应引用；这证明它们当前是未引用历史对象，但不等于可以立即删除，仍需备份/保留期限和回退责任确认。
- [x] 对当前 API-only Compose `--dry-run` 复核：只计划重建 `sakura-api`，没有计划替换 PostgreSQL、Meili、MinIO 或监控服务；仍有旧项目卷/orphan/network 警告，说明部署前必须显式确认外部网络与卷归属。
- [ ] 下一步是由管理员收窄 Docker Public 入站；明确当前仓库为唯一生产编排并封存旧 perf 编排；解释 API/Web tag 漂移并冻结带 revision 的候选；完成可信 registry 来源、MinIO 对象归属、独立 R2、备份恢复、凭据轮换、回滚和发布窗口证据。上述门槛完成前保持生产 **NO-GO**。

### 2026-11-25 生产入口与残留 Compose 栈拓扑核验

- [x] 通过 Docker inspect、network inspect 和 `sakura-api` 容器内只读 DNS 查询确认：生产 API/Web 位于 `sakura-prod_sakura-net`，API 解析的 `postgres`、`meilisearch`、`minio` 分别是 `sakura-postgres`、`sakura-meili`、`sakura-minio`；同机 `sakurafilter-real-*` 位于独立 `sakurafilter-real_default`，不承担生产入口依赖。
- [x] 将完整映射记录在 `docs/superpowers/evidence/2026-11-25-production-compose-topology.md`；本轮未停止、重启、删除、部署容器，也未修改卷、数据库、R2、网络或凭据。
- [ ] API/Web 运行标签仍与 `.env.prod` 期望标签漂移，且运行镜像缺少 OCI revision；需冻结带 revision 的候选并完成隔离兼容回归后，才能进入发布窗口。

### 2026-11-25 非生产端口绑定收窄

- [x] 开发 Compose 的 API、前端、MinIO、Meilisearch、Grafana 端口改为 loopback；开发 PostgreSQL 删除宿主 `5432` 映射，避免与 Windows PostgreSQL 18 服务抢占/误连。
- [x] E2E Compose 的 PostgreSQL、MinIO、Meilisearch、API、前端、Grafana 端口改为 loopback；容器间网络不变。
- [x] 新增 `scripts/test-compose-loopback-bindings.ps1`，并验证开发/E2E/生产 Compose 配置解析和 `git diff --check`。
- [ ] 本轮未重建现有容器，运行态旧端口不会自动改变；生产 Web 80/443 和管理员网络边界仍需独立策略与外部设备验证。生产继续 **NO-GO**。

### 2026-11-25 本地备份归档只读复核

- [x] 当前 `_backups/sakurafilter_20261124_144011.dump` 大小 233,589,159 字节，SHA-256 与 2026-11-24 完整恢复验证记录一致；使用 `postgres:16-alpine pg_restore -l` 只读解析成功，429 项。
- [ ] 该备份仍是单份同机本地副本；当前检查不证明备份调度、加密/异地故障域、成功告警、RPO/RTO，也不覆盖 R2/Meili。不要将其作为独立灾备门槛已通过的证据。

### 2026-11-25 镜像来源与备份保护检查

- [ ] Docker Hub 官方 Meilisearch 1.57.0、Grafana 13.3.1、Prometheus 3.16.0 manifest 请求均因 `registry-1.docker.io:443` 超时失败；未取得官方 digest，未拉取镜像。镜像来源仍未闭环。
- [ ] F: BitLocker 状态查询被拒绝；备份 ACL 允许 `Authenticated Users` 修改、`Users` 读取；按任务名/路径未发现 SakuraFilter/PostgreSQL 备份计划任务。静态加密、最小权限和自动调度均未证实。
- [x] 只读结果已记录于 `docs/superpowers/evidence/2026-11-25-registry-and-backup-protection-check.md`；没有变更镜像、备份、ACL、BitLocker、计划任务或生产服务。
- [ ] 需从可达可信 registry 取得并记录 manifest digest；由管理员核验 F: 加密、收窄备份 ACL，并在业务负责人确定 RPO/RTO 后配置调度/告警及独立故障域副本。生产继续 **NO-GO**。

### 2026-11-25 生产 TLS 与 R2 公共 endpoint 复核

- [x] 当前 443 证书为自签名 `CN=sakurafilter.local`，无 SAN；有效期至 2027-08-22，但 localhost/LAN 地址都出现名称不匹配及不受信任根，正常客户端 HTTPS 握手失败。
- [x] `sakura-api` 的 `R2__PublicEndpoint` 配置键存在但值为空；未输出 endpoint/凭据，也未对正式桶写对象。
- [x] 只读证据见 `docs/superpowers/evidence/2026-11-25-production-tls-r2-check.md`；无证书/容器/防火墙/生产数据变更。
- [ ] 生产 TLS 需域名与受信 CA/SAN 完整链；R2 直出需公开 endpoint 或 CDN 域名并用独立测试对象完成读写链路验收。当前没有公网域名和独立 R2 测试资源，生产保持 **NO-GO**。

### 2026-11-25 宿主端口暴露矩阵只读核验

- [x] 正式 Web 80/443 在所有网卡监听且从 WLAN 地址 `10.0.0.187` 获得 200；正式 Grafana 3100 与 Prometheus 9090 绑定 loopback，9090 的 LAN TCP 探测被拒绝、loopback health 200。
- [x] 发现开发 API 5148、开发 Grafana 3000 绑定所有网卡，LAN 地址 HTTP 探测均返回 200；同时 Windows PostgreSQL 18 服务持有 `0.0.0.0:5432` listener，Docker 开发 PG 也声明同端口映射，LAN TCP connect 成功。这里只证明本机 LAN 地址上的连接路径，不证明外部设备/公网可达或数据库认证成功。
- [x] 证据记录在 `docs/superpowers/evidence/2026-11-25-host-port-exposure-check.md`。未更改防火墙、容器、Windows 服务或数据。
- [ ] 生产上线仍需在管理员支持的网络策略下收窄 Docker Public 入站、限制开发/审计栈监听范围，并用另一台设备验证 localhost/LAN/不可信外网；厘清 Windows PostgreSQL 18 与 Docker PG 的端口冲突/误连。确认前保持生产 **NO-GO**。

### 2026-11-26 生产公开 OEM 分隔符搜索回归

- [x] 正式只读 API 探测发现 `SH56212`、`SH 56212`、`SH-56212` 分别返回 87、5、1000 项；连字符输入会落入过宽的 Meilisearch typo 命中。
- [x] 修复只在 PostgreSQL 精确 OEM 补位已确认命中时将带分隔符的编号规范化后交给 Meilisearch；无 OEM 命中的普通含数字短语保持原样。新增三种写法一致性和普通短语保真回归。
- [x] `SakuraFilter.Api.Tests`（隔离 PG 集成开启）821/821 通过；`SakuraFilter.Etl.Tests` 75/75 通过；完整 solution 构建 0 警告/0 错误；部署范围、非生产端口绑定回归通过；CodeGraph 已刷新且 fresh。
- [x] 证据记录在 `docs/superpowers/evidence/2026-11-26-production-oem-separator-search-regression.md`。生产 API/Web 当前仍是旧运行镜像，未部署本次修复。
- [ ] 生产仍 **NO-GO**：待冻结包含本修复的干净源码 revision 和不可变候选镜像，隔离验证候选后再安排受控生产验收；受信 TLS、网络边界、独立 R2、备份/恢复和回滚等既有门槛仍未关闭。

### 2026-11-26 官方 Registry 来源复核

- [x] 对官方 Meilisearch 1.57.0、Grafana 13.3.1、Prometheus 3.16.0 镜像执行只读 manifest 查询；三者均因连接 `registry-1.docker.io:443` 超时而未得到 manifest/digest，未拉取镜像。
- [x] 系统 DNS 及显式指定 `1.1.1.1`/`8.8.8.8` 对 `registry-1.docker.io` 均返回 Meta 网段地址；Cloudflare DoH TLS 连接失败。记录为 DNS/网络路径异常，不猜测故障归属，不修改网络配置。
- [x] 后续只读检查确认 Docker daemon 配置了 `https://docker.m.daocloud.io/` Registry mirror；该配置可解释本地镜像的 Daocloud digest 别名，但代理转发/缓存不构成官方来源、签名或官方 manifest digest 证明。
- [x] 11 月 26 日后续复测中，Windows 系统与显式 `1.1.1.1` 查询返回 A=`74.86.228.110`、AAAA=`2001::c085:4dbd`；Docker Buildx 查询 Meilisearch manifest 仍尝试连接 `2a03:2880:…` 并超时，Windows IPv4 `/v2/` 请求也超时。说明主机与 BuildKit 的解析/网络表现不一致，故障归属未确定。
- [x] `default` 与 `desktop-linux` 两个 Docker builder 均复现官方 manifest 连接超时，BuildKit 尝试的 IPv6 均属于 Meta 网段；本轮没有切换全局 Docker context 或改动 DNS/网络配置。
- [x] 分层复测发现系统 DNS、显式 `1.1.1.1` 与 `8.8.8.8` 均返回相同的 Meta A=`31.13.90.33` 和 Teredo 前缀 AAAA=`2001::6ca0:a92e`；固定 DoH IP 访问 Google/Cloudflare 443 均超时，Windows/Docker 代理均未设置。证据表明 DNS/HTTPS 出口路径异常，但不能确定网络设备归属。
- [x] 用户切换网络后复测，系统及指定 `1.1.1.1`/`8.8.8.8` 仍得到 A=`154.85.102.32`（未能通过可信 DoH 验证归属）和 Meta 网段 AAAA=`2a03:2880:f10f:83:face:b00c:0:25de`；Docker Hub IPv4 `/v2/` 及 BuildKit manifest 请求仍超时，官方来源验证依旧未通过。
- [x] Docker Hub 并非所有候选的唯一官方来源：Prometheus `v3.16.0` 官方 GitHub README 明确支持 Quay；Quay manifest index digest 为 `sha256:9332054523223e2ddc18d8101799d54a4a8d823b030c53216f063a6c117773cd`，Linux/amd64 digest 为 `sha256:89c1a644817e9ad70fa2af76c84898e327c1de7063735f962e8313b1e28672c3`。这可供隔离候选使用，尚未拉取或验证兼容性。
- [ ] 当前 Daocloud 本地 Prometheus `latest` digest `sha256:e04987641b57704f408e31f6373ba4138ecf27cb4a165d24aabb6c38fddd0f06` 与 Quay index/amd64 digest 不同，不能认为是同一候选；Meilisearch/Grafana 的本地代理镜像也仍未完成来源证明。GHCR 返回 403、Grafana Quay 返回 401、Docker Hub tags API 超时，仅代表当前无法取证，不说明镜像不存在。
- [x] Trivy 0.76.2 漏洞数据库从 `ghcr.io/aquasecurity/trivy-db:2` 更新至 2026-11-26；扫描官方 Quay Prometheus Linux/amd64 digest `sha256:89c1a644817e9ad70fa2af76c84898e327c1de7063735f962e8313b1e28672c3`，`bin/prometheus`/`bin/promtool` 有相同 4 项 Go 漏洞（唯一项：1 High、2 Medium、1 Unknown、0 Critical）。High 为 `CVE-2026-78661`，x/net v0.61.0，修复版 0.62.0；NVD CVSS 7.5。该版本仍为 Prometheus 最新官方 release v3.16.0，故候选需先评估利用路径/等修复版，暂不采用。
- [x] 证据记录于 `docs/superpowers/evidence/2026-11-26-registry-dns-resolution-check.md`。
- [ ] Prometheus 已有官方 Quay 来源，但 v3.16.0 当前扫描存在 High CVE，需先做利用路径评估并取得修复版/风险结论，再完成隔离兼容测试；Meilisearch/Grafana 仍需发布者认可的 registry、签名/证明或可信 digest，并逐项对照本地镜像。Docker Hub 网络路径仍异常；候选来源、安全与兼容性闭环前不冻结/部署，生产继续 **NO-GO**。

### 2026-11-26 生产运行态复核

- [x] `/health/ready` 仍返回 200；443 证书仍无 SAN 且为自签名 `CN=sakurafilter.local`，localhost 客户端验证继续报名称不匹配/不受信任根。
- [x] API `R2__PublicEndpoint` 仍为空；生产 API/Web 仍运行旧 tag 且缺少 OCI revision；基础设施本地 RepoDigest 同时存在官方命名和 Daocloud 别名，不能仅凭本机 digest 证明官方来源。
- [x] 证据记录于 `docs/superpowers/evidence/2026-11-26-production-runtime-recheck.md`。
- [ ] DNS/Registry、受信 TLS、R2 独立公开 endpoint、干净 revision/镜像来源、网络边界、备份与回滚等门槛未关闭，生产保持 **NO-GO**。

### 2026-11-27 本机运行镜像漏洞复扫

- [x] Trivy 0.76.2 漏洞库经 GHCR 更新至 2026-11-27；只读扫描本机当前运行的七个服务镜像并记录本地 image ID。API 候选镜像严重/高危为 0；运行 Web、PostgreSQL、Meilisearch、MinIO、Grafana、Prometheus 镜像均有严重/高危命中。严重/高危命中尚未逐项完成人工可达性与缓解审查。
- [x] `docker port` 只读复核：Web 80/443 为全接口映射；Grafana 3100、Prometheus 9090 仅 loopback；API、PostgreSQL、Meilisearch、MinIO 无宿主端口映射。该结果不代表公网/外部设备可达性已验证。
- [x] Docker Hub manifest 查询仍超时；Quay Prometheus `v3.16.0` manifest 可读，但与本机运行的 Prometheus `v2.55.0` 不同，未拉取或升级。
- [x] 详细扫描器版本、漏洞库日期、镜像 ID、发现数量和边界记录于 `docs/superpowers/evidence/2026-11-27-running-image-vulnerability-rescan.md`。
- [ ] 对严重/高危项核对受影响二进制、功能配置、网络可达性、修复版本及缓解措施；先冻结干净 API/Web 候选并隔离回归，不在本轮修改或替换运行镜像。漏洞风险、镜像来源、TLS、R2、备份/回滚等门槛未关闭，生产继续 **NO-GO**。
