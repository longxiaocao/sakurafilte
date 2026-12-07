# SakuraFilter 生产上线执行清单

> 本清单细化既有生产上线计划；按顺序执行并保留证据。未经确认不修改生产容器、数据库、R2、凭据或网络策略。

**目标：** 逐项解除 SakuraFilter 生产上线阻塞，并以可复核证据作出 GO/NO-GO 决定。

**依据：** `docs/superpowers/plans/2026-11-15-production-go-live-plan.md` 及逐日证据目录。

## 安全边界

- 保留当前未提交/未跟踪变更；未经单独授权不清理、覆盖、提交或发布。
- 禁止对正式 R2 桶写入探针；仅允许独立测试桶/凭据。
- 禁止在本清单完成候选验收前替换正式容器、迁移生产数据或轮换凭据。
- 不输出任何密钥、JWT、连接字符串或 `.env.prod` 内容。
- 每个阻塞必须记录证据、责任方和解除条件；外部条件未满足时继续其他独立只读/隔离工作。

## 顺序与退出条件

### 1. 运行基线和候选输入冻结

- [x] 记录生产 API/Web/基础设施容器的 image ID、tag、revision 标签、Compose 项目/配置来源、端口绑定和健康状态；不读取环境变量值。证据：`2026-11-30-production-runtime-baseline.md`。
- [x] 运行生产部署范围、Compose 端口绑定和 Nginx MinIO DNS 行为回归；发现并修复测试脚本缺少 Nginx 就绪等待造成的首请求竞态。证据：`2026-11-30-production-runtime-baseline.md`。
- [ ] 审阅所有现存工作区差异，分类为本次候选、历史/无关、需产品确认；不暂存或提交。
- [ ] 解决服务 Compose 来源不一致，确认唯一权威部署文件；不得读取未授权的其他工作区配置。
- **退出条件：** 源码 revision、不可变镜像 digest、每个服务的权威配置来源都可唯一追溯。

### 2. 运行镜像漏洞逐项风险评审

- [ ] 按精确运行 image ID 汇总 CRITICAL/HIGH CVE、包/二进制、版本、修复版本、漏洞前提及是否启用。
- [ ] 结合实际监听端口、容器网络、功能配置评估可达性和缓解；将“扫描命中”与“可利用”分开。
- [ ] 对可修复镜像建立隔离升级候选；对无修复项记录缓解、责任人和复查日期。
- [x] 源码梳理 MinioStorage/API/CLI 的 S3 操作，在无卷临时 MinIO 验证精确桶策略；删除 CLI 在 MinIO/R2/OSS 凭据缺失时的默认凭据行为，回归测试覆盖三种 provider。证据：`2026-11-30-object-storage-iam-validation.md`。
- [x] 对 Prometheus 3.16.0 唯一 High `CVE-2026-78661` 核对 Trivy 镜像、上游 release 和 `go.mod`：3.16.0 仍使用受影响的 `golang.org/x/net v0.61.0`，扫描器给出修复版 `v0.62.0`；NVD 描述为 HTML parser 的 O(n²) 拒绝服务，但当前没有证明该 parser 在 Prometheus 暴露路径上可达，因此保持 finding 未关闭。证据：`2026-12-03-prometheus-cve-2026-78661-triage.md`。
- [x] 对 Meilisearch 1.57.0 三个 High finding 核对漏洞前提、已记录的动态链接关系，并在 `--network none` 临时容器检查实际进程：两个 OpenSSL QUIC 路径未在 Meili 主程序动态链接路径中，BusyBox finding 所需 OpenRC/httpd 进程未运行；仅得出“当前候选配置未发现可达路径”，包级 finding 仍保留，镜像变更需重评。证据：`2026-12-03-meilisearch-candidate-high-cve-applicability.md`。
- **退出条件：** 每个 Critical/High 有处置结论；任何可达且无缓解的高风险项维持 NO-GO。

### 3. 干净候选构建与隔离完整回归

- [ ] 在不覆盖工作区改动的前提下审查候选差异；确定明确源码 revision 后生成带 OCI revision 的 API/Web 镜像并固定 digest。
- [ ] 在独立 Compose 项目/网络/卷中恢复隔离数据库备份；禁止复用正式卷、正式对象桶和生产容器。
- [ ] 执行 API、前端、契约、集成、浏览器矩阵；覆盖 OEM 分隔符、批量/单查、详情上下文、后台筛选联想/尺寸/分页/字典启停、图片错误态、窄屏及控制台错误。
- [ ] 对 Meilisearch 重建按真实恢复副本规模计时，并验证旧版回滚路径。
- [x] 对 Meilisearch 1.57.0 执行空白隔离命名卷上的 create/write/search、容器重建和持久性验证；不替代真实数据恢复、1.12 索引升级兼容或回滚演练。证据：`2026-12-03-meilisearch-1.57-ephemeral-persistence.md`。
- **退出条件：** 候选 digest 与测试报告绑定；所有失败修复并回归，数据基线无非预期差异。

### 4. 存储、TLS、网络和备份/恢复门槛

- [ ] 获取独立 R2 测试桶/前缀及专用凭据，验证 PUT/HEAD/GET/DELETE 与公开 URL；没有独立资源时保留阻塞，不触碰生产桶。
- [ ] 获取生产域名和受信 TLS 证书，验证证书链、SAN、HTTPS 与反向代理。
- [ ] 验证外部网络边界；Grafana/Prometheus 保持管理面限制，确认数据库/搜索/对象存储不可从非受信网络访问。
- [ ] 在隔离环境完成备份恢复与 RTO 计时；核对调度、告警、访问控制、静态加密和独立故障域备份。
- **退出条件：** R2、受信 TLS、网络边界和可恢复备份均有实测证据及明确责任人。

### 5. 发布演练、审批与最终判定

- [ ] 演练 API/Web 版本回滚、Meilisearch 从 PostgreSQL 重建、数据库兼容边界和 R2 对象保留策略。
- [ ] 生成发布单：digest、备份标识、部署/验证/回滚命令、错误率/健康阈值、值守人和时间窗。
- [ ] 仅在负责人确认窗口和停止/回滚授权后执行受控生产发布；发布前再次核对运行基线。
- [ ] 发布后执行只读业务验收和观察期，全部通过才记录 GO；任一关键门槛失败则停止并回滚。
- **退出条件：** 所有 Go 门槛证据闭环；否则保留 NO-GO，并列出具体解除条件，不以计划或本机健康冒充生产就绪。

### 2026-12-04 当前及候选镜像新鲜漏洞库复扫

- [x] Trivy 0.76.2 使用有效数据库（`UpdatedAt=2026-12-04T01:13:19Z`）按 Image ID 复扫当前七个运行镜像，并扫描本机已有 API/Web/Grafana/Prometheus/Meilisearch/PostgreSQL 候选；JSON 与 image ID 汇总见 `docs/superpowers/evidence/2026-12-04-candidate-image-refresh-scan.md`。
- [x] 当前运行 API 为 0 Critical/High。当前运行 Web 为 3/77、PostgreSQL16 为 1/70、Meilisearch 为 2/21、MinIO 为 9/127、Grafana 为 9/137、Prometheus 为 4/112（Critical/High package finding）；不得将这些 package 命中数直接作为可利用漏洞数量。
- [x] 本地 API 旧 HEAD 候选及 dirty Web 候选扫描均为 0 Critical/High；但 API 未含当前工作区改动，Web 标有 `-dirty-20261203`，二者不是同一可发布源码候选。
- [x] Grafana 13.3.2 候选仍有 23 High（11 CVE）；Prometheus 3.16.0 有 2 High（1 CVE，`CVE-2026-78661`）；Meilisearch 1.57.0 有 7 High（3 CVE）；本地 PostgreSQL18 有 1 Critical/39 High，Critical 命中 gosu 内 Go stdlib。候选均未通过来源、全量安全风险和生产兼容验收。
- [ ] 当前工作区共有 76 项变更/新增路径，仍需审查并分类，之后才能决定候选源码快照；保留所有现有改动，不提交、不清理。
- [ ] MinIO 没有可信修复候选；独立 R2、TLS/外部网络边界、隔离真实数据恢复、回滚/备份和凭据轮换等门槛仍未闭环。生产保持 **NO-GO**。

### 2026-12-04 OEM 目录比较与浏览器返回回归

- [x] 在 `PublicOemCatalogSearchIntegrationTests` 中补充人工产品名覆盖值的比较接口断言；在隔离 `sakurafilter_int_tests` 上运行该集成测试类，7 项通过，测试夹具清理后目录产品数回到 0。
- [x] 新增 `frontend/tests/e2e/public-search-detail-back.spec.ts`：浏览器从高级搜索结果进入 SEO 详情，再执行真实浏览器返回，验证筛选 URL、输入值和结果行恢复；使用浏览器内 API stub，Playwright Chromium 1/1 通过，无页面异常。
- [x] 前端 `vue-tsc`、生产构建、`npm run lint`、新增 E2E 文件独立 TypeScript 检查通过；相关目录比较单测 8/8 通过。
- [ ] 该 E2E 尚未代替绑定真实候选 API/数据库的完整浏览器矩阵；候选镜像来源、差异分类和完整隔离数据演练仍未完成。
- [ ] 当前 ESLint 项目配置只覆盖 `src`，直接对 `tests/e2e` 文件运行 ESLint 会因文件不属于配置的 TypeScript project 报配置错误；未扩大 lint 范围或改动仓库配置。
