# 2026-12-04 生产与候选镜像新鲜漏洞库复扫

## 范围

- Trivy 0.76.2，漏洞库 `UpdatedAt=2026-12-04T01:13:19Z`，`NextUpdate=2026-12-05T01:13:19Z`。
- 仅扫描 Docker 本地已存在的不可变 Image ID；未拉取镜像、启动容器、改标签或接触生产服务。
- finding 数为包级匹配数；括号内为去重 CVE 数，不能直接等同可利用风险。
- 原始 JSON 报告保存在本目录，文件名均以 `2026-12-04-trivy-` 开头。

## 当前运行镜像

| 服务 | Image ID | Critical | High |
|---|---|---:|---:|
| API | `sha256:fc08f3e63c5869a101d0819cce16480e2f5a76c638eae2d0ce1ff56c359257a5` | 0 | 0 |
| Web | `sha256:199532120bb388c391b32f79981e563250481daee4cfb98dbbc0468a0c6528a4` | 3 (2 CVE) | 77 (60 CVE) |
| PostgreSQL 16 | `sha256:cf78e76683b9ca8c5733cbbdce6c9262b45b6767934dd0a95e671f9a0fc20685` | 1 (1 CVE) | 70 (64 CVE) |
| Meilisearch | `sha256:c9fac23131cca4db95173d41cc50fd5639121ee381795528fdd7522d7978a7b8` | 2 (1 CVE) | 21 (11 CVE) |
| MinIO | `sha256:14cea493d9a34af32f524e538b8346cf79f3321eff8e708c1e2960462bd8936e` | 9 (7 CVE) | 127 (71 CVE) |
| Grafana | `sha256:408afb9726de5122b00a2576763a8a57a3c86d5b0eff5305bc994ceb3eb96c3f` | 9 (7 CVE) | 137 (78 CVE) |
| Prometheus | `sha256:378f4e03703557d1c6419e6caccf922f96e6d88a530f7431d66a4c4f4b1000fe` | 4 (2 CVE) | 112 (54 CVE) |

## 本地候选复扫

| 候选 | Image ID | Critical | High | 结论 |
|---|---|---:|---:|---|
| API `candidate-go-20261130-r5` | `sha256:3958585ba7dd43ba26c7c951b723f9d416681192c0f3a819b5a2ce22edd15e78` | 0 | 0 | revision 为干净 HEAD `1cac14f52a3baa598345ea8df7562332c37742e6`，但不包含当前工作区未提交 API 改动，不能作为当前源码候选 |
| Web `candidate-security-20261203` | `sha256:965af798f479e4e429509e19418493ad63a5aaab89fc3853b601760f4287f57b` | 0 | 0 | revision 标签为 `1cac14f52a3baa598345ea8df7562332c37742e6-dirty-20261203`；为 dirty 候选，不可发布 |
| Grafana 13.3.2 | `sha256:1b8b4d34bde1e7c95dd639523a0dab6481f4d4e4b9727022c66f28cf3c708060` | 0 | 23 (11 CVE) | 仍有 High；Alpine BusyBox/OpenSSL 报告已有更新修复版本，Grafana/插件 Go 依赖仍需修复版或可达性评估；来源证明未完成 |
| Prometheus 3.16.0 | `sha256:89c1a644817e9ad70fa2af76c84898e327c1de7063735f962e8313b1e28672c3` | 0 | 2 (1 CVE) | `CVE-2026-78661`：`golang.org/x/net v0.61.0`，修复版 `v0.62.0`；上游候选仍未带修复依赖 |
| Meilisearch 1.57.0 | `sha256:91bf09897482c17205c8faeca8daa8d57999fb9de20d862763cdfa92ba4ec790` | 0 | 7 (3 CVE) | BusyBox/OpenSSL 均有更新修复版本；现有动态链接/进程检查仅说明当前候选未发现相应可达路径，finding 未关闭，来源证明未完成 |
| PostgreSQL 18 Alpine | `sha256:0115267ab5a509022df9319c77be365cef335adb71556c75f60f5360ee247e71` | 1 (1 CVE) | 39 (35 CVE) | Critical 为 `/usr/local/bin/gosu` 中 Go stdlib `v1.24.6` (`CVE-2025-68121`)；Alpine OS 有更新修复版。不能以扫描数较低为由跨主版本替换 PG16 |

## 决定与下一步

- API/Web 候选扫描结果不能合并成一个候选结论：Web 是 dirty 代码，API 是干净旧 HEAD；当前 75 项工作区差异须先审阅并明确纳入范围，再构建绑定同一源码状态的 API/Web 候选并执行回归。
- Grafana/Prometheus/Meilisearch/PG 候选并未消除所有 High/Critical；上游来源、修复版本和服务兼容性未闭环。MinIO 没有可信可验证的新候选，继续作为独立阻塞。
- PostgreSQL 16→18 属于 major upgrade，隔离恢复、扩展兼容和回滚验证未完成，不改 Compose 中生产 PG 版本。
- 本次仅刷新并归档安全扫描证据。没有部署、重启容器、连接生产数据库、写 R2、改凭据或网络策略。生产保持 **NO-GO**。

## 工具

- CodeGraph context（主题结果不相关后按 AGENTS.md 规定回退到窄范围源码/计划检查）；Git、PowerShell、Docker CLI（只读 image inspect）、Trivy 0.76.2。
