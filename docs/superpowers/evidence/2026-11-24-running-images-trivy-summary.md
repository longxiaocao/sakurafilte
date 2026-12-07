# 2026-11-24 当前运行镜像漏洞复扫摘要

## 扫描范围与复现信息

- Trivy 0.76.2；扫描器数据库由 `ghcr.io/aquasecurity/trivy-db:2` 更新成功，DB `UpdatedAt=2026-11-23T19:02:50Z`、`NextUpdate=2026-11-24T19:02:50Z`。扫描于 2026-11-24 本地时间执行，DB 在有效期内。
- 使用 `trivy image --skip-db-update --scanners vuln --format json` 扫描本机运行栈对应的 7 个本地镜像；没有拉取、构建、重启或替换容器。下表是按 `VulnerabilityID` 去重后，每个 CVE 取最高严重度的数量；原始 JSON 同目录保存。

| 运行镜像 | 镜像 ID | 唯一 CVE | Critical | High | Medium | Low |
|---|---|---:|---:|---:|---:|---:|
| `sakurafilter-api:candidate-r2-public-20261121-5943647-v2` | `sha256:fc08f3e63c5869a101d0819cce16480e2f5a76c638eae2d0ce1ff56c359257a5` | 26 | 0 | 0 | 22 | 4 |
| `sakurafilter-web:1.0.58-523eeb6` | `sha256:199532120bb388c391b32f79981e563250481daee4cfb98dbbc0468a0c6528a4` | 147 | 2 | 52 | 68 | 25 |
| `postgres:16-alpine` | `sha256:cf78e76683b9ca8c5733cbbdce6c9262b45b6767934dd0a95e671f9a0fc20685` | 114 | 1 | 55 | 46 | 11 |
| `getmeili/meilisearch:v1.12` | `sha256:c9fac23131cca4db95173d41cc50fd5639121ee381795528fdd7522d7978a7b8` | 37 | 1 | 11 | 11 | 14 |
| `minio/minio:latest` | `sha256:14cea493d9a34af32f524e538b8346cf79f3321eff8e708c1e2960462bd8936e` | 185 | 7 | 72 | 86 | 18 |
| `grafana/grafana:11.2.0` | `sha256:408afb9726de5122b00a2576763a8a57a3c86d5b0eff5305bc994ceb3eb96c3f` | 215 | 7 | 79 | 102 | 25 |
| `prom/prometheus:v2.55.0` | `sha256:378f4e03703557d1c6419e6caccf922f96e6d88a530f7431d66a4c4f4b1000fe` | 128 | 2 | 55 | 62 | 7 |

每个镜像的完整 Trivy JSON 为：

- `2026-11-24-trivy-api-running-candidate-r2-public.json`
- `2026-11-24-trivy-web-running-1.0.58.json`
- `2026-11-24-trivy-postgres-16-alpine.json`
- `2026-11-24-trivy-meilisearch-v1.12.json`
- `2026-11-24-trivy-minio-latest.json`
- `2026-11-24-trivy-grafana-11.2.0.json`
- `2026-11-24-trivy-prometheus-v2.55.0.json`

## 初步结论及限制

- API 镜像本次 0 个 High/Critical，但仍有 26 个唯一 OS CVE；这不等于镜像已绑定当前源码 revision，也不代表本次工作树候选通过完整回归。
- Web 与辅助服务扫描报告中有 High/Critical 项。Trivy 发现不是可利用性结论：应按实际二进制/架构、受影响调用路径、网络可达性、修复版本逐项审查；报告对部分 Alpine 版本标示支持周期/检测完整性警告。
- 监控目前 loopback-only，PG/Meili/MinIO 没有宿主机端口；不过多个测试/审计栈端口仍映射全网卡，Windows 无管理员防火墙写权限，本轮无法收敛这一暴露面。Web 80/443 保持全网卡映射。
- 本次只是新鲜数据库下的运行镜像基线扫描，不更新/部署镜像，不作为候选放行或生产 GO 证据。

## Critical 项的运行态初筛

- 七个镜像均为 `linux/amd64`。Web 的 OpenSSL `CVE-2026-31789` 描述限定 32-bit 系统；当前运行镜像为 amd64。该项不应按当前架构直接计为可利用，但包仍需随基础镜像升级消除。
- Web 的 Brotli `CVE-2026-111497` 对应 `brotli-libs 1.1.0-r2`，修复版本为 `1.1.1-r0`。当前 Nginx 编译参数没有 Brotli 模块，`ldd /usr/sbin/nginx` 也未显示链接 Brotli 库；这降低了对当前 Nginx 请求路径的可达性判断，但仍需在候选镜像升级后复扫。
- Meilisearch Critical 也是 OpenSSL 32-bit 系统证书处理问题；运行镜像为 amd64，架构条件不满足。仍应升级支持中的 Meilisearch/基础镜像并复扫。
- 当前正式样式 MinIO 容器没有 OIDC/LDAP 配置项，且无宿主机端口；Nginx `/media/` 代理限制 GET/HEAD。MinIO 报告中的 OIDC/LDAP 相关 Critical 在当前配置下缺少对应认证提供方，但其余 Go TLS/gRPC Critical 仍需按调用路径审查。
- Grafana 与 Prometheus 的宿主机绑定已限制为 loopback；这降低了远端攻击可达性但不代替升级与本机访问控制。PostgreSQL/Meili/MinIO 当前正式样式容器无宿主机端口；同机 E2E/审计栈仍有公开映射，且防火墙阻断规则因权限不足未落地。
- 上述是组件/架构/配置的初筛，并非漏洞验证或接受风险；High 项、可修复包更新和版本支持状态仍未完成审核，生产保持 **NO-GO**。

## Web Alpine/Nginx 隔离升级探针

- [x] 按仓库当前 Web Dockerfile 固定的基础镜像 digest 构建非运行探针镜像 `sakurafilter-web:probe-alpine-20261124`；基础为 Nginx 1.29.8 / Alpine 3.23.4。前端构建完成，未替换或重启 `sakura-web`。
- [x] 使用 Trivy 0.76.2 对 probe 镜像扫描，报告 `2026-11-24-trivy-web-probe-alpine.json`；扫描器报告 0 项漏洞。基镜像扫描记录为 `2026-11-24-trivy-nginx-1.29.8-alpine-base.json`。这是镜像扫描结果，不等于运行服务或应用全路径安全认证。
- [x] 在 `--network none` 隔离容器中检查启动与路由：容器 health 为 healthy，`/health` 返回 200，HTTP 首页按预期重定向 HTTPS，HTTPS 首页返回 200。临时容器与证书已清理；仅保留探针镜像 tag 供后续审查。
- [x] 再将生产实际挂载的 `docker/nginx.conf`、`docker/security-headers.conf` 和 `docker/certs` 只读注入探针容器（仍为 `--network none`、无宿主端口）：`nginx -t` 成功，HTTP `/health` 200、首页 HTTP 301 到 HTTPS、HTTPS 首页 200，并返回 CSP/HSTS 等安全头。临时证书是自签名，客户端严格校验失败；仅跳过信任校验后 TLS 请求成功。容器短时检查未等待 Compose health interval，因此只记录 health 路径响应，不宣称该挂载组合的 Docker health 状态为 healthy。测试容器已删除。
- [ ] 该探针不是带准确源码 revision 的冻结发布物，未连接真实依赖、未验收缓存/安全头/媒体代理/SEO 详情及完整浏览器路径，也未部署。要升级正式 Web，仍需补齐真实配置下的隔离端到端回归、revision 标记、性能/浏览器检查与回滚确认；生产继续 **NO-GO**。
- [ ] 目前 Web 对外 TLS 证书仍是自签名演练证书；真实域名与受信任证书未配置/验证。HTTPS 200 本身不能证明浏览器无证书告警。

## 隔离浏览器回归补充

- [x] 隔离库初始 `products`、`cross_references`、`xref_oem_brand` 均为空；补入带唯一备注标记的 `SH56212` 产品及已发布 OEM3 交叉引用，并重建隔离 Meilisearch 后，SEO 专项由 7/9 提升为 9/9。根因是公开聚合搜索要求存在已发布 OEM 交叉引用，不能只插入产品行。
- [x] 设置 `TEST_ENV=isolated`、`E2E_MUTATION_TESTS=1`、`MEILI_CONTAINER=sakurafilter-e2e-meilisearch-1` 后，`tests/e2e/` 单 worker 全量回归结果为 207 passed、6 skipped、0 failed；Meili 故障专项单独复跑为 7/7。未设置隔离变量时的拒绝属于写入型测试安全护栏，不属于产品失败。
- [x] 回归后清理本轮产品、OEM3 引用、品牌和 `E2E-LOCK-*` 标记记录，并重建隔离索引；正式数据库、正式容器及正式对象存储未写入。
- [ ] 本证据仍只覆盖隔离栈，不能替代真实 R2/CDN、正式 TLS、生产网络/备份/回滚窗口验收；生产继续 **NO-GO**。

## 带源码标识的 Web 本地候选

- [x] 以当前本地工作树构建 `sakurafilter-web:candidate-1cac14f52a3b-dirty-20261124`，OCI revision 标签为 `1cac14f52a3b-dirty`，并标注本地源码位置；没有修改正在运行的 `sakura-web`。`dirty` 是必要边界：该候选来自未提交工作树，不能伪称为可由纯 Git 提交复现的发布物。
- [x] 在 `--network none`、无宿主端口、生产 Nginx/安全头/证书只读挂载条件下，以同一 `/health` 命令验证 Docker health 为 `healthy`，且 `/health` 返回 `ok`；为了在隔离探针的短运行周期内观察检查结果，仅覆盖了健康检查的执行间隔，未改变候选镜像和健康检查命令。
- [x] 使用有效 Trivy DB 对该候选复扫，Alpine 3.23.4 报告 0 个唯一 CVE（Critical/High/Medium/Low 均为 0）；原始结果为 `2026-11-24-trivy-web-candidate-1cac14f52a3b-dirty.json`。
- [x] 将候选临时接入现有内部 Docker 网络（无宿主端口、只读 GET/POST 查询后删除），通过候选 Nginx 验证 `/health/live`、`/health/ready`、`/seo/SH56212` 均为 200。用前端实际契约 POST `/api/public/search/aggregate` 搜索 `SH56212` 也为 200，约 908 ms，返回 87 条总命中及首页 10 条。此前 GET `/api/public/search?q=...` 的 400 是方法不符合聚合搜索契约，不是候选反代或后端故障。
- [x] 媒体只读边界探针：候选 Nginx 对随机不存在的 `/media/sakurafilter/nonexistent-probe-20261124.jpg` 返回 404；未上传、删除或修改任何对象。写方法未对真实对象执行，配置审查仍要求只允许 GET/HEAD。
- [x] 隔离 E2E 复核：使用正确的 `BACKEND_URL=http://localhost:55148`、`BASE_URL=http://localhost:58080`、单 worker，并对隔离后端做无缓存重建后，管理员核心矩阵 10/10 通过。SEO 专项 9 项中 7 项通过；2 项旧 `/product/SH56212` 重定向断言未命中，是因为隔离测试库缺少 `SH56212` fixture，后端对不存在产品按设计返回 404，不能据此修改重定向逻辑。默认 5148 曾误连到网络不匹配的后端，已停止作为 E2E 证据。
- [ ] 候选尚未对 `/media/` 的真实图片、ETL SSE、管理员写路径或完整浏览器路径做端到端验证；更不能代替受信任 TLS 证书、外部网络、R2/CDN 和回滚验收。它目前是通过静态 Web、挂载配置、健康检查、公开搜索/SEO 只读链路和漏洞基线的本地候选，生产继续 **NO-GO**。
