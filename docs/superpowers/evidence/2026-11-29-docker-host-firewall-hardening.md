# 2026-11-29 Docker 主机入站端口复核与加固

## 发现

- Docker 当前有 20 个 TCP 端口绑定到 `0.0.0.0` / `::`，其中包括开发数据库、API、Meilisearch、MinIO、Grafana，以及历史 audit/browser E2E 栈。
- Windows 防火墙三个配置文件的默认入站策略均为 Block，但同时存在启用在 Public 配置文件、TCP `LocalPort=Any` 的 `Docker Desktop Backend` 和 `SakuraFilter.Api` Allow 规则。因此仅凭默认入站 Block 或“没有逐端口 Block 规则”不能证明这些 Docker 映射不可达。
- Compose 标签显示若干 E2E/audit 容器仍从 Codex worktree 路径运行；本次未停止、重建或清理任何容器，也未访问容器环境变量值。
- 当前 Docker 资源只读快照：61 个容器（43 个运行中）、226 个镜像、102 个本地卷、1307 个构建缓存记录；卷占用约 112.3 GB，构建缓存约 72.5 GB。没有执行 prune 或删除，避免误删候选、回滚或数据卷。

## 本次处理与验证

- 增加 Windows 入站 Block 规则：`SakuraFilter Docker 非公开 TCP 端口入站阻断`，适用于 Any profile，仅限 TCP。
- 规则明确覆盖当前全部 20 个通配绑定的非 Web 宿主端口：`3000,5148,53001,5432,55149,55433,56149,56433,57701,57702,58081,58082,59002,59003,59022,59023,7700,8080,9000,9001`。
- 通过 Docker inspect 实时提取通配绑定端口并与规则端口比较，`UncoveredPorts` 为空；80/443 不在阻断清单中。
- 本机 `https://localhost/health/ready` 返回 200，`http://localhost/` 返回 301；未重启任何容器。
- `scripts/test-compose-loopback-bindings.ps1` 通过：开发与 E2E Compose 当前发布端口均为 `127.0.0.1`，开发 PostgreSQL 不发布宿主端口。
- 生产 Compose 端口策略现也纳入同一脚本：只有 Web 精确公开 `80:80`、`443:443`；Grafana `127.0.0.1:3100`、Prometheus `127.0.0.1:9090`；API、PostgreSQL、Meilisearch、MinIO 和其余生产服务不得发布宿主端口。真实配置通过，内存负例确认公开 Grafana/API 映射会被拒绝。
- `scripts/test-deploy-prod-scope.ps1` 通过：应用部署脚本只更新 `web`，不会重建数据库、搜索、对象存储或监控服务。
- `scripts/test-nginx-minio-dns.ps1` 通过：GET/HEAD、写请求拒绝、桶路径隔离、URI 映射及 Docker DNS 后端重解析均符合预期；脚本创建的临时容器、网络和目录已由其 `finally` 清理。
- 未从另一台设备探测，因此仍不能声称完成异地可达性实测。

## 限制与后续

- 当前 Windows 用户不是管理员；规则由系统提升权限进程写入。后续新增 Docker 通配端口不会自动进入这条固定清单，部署或 E2E 端口映射变化后必须重新比对并更新规则。优先应让开发/E2E Compose 发布端口显式绑定 `127.0.0.1`，避免依赖主机防火墙兜底。
- 只读运行态显示 43 个容器仍在运行；其中 browser-E2E/audit 容器创建于 11 月 8–12 日，release/candidate/restore 容器创建于 11 月 14–17 日。它们仍有各自卷/候选状态，本次仅核对创建与启动时间、端口映射和资源使用，没有停容器或删卷。需要在后续先确认这些候选栈的保留责任，再做停机/归档决策。
- 生产 80/443 继续公开；本次不代表域名、受信 TLS 或生产发布已通过，整体上线状态仍为 NO-GO。
- 未修改业务容器、数据库、R2、Docker Desktop 全局 Allow 规则、凭据或 Compose 文件。

## 工具

CodeGraph（本轮结果错误路由到 `spike-test`，未采信）；PowerShell `docker inspect` / Docker CLI / Compose config / stats；Windows Defender Firewall cmdlets；`curl.exe` 本机只读健康检查；`scripts/test-compose-loopback-bindings.ps1`、`scripts/test-deploy-prod-scope.ps1`、`scripts/test-nginx-minio-dns.ps1`；Git。

## 11 月 29 日后续只读复核

- `https://localhost/health/ready` 返回 200；HTTP 请求返回 301 到 HTTPS。Web、API、PostgreSQL、MinIO 的 Docker health 状态为 healthy；Meilisearch、Grafana、Prometheus 未配置 Docker healthcheck，不能据此判定其服务级健康。
- 正式容器都连在 `sakura-prod_sakura-net`，服务 DNS 别名可见；但 Compose 所有权标签不统一：Web/API 的 project 标签为 `sakurafilter-real`，PostgreSQL/Grafana/Prometheus 为 `sakura-prod`，MinIO/Meilisearch 标签则指向 `F:\sakurafilter-perf\docker-compose.prod.yml`。不要对整个项目直接执行 `down` 或重建；先统一容器所有权/Compose 来源并做影响审查。
- 当前运行 Web 为 `sakurafilter-web:1.0.58-523eeb6`，API 为 `sakurafilter-api:candidate-r2-public-20261121-5943647-v2`；两者的 revision/created OCI 标签为空。当前 `.env.prod` 渲染出的期望镜像分别为 Web `1.0.67-061833c`、API `1.0.60-a73d0a6`。这是明确的运行态/声明态版本漂移，不能视为已验证的正式发布组合。
- Web 宿主端口仍为通配绑定 `80/443`（预期公开入口）；Grafana/Prometheus 分别绑定 `127.0.0.1:3100/9090`；API、PostgreSQL、MinIO、Meilisearch 没有宿主端口映射。
- 本轮重新通过 `scripts/test-compose-loopback-bindings.ps1`、`scripts/test-deploy-prod-scope.ps1`、`scripts/test-nginx-minio-dns.ps1`。这证明配置策略与部署脚本范围测试通过，不证明正在运行的镜像与声明版本一致，也不构成生产 GO。
- 本轮未读取/输出容器环境变量值，未修改或重启任何容器，未写入数据库/R2，未清理 Docker 资源，未改动业务代码或工作区既有变更。
- 进一步只读盘点确认：`sakurafilter-browser-e2e` 与 `sakurafilter-audit-20261111` 仍由 C 盘 Codex worktree 的 Compose 文件创建，分别保留 PostgreSQL、Meilisearch、MinIO、Grafana/应用日志等具名卷；当前本地 `sakurafilter-e2e` 是另一个独立栈，不能把它们视为同一环境。
- `sakura-release-*`、`sakura-restore-pg-*`、`sf-mr1-verify-*` 以及多组 `sakura-candidate-*` 容器仍在运行；部分有具名/匿名数据卷，部分没有 Compose project/config 标签，无法仅凭 Docker 元数据确认其维护责任或是否仍被某个验证流程使用。未停止或删除。
- 当前运行 API 与 `.env.prod` 的非密钥存储配置一致：Provider 为 `r2`、桶为 `sakurafilter-images-prod`、R2 S3 endpoint 已设置，但 `R2__PublicEndpoint` 在运行容器和 Compose 渲染结果中均为空。因此图片 URL 会回退到 `/api/public/images/{key}` API 代理，不会走 R2 公共直链，尚未达到通过 R2/边缘节点卸载图片流量的目标。`IObjectStorage` 契约、`AdminProductImageService` 回退逻辑及 `R2PublicEndpointConfigurationTests` 都覆盖了这一分支；针对该测试类的 2 项测试本轮通过。
- 通过生产数据库只读计数确认 `public.product_images=0`、`catalog.oem_product_images=0`。目前既没有真实对象样本可做公开读取/CDN验收，也不应为了验收向正式桶写入测试对象；需提供独立测试桶/前缀与公开地址，或先完成生产域名方案后再做受控验收。
- 候选来源复核：当前声明的 Web `1.0.67-061833c` 对应预发布容器已退出且 health 为 unhealthy、无 revision 标签；声明的 API `1.0.60-a73d0a6` 有独立回滚容器为 healthy，但无 revision 标签且连接多个历史验证网络。另有来自干净提交 `59436475a081...`、带完整 revision 标签的 API/Web 候选健康，但它不包含当前 HEAD `1cac14f...` 及脏工作区改动。当前生产 API/Web 也均无 revision 标签；因此尚无可证明包含当前拟发布变更、且完成回归的候选镜像，不可把旧健康候选替代它。
- CodeGraph CLI 刷新返回 861 个文件哈希命中并称“已是最新”，但 MCP `codegraph_status` 仍固定报告 11 月 25 日 snapshot、dirty hash 不匹配；对后端 R2 符号的两次 context 查询（含一次 autoRefresh）依旧误路由到 `spike-test`。CodeGraph 本轮没有恢复到可采信状态，源代码判断采用精确文件搜索/只读片段及单测验证；没有据错误索引改代码。

## 更新后的优先阻塞项

1. 先审查 119 个本地领先提交及全部脏改动，确定发布源码基线，再在隔离候选构建带 revision/digest 的 API/Web 镜像并覆盖 API/Web、数据库迁移、搜索索引与回滚组合；不要直接替换当前生产网络中的容器，也不要部署健康但基于旧提交的候选。
2. 解释并统一正式容器的 Compose project/config 来源与所有权标签；对旧候选/audit/E2E 栈先建立容器—卷—责任人清单，得到明确保留策略后再清理。
3. 继续补齐独立 R2 测试资源及只读验收、域名/受信 TLS、异地网络验证、备份恢复/RTO、最新镜像漏洞扫描和凭据轮换证据。
4. 仅在版本漂移、Compose 所有权及其余 GO 门槛闭环后，制定维护窗口、回滚阈值并执行发布演练。

## 11 月 29 日隔离浏览器回归补充

- 首轮使用创建于 11 月 26 日的 `sakurafilter-e2e` Web/API 镜像运行 `public-search-flow.spec.ts`，结果 9 通过、2 失败。失败断言均使用当前工作区的新 `/api/public/oem-catalog/search` 路径；重建隔离 Web/API 后同一 11 项全部通过。未重置数据库卷，Compose 迁移服务按幂等迁移脚本重新执行。
- 在隔离栈运行全量 Chromium E2E：194 通过、11 跳过、3 失败、5 项因 serial 前序失败未运行。前端单元及契约测试：28 个文件、293 项全部通过；前端生产构建成功。
- 全量 E2E 的 3 个失败中，`real-search-compare` 默认查询 `SH56212`，但隔离库 `catalog.oem_products` 为 0 行；`/product/SH56212` 与 `/product/SH%2056212` 旧地址测试也依赖相同的真实产品，但旧表的隔离样本不含该 OEM。当前 LegacyRedirect 明确对不存在的产品返回 404，故这几项暴露的是测试数据前置条件缺失，不能据此认定生产目录搜索或重定向代码失败。该真实数据正向路径仍未由隔离栈验收，需补齐可重复的隔离 fixture，或在独立受控的只读生产数据矩阵中验收。
- 确认该轮仅重建 `sakurafilter-e2e` 的 backend/frontend 服务；隔离 Compose 端口分别绑定 `127.0.0.1:55148/58080`，PostgreSQL 使用 `sakurafilter_int_tests` 与独立凭据。没有重启、改动或写入生产服务、生产数据库或 R2。
- 当前工作区仍有既存脏改动；此轮未提交、清理或覆盖源码。生产仍为 NO-GO，不得将隔离 E2E 通过等同为上线批准。
- 工具：CodeGraph（多次错误路由，相关结论未采信）、PowerShell、Git、Docker Compose/inspect/logs、PostgreSQL 只读查询、Playwright、Vitest。
