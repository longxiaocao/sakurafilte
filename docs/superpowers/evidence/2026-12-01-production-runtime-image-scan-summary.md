# 2026-12-01 正式运行镜像漏洞初筛

## 范围与方法

- 只扫描 Docker 本机缓存中当前正式栈所用镜像；没有 pull、build、tag、替换或重启容器。
- 使用 Trivy 0.76.2，漏洞库更新时间 2026-11-30 18:59:40 UTC；命令形式为 `trivy image --skip-db-update --scanners vuln --format json <image>`。
- 按 Vulnerability ID 去重汇总各镜像扫描结果。该摘要是初筛，不代替逐 CVE 攻击路径、配置可达性和修复版本兼容审查。
- 镜像标识使用本机 Docker image ID（`sha256`），不是 registry manifest digest。

## 结果

| 正式运行镜像 | 本机 image ID | Critical | High | Medium | Low | Unknown |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| `sakurafilter-api:candidate-r2-public-20261121-5943647-v2` | `sha256:fc08f3e63c5869a101d0819cce16480e2f5a76c638eae2d0ce1ff56c359257a5` | 0 | 0 | 39 | 4 | 0 |
| `sakurafilter-web:1.0.58-523eeb6` | `sha256:199532120bb388c391b32f79981e563250481daee4cfb98dbbc0468a0c6528a4` | 2 | 59 | 74 | 28 | 0 |
| `postgres:16-alpine` | `sha256:cf78e76683b9ca8c5733cbbdce6c9262b45b6767934dd0a95e671f9a0fc20685` | 1 | 61 | 49 | 14 | 1 |
| `getmeili/meilisearch:v1.12` | `sha256:c9fac23131cca4db95173d41cc50fd5639121ee381795528fdd7522d7978a7b8` | 1 | 11 | 11 | 14 | 0 |
| `grafana/grafana:11.2.0` | `sha256:408afb9726de5122b00a2576763a8a57a3c86d5b0eff5305bc994ceb3eb96c3f` | 7 | 78 | 102 | 25 | 2 |
| `prom/prometheus:v2.55.0` | `sha256:378f4e03703557d1c6419e6caccf922f96e6d88a530f7431d66a4c4f4b1000fe` | 2 | 54 | 62 | 7 | 2 |

本次初筛命中的 Critical ID（跨镜像去重）为：`CVE-2024-8986`、`CVE-2024-9264`、`CVE-2025-68121`、`CVE-2026-111497`、`CVE-2026-31789`、`CVE-2026-33186`、`CVE-2026-33815`、`CVE-2026-33816`、`GHSA-r277-6w6q-xmqw`。同一 Go 标准库漏洞在多个镜像中重复命中，不能把镜像内重复组件记录当作独立漏洞数。

## 部署候选与运行态差异

- `.env.prod` 只读查看到的目标 tag 为 API `1.0.60-a73d0a6`、Web `1.0.67-061833c`；这两个镜像目前在本机存在，但均缺少 `org.opencontainers.image.revision` 标签。
- 当前运行容器仍使用 API `candidate-r2-public-20261121-5943647-v2`、Web `1.0.58-523eeb6`，其 image ID 分别为 `sha256:fc08f3e63c5869a101d0819cce16480e2f5a76c638eae2d0ce1ff56c359257a5` 与 `sha256:199532120bb388c391b32f79981e563250481daee4cfb98dbbc0468a0c6528a4`，同样没有 revision 标签。
- `scripts/deploy-prod.sh` 会在停服/迁移前要求 API 和 Web 镜像的 revision 标签严格匹配当前 Git HEAD；因此缺标签候选会被安全闸门拒绝。不要给既有镜像补贴猜测的 revision，也不要从当前 dirty worktree 直接重建并发布。
- 这是待发布候选与运行态不一致的证据，不代表 `.env.prod` 内容应直接用于发布；先冻结已审阅的干净源码 revision，再按部署流程重建并验证镜像来源。

对 `.env.prod` 当前目标 API/Web tag 另做了同一漏洞库的本机初筛（非运行容器）：

| 候选镜像 | 本机 image ID | Critical | High | Medium | Low |
| --- | --- | ---: | ---: | ---: | ---: |
| `sakurafilter-api:1.0.60-a73d0a6` | `sha256:1588e1780c059cb4d3388d3cf73e871b361bb73447292c4ffbc219421df3da9c` | 0 | 5 | 10 | 3 |
| `sakurafilter-web:1.0.67-061833c` | `sha256:7636084436a74c51a2f441041e7cb4765e871261500af9671a9b965b4afa3b90` | 2 | 59 | 74 | 28 |

- 候选 API 的 5 个 High 包含 `System.IO.Packaging` 6.0.0 的两个告警及 ASP.NET Core Linux musl runtime 8.0.33 的三个告警；Trivy 数据库给出的修复版本分别包括 6.0.1 与 8.0.34。应进一步确认应用是否包含/使用该打包库，并在隔离构建中升级后复扫。
- 候选 Web 未消除公开 Web 栈的关键风险：仍命中 `CVE-2026-111497`（Brotli）和 `CVE-2026-31789`（OpenSSL），且基础镜像中多项 High 有明确修复版本。
- 因候选镜像缺 revision 标签，当前无法把扫描结果可靠绑定到源码 revision；不得以这些现存 tag 直接发布。

## 结论与后续

- 当前正式栈至少有五个镜像的初筛结果含 Critical/High 告警，其中 Web、PostgreSQL、Meilisearch、Grafana、Prometheus 均须逐项评审；在可达性与缓解审查前，不能批准上线。
- API 本轮初筛没有 Critical/High，但其镜像没有 `org.opencontainers.image.revision` 标签，仍缺源码来源追溯；该镜像也属于生产配置运行栈，不能据此称为隔离候选。
- `.env.prod` 目标 tag 与正在运行的 API/Web 不同；本机目标 tag 镜像缺少 revision 标签，部署脚本会拒绝它们，当前尚无可追溯发布候选。
- 先按唯一 CVE 收敛重复组件告警，读取本地 Trivy JSON 明细并核对修复版本；优先在隔离候选中升级可修复基础镜像，再跑全栈兼容回归和镜像 digest 固定。
- 本轮没有变更正式运行镜像、容器、卷或网络。生产状态维持 **NO-GO**。
