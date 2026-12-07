# 2026-11-29 运行态边界与浏览器回归复核

## 范围与安全边界

- 只读检查 Docker 运行容器、端口映射、健康状态、镜像标签及防火墙规则；未重启、停止或重建任何既有业务容器。
- 没有读取 `.env.prod`、数据库连接串、JWT、管理员口令或对象存储密钥；检查容器环境时仅输出变量名。
- 未访问生产数据库、未写入生产 R2、未修改生产配置。候选 Meilisearch 和 PostgreSQL 集成测试只使用独立临时容器/内存数据目录；临时容器已停止并自动移除。
- 未暂存、提交、清理或覆盖现有工作区改动。

## 运行栈和网络边界

- 当前生产入口容器 `sakura-web` 发布 80/443 到 IPv4/IPv6 通配地址；`/`、`/admin/products`、`/health/ready` 返回 200。`/api/health/ready` 返回 404 是预期路径差异：后端注册的是 `/health/ready`，Nginx 也单独代理该路径。
- Grafana 3100、Prometheus 9090 仅绑定 `127.0.0.1`；生产 PostgreSQL、Meilisearch、MinIO 没有宿主机端口发布。
- 主机 WLAN 网络配置为 Public。检测到 20 个 Docker 通配发布端口，其中预期公开的 Web 端口为 80/443；其余 18 个端口均被启用的 Any-profile TCP 入站 Block 规则覆盖，未发现遗漏。未从另一台设备进行远端探测，因此这不是外网不可达的实测证明。
- 运行源仍不一致：`sakura-minio` 与 `sakura-meili` 的 Compose 标签指向 `F:\sakurafilter-perf\docker-compose.prod.yml`；API 标签项目为 `sakurafilter-real`，而 Postgres/Web/监控在 `sakura-prod`。没有读取另一个工作区的配置，也没有重建来“修正”来源。

## 镜像风险与候选

Trivy 0.76.2，使用 2026-11-28 本机漏洞库；按 `CVE + 严重性` 去重并扫描容器精确引用的镜像：

| 服务 | 运行镜像 ID | Critical | High |
|---|---|---:|---:|
| API | `fc08f3e63c58` | 0 | 0 |
| Web | `199532120bb3` | 2 | 59 |
| PostgreSQL | `cf78e76683b9` | 1 | 61 |
| Meilisearch | `c9fac23131cc` | 1 | 11 |
| MinIO | `14cea493d9a3` | 7 | 71 |
| Grafana | `408afb9726de` | 7 | 78 |
| Prometheus | `378f4e037035` | 2 | 54 |

- API 镜像没有 `org.opencontainers.image.revision` 标签，不能与当前工作区源码唯一绑定。
- 本地 Meilisearch 候选 `candidate-openssl-minimal-20261127` 扫描为 0 Critical/0 High；隔离临时容器完成健康、建索引、写入两条文档、全文查询及品牌过滤（2 条命中、过滤 1 条）。但候选基于 v1.57.0，运行版本为 v1.12；这只是引擎级 smoke，不是 SakuraFilter API/数据兼容验收，不能发布。
- Grafana 13.3.2 / Prometheus 3.16.0 本地候选仍分别有 7 High / 1 High；此前报告已记录的受影响依赖尚未清零。生产 Grafana 插件 API 未认证返回 401；未读生产凭据，因此持久数据卷中实际数据源、SQL Expressions/DuckDB 状态仍未证实。
- 运行 MinIO 没有宿主机发布端口，容器只在 `sakura-prod_sakura-net` 内；容器配置未发现 OIDC/LDAP 环境变量。该事实缩小对应攻击面的判断范围，但不消除 MinIO 其余 CVE 或运行镜像过旧风险。

## 功能与构建验证

- 后端非 Integration 测试：723 通过、0 失败。
- OEM 目录真实 PostgreSQL 集成测试：1 通过。使用独立 PG16 临时容器和专用集成库的 schema-only 模板，不复制业务行、不清空原集成库。
- 前端 Vitest：单元测试 27 个文件/281 项通过；契约测试 1 个文件/12 项通过。
- 前端 `vue-tsc --noEmit` 通过；`npm run lint` 通过；Vite build 成功。构建输出含依赖纯注释和动态导入位置的非致命警告。
- Playwright 公开搜索流程：11/11 通过，针对当前源码 Vite 开发构建（绑定 `127.0.0.1:5175`，仅代理至隔离 E2E 后端）。一次针对静态旧 E2E 镜像的运行为 9/11；失败用例的旧 bundle 实际请求 `/api/public/search/aggregate`，而当前测试/源码契约是 `/api/public/oem-catalog/search`。没有通过放宽断言解决，改用当前源码构建后原断言全部通过。
- `git diff --check` 通过；只有既有计划文件的 CRLF/LF 提示。工作区的既有修改和未跟踪文件均保留。

## 判定

**仍为 NO-GO。** 本地代码测试和受限浏览器回归通过，不代表生产发布已验证。仍需闭环：唯一权威 Compose/运行栈来源、源码 revision 与镜像 digest、剩余 Critical/High 风险和可达性处置、Postgres/Meili 升级回滚兼容、独立 R2 桶/凭据的对象操作验收、生产域名与受信 TLS、异地网络边界实测、隔离备份恢复/RTO，以及发布负责人/窗口/回滚阈值。未满足前不替换生产容器或写生产 R2。

## 工具

CodeGraph（多次查询错误路由到 `spike-test`，未将其结果作为证据）、Docker/Docker Compose、PowerShell、Trivy、dotnet test、Vitest、vue-tsc、ESLint、Vite build、Playwright、Git。
