# 运行镜像只读漏洞复扫（2026-12-05）

## 范围与方法

- 从 Docker 正在运行的 `sakura-api`、`sakura-web`、`sakura-postgres`、`sakura-meili`、`sakura-minio`、`sakura-grafana`、`sakura-prometheus` 读取精确 image ID；只扫描本地镜像，不拉取、构建、启动或重启容器。
- 使用 Trivy 0.76.2，命令：`trivy image --skip-db-update --scanners vuln --format json <image-id>`。
- 本机漏洞库 `UpdatedAt=2026-12-04T01:13:19Z`、`NextUpdate=2026-12-05T01:13:19Z`。扫描于本地时间 2026-12-05 07:26（UTC 2026-12-04 23:26）执行，数据库尚未到下一更新时间；本次未刷新或清理扫描器缓存。
- 下表数字是 Trivy 逐个受影响包报告的 Critical/High 命中数，不代表唯一 CVE 数，也不代表已证实可利用漏洞数。应结合组件可达性、运行配置和已记录的适用性评审处置。

## 结果

| 运行服务 | 精确 Image ID（前 12 位） | Critical | High | Medium | Low |
| --- | --- | ---: | ---: | ---: | ---: |
| API | `fc08f3e63c58` | 0 | 0 | 130 | 6 |
| Web | `199532120bb3` | 3 | 77 | 109 | 49 |
| PostgreSQL | `cf78e76683b9` | 1 | 70 | 59 | 28 |
| Meilisearch | `c9fac23131cc` | 2 | 21 | 22 | 29 |
| MinIO | `14cea493d9a3` | 9 | 127 | 187 | 33 |
| Grafana | `408afb9726de` | 9 | 137 | 212 | 49 |
| Prometheus | `378f4e037035` | 4 | 112 | 134 | 15 |

各镜像命中数与 `2026-12-04-candidate-image-refresh-scan.md` 对运行镜像的记录一致；因此本轮没有新的数量变化，但确认本机运行镜像与前次复扫使用的是相同镜像 ID。

## 结论与限制

- API 镜像没有 Critical/High 包级命中；其他 6 个运行镜像仍有包级 Critical/High 命中，必须保留逐项漏洞适用性评审，不能以扫描命中直接断言可利用，也不能直接关闭风险。
- 本轮逐项复核 Critical 的主要标识与既有适用性记录一致：Web 的 `CVE-2026-111497` / `CVE-2026-31789`、PostgreSQL 启动工具 gosu 的 `CVE-2025-68121`、MinIO 的 `CVE-2026-33322` / `CVE-2026-33419`、Grafana 的 `CVE-2024-9264` 等。Web 架构/模块路径、PostgreSQL gosu 非长驻进程等限制见 `2026-12-01-runtime-cve-applicability-triage.md` 与 `2026-11-24-running-images-trivy-summary.md`；MinIO 修复版本/来源不明仍未关闭，见 `2026-11-18-minio-security-mitigation.md`。这些前提不能外推到其他 CVE，也不能替代候选镜像复扫和回归。
- 本轮只确认现有镜像上的扫描结果与身份，没有对候选升级镜像做回归或兼容性验证；也不构成漏洞风险关闭证据。
- 另做生产 Compose 只读解析：真实 `.env.prod` 缺少必需 `GRAFANA_PASSWORD`，因此真实配置不能通过；用仅限当前 PowerShell 进程、未写入文件的语法占位值解析通过，证明 YAML/Compose 结构可解析，不代表生产配置已齐全。
- 生产 GO/NO-GO 不变。没有修改容器、Compose、数据库、对象存储、凭据或网络配置。
