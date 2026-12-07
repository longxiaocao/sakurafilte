# 2026-11-17 候选浏览器回归与镜像扫描

## 隔离边界

- 当前工作区 HEAD：`59436475a081636b8fb58b9a4bc3853547526f9d`；工作区存在未提交的 API 项目文件、E2E 用例和生产准备文档改动。本次候选不得标记为来自纯净提交的冻结产物。
- 候选 API：`sakurafilter-api:candidate-665d8c4abdeb-secfix-20261117`，image ID `sha256:bcbafe81e1f3a57b166a75a63af3bbecd412aad8f8f6cb76567610aaed501a8d`。容器仅连接隔离恢复库 `sakurafilter_candidate_20261117`、隔离 Meilisearch 与隔离网络；未连接生产网络/数据库。
- 候选 Web：`sakurafilter-web:candidate-665d8c4abdeb-secfix-20261117`，image ID `sha256:9172f4ba20aa14431616c2881b09add4bd9abcc0294d69f5e359151fab10d702`。loopback 端口 `58084/58444`，使用一次性本地 TLS 证书；候选网络使用无宿主端口、无持久卷的临时 MinIO 仅提供 Nginx upstream DNS。
- 未启动/替换正式 API 或 Web，未向生产数据库或对象存储发起写入。浏览器中的管理员写操作均未执行。

## 修正 E2E 数据假设

`real-search-compare.spec.ts` 原来固定搜索英文 `filter`，这是旧演示数据集假设。候选恢复库中 `filter` 返回空结果；精确查询 `SH56212` 返回 1 条真实记录，详情响应的 OEM、规格、交叉引用与机型应用数据完整。将用例改为使用已验证的 `SH56212` 默认值，并支持 `E2E_SEARCH_TERM` 覆盖不同数据集。用例仍通过浏览器实际提交查询，不 mock 搜索接口。

首次候选浏览器运行：第一条因 `filter` 无结果而超时，serial 后续 5 条跳过。改为候选数据中真实存在的 OEM 后重跑 6/6 通过；再次使用 `E2E_SEARCH_TERM=SH-56212` 做分隔符回归，6/6 通过。完整链覆盖真实聚合搜索、SEO 详情、加入对比、刷新后列顺序、差异高亮、清空和 sessionStorage 清理。

## 浏览器回归结果

- `real-search-compare.spec.ts`，候选 HTTPS Web → 候选 API：6/6；真实 `SH56212`。
- 同一 spec，`E2E_SEARCH_TERM=SH-56212`：6/6；验证分隔符写法。
- 收尾时有一次命令未重新设置 `BASE_URL`/`BACKEND_URL`，Playwright 落到默认本地开发端口，因该栈不含本轮恢复数据而失败；立即显式指定候选地址后再次 6/6。该次结果不计候选回归，但作为测试命令配置疏漏保留记录。
- `public-search-flow.spec.ts`、`public-batch-results.spec.ts`、`admin-products-advanced-filter.spec.ts`：14/14。含 mock 服务故障态、批量命中/未匹配、快捷新建表单、筛选联想、D4/H4 参数提交、窄屏布局；这些 mock 用例不作为真实后端写流程证据。
- `admin-module-regression.spec.ts`：5/5。候选恢复库真实管理员单次登录并复用 JWT，串行只读覆盖核心产品/目录、字典与排序、ETL/运维/告警/用户/帮助路由、高级筛选及 MR.1 空状态。使用用户之前提供的管理员凭据；未将凭据写入仓库或命令输出。
- 初次管理员登录使用生产容器中的初始化密码环境值，候选恢复库返回 401；改用已提供的现行管理员凭据后成功。未重置账号或改动候选/生产认证数据。

## Trivy 扫描

- Trivy `0.76.2`，独立缓存目录 `F:\sakura-trivy-cache-20261117`。默认 `mirror.gcr.io` 连接超时；显式使用 `ghcr.io/aquasecurity/trivy-db:2` 下载成功。
- 漏洞库 version `2`，`UpdatedAt=2026-11-16T18:50:18Z`，`NextUpdate=2026-11-17T18:50:18Z`，下载时间 `2026-11-16T23:20:19Z`（UTC）。本轮扫描时间 `2026-11-16T23:20:38Z` 起，数据库当时未过期。
- API 新扫描结果：Alpine OS 包及 3 份 .NET deps 清单均为 0 漏洞。JSON：`trivy-api-candidate-20261117-fresh.json`。
- Web 新扫描结果：Alpine OS 包 0 漏洞；镜像未发现语言依赖清单。JSON：`trivy-web-candidate-20261117-fresh.json`。
- 该扫描只覆盖镜像 OS 包和可识别的 .NET 运行时清单；不代表运行时配置、基础服务镜像、外部暴露面或 R2 风险已验收。

## 未闭合门槛

- API/Web 镜像均未带 `org.opencontainers.image.revision` label。API/Web Dockerfile 目前没有 revision label 注入；当前源码工作区 dirty。需要先审查并形成可追溯源码提交/构建定义，再重建候选并重新扫描/验收。
- 候选 API 仍使用 MinIO 和测试密钥，不等价于正式 R2 配置；尚无可安全使用的独立 R2 测试 bucket/prefix/专用凭据，因此本轮没有对任何 R2 bucket 执行 HEAD/GET/PUT/DELETE。
- 尚未完成候选/生产 Compose 全量差异闭合、3100/9090 外部可达性确认、MinIO 消费者判断、完整管理员写功能隔离验收、上一版镜像回滚演练及发布负责人/窗口/阈值确认。
- 当前仍为 **NO-GO**；不部署、不清理用户改动、不提交。

## 2026-11-17 干净提交候选复建与复验

- 旧 `candidate-665d8c4abdeb-secfix-20261117` 候选并非当前 HEAD：提交 `665d8c4` 到 `59436475a081` 之间 API/OEM 管理、前端产品管理和 Docker 构建文件有 9 个运行时文件变化（260 行增加、74 行删除）。旧候选之前的结果不作为当前 HEAD 验收证据。
- 从提交 `59436475a081636b8fb58b9a4bc3853547526f9d` 的 Git archive 建立干净源码目录 `F:\sakura-candidate-src-59436475-20261117`，没有纳入工作区 dirty 文件。候选 API digest `sha256:51fa7174602d15ae1d1b347721580121789570bef07deb37b7700b81792e4eee`，Web digest `sha256:2dc2e3dff6b796762ef1d9fee2b9c69024de3fbf7f39b8345dc4c2e7bb6b1e8b`；两者均带 OCI revision `59436475a081636b8fb58b9a4bc3853547526f9d`。未覆盖既有镜像 tag。
- 新候选 API/Web 以独立容器启动，端口仅绑定 `127.0.0.1:55161`、`127.0.0.1:58085/58445`；API readiness 检查 PostgreSQL、Meili、fallback、后台服务全 healthy；Web readiness 200。候选使用隔离恢复 PG 和测试 Meili，未接生产网络/数据库/R2；旧候选 API 曾以全接口 `55160` 暴露，完成新候选回归后已停止旧 API 容器，保留容器、镜像和日志；`55160` 端口探测失败确认已关闭。
- 新候选浏览器回归：真实搜索→详情→加入对比→比较列顺序/差异/清空 `6/6`（SH56212）；公开搜索/错误状态/批量查询/高级筛选/窄屏 `14/14`；管理员单次登录、复用 JWT 的只读后台模块矩阵 `5/5`。首轮有一次管理员矩阵漏传现行候选密码而 401，显式传入用户现行凭据后 `5/5`；没有重置账号。第一次跨测试运行发现加入对比立即读取列数的竞态；用例改为等待列数到 1，同一完整串行 spec 随后 `6/6`。E2E 用例源仍有用户未提交的数据集适配改动，本轮仅再加该异步等待断言；均不进入候选镜像。
- 干净源码 npm 安装后 `npm run build`、`npm run type-check`、`npm run lint` 通过；Vitest unit/contract 为 28 文件、293 项通过。后端容器 Release publish 成功；`dotnet test ... --filter 'FullyQualifiedName!~Integration'` 721/721 通过。无筛选的首次测试由集成测试安全护栏因缺少 `PG_TEST_CONNECTION_STRING` 拒绝，未运行集成测试，更未触碰数据库；编译存在既有 nullable/async 警告。
- Trivy `0.76.2` 使用独立缓存及仍在有效期内的 DB v2（UpdatedAt `2026-11-16 07:10:39 UTC`、NextUpdate `2026-11-17 07:10:39 UTC`）；扫描时间 `2026-11-17 00:03 UTC`。API Alpine/.NET 三份清单 0 漏洞，Web Alpine OS 包 0 漏洞。报告：`trivy-api-candidate-59436475a081-20261117.json`、`trivy-web-candidate-59436475a081-20261117.json`。该结果仅适用于上述 digest/扫描器与数据库时间，不替代运行时配置及辅助服务评估。
- MinIO 不能按“无消费者”处理：正式 Nginx 的 `/media/` 仍代理到 `minio:9000`；后台存储连通性测试端点也会创建 MinIO SDK 客户端。正式 API provider 为 R2 不会关闭这两条实际配置/代码路径。尚未在隔离 R2 bucket/prefix 上验证正式等价存储。
- 正式 Grafana/Prometheus Docker 端口继续绑定所有接口 `3100/9090`。本机防火墙 profile 虽启用，但默认动作未显式配置，读取到的规则未确认这些端口从非管理网络不可达；本轮没有外网受控探测条件，也未更改生产防火墙。该项保持 NO-GO。
- 本轮没有生产部署、生产数据写入、提交或用户文件清理。完整源码构建、测试、镜像 digest 及剩余门槛以本段为准。
- 额外执行旧生产镜像回滚演练：API `1.0.60-a73d0a6` 与 Web `1.0.58-523eeb6` 在隔离恢复库启动，旧 API readiness healthy，旧 Web 在挂载生产同款 Nginx/安全头配置后 `/health/ready` 为 200。旧版真实搜索 E2E 首步失败：对 `SH56212` 返回 0 条，完整链未通过。只读 SQL 确认恢复库 `public.products` 的 ID 41700 为 `SH 56212`、MR.1 为空；同环境新 API 对该查询返回 1 条。源码差异显示旧版 `MeiliSearchProvider` 精确补位曾丢弃 MR.1 空记录，该过滤在 `33ac30a` 移除。此差异与失败一致；由于没有生产 Meili 的隔离快照，不能断言生产索引完全相同，也不能将回滚标为通过。旧版 Web 首次启动缺安全头配置片段的失败容器和日志保留；修正挂载后的 Web 演练容器运行于 loopback。
- 回滚策略需增加数据库/搜索兼容决策：在不重新填充 MR.1 的前提下证明旧 API 对当前数据和对应 Meili 索引可用，或明确回滚仅可通过恢复与应用版本配套的数据库及搜索快照完成，并演练该恢复边界。该项维持 **NO-GO**。

## 2026-11-17 持续验收补充：后端集成回归

- 集成测试此前因缺少 `PG_TEST_CONNECTION_STRING` 未执行。本轮创建全新临时 PostgreSQL 16 容器，仅绑定 loopback、数据库名严格为 `sakurafilter_int_tests`；先执行 EF migrations，再执行 `backend/migrations/*.sql`，没有连接或修改任何生产/开发数据库。
- 首轮临时 PG 使用默认 `fsync`，xUnit 多 collection 并发清库时 `pg_stat_activity` 显示 `TRUNCATE` 长时间等待 `DataFileImmediateSync`，个别测试触发 Npgsql 读流超时。针对可丢弃的测试容器重建并设置 `fsync=off`、`synchronous_commit=off`、`full_page_writes=off`，不适用于生产或持久化数据。
- 在临时实例关闭并行 collection 后，`Category=Integration` 集成组 **94/94 通过，17 秒**；随后完整 `SakuraFilter.Api.Tests` **814/814 通过，18 秒**。运行时连接串只存在于本地进程环境中，未写入仓库。
- 前端当前工作区执行 `npm run type-check`、`npm run lint`、`npx vitest run tests/unit/ tests/contract/`、`npm run build` 均退出码 0。Vitest 输出包含既有 Vue 测试环境未注册 `el-icon`/`el-button` 的 warning；未导致失败，建议后续清理测试挂载配置但不阻塞本次构建。
- 防火墙只读核验显示 Domain/Private/Public profile 均启用，默认入站动作均为 Block；Docker inspect 同时确认生产 Grafana `3100` 与 Prometheus `9090` 仍映射到 IPv4 `0.0.0.0` 和 IPv6 全接口。Windows 默认策略不能单独证明 Docker 转发及外部路由不可达，且本机没有受控外部探测证据，因此不更改规则、不把该门槛标为通过。
- 本轮移除临时测试 PostgreSQL 容器；没有改动应用源码、生产资源、候选镜像或现存用户文件；未提交、未部署。其余 R2 隔离 bucket/专用凭据、生产 Meili 配套回滚快照策略、外部端口可达性、发布窗口与回滚授权仍未闭合，生产结论仍为 **NO-GO**。
