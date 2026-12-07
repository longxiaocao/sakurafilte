# 2026-12-02 Trivy 漏洞库更新后运行镜像复扫

## 方法与时效

- Trivy 0.76.2；漏洞库 v2，`UpdatedAt=2026-12-01T19:01:25Z`、`NextUpdate=2026-12-02T19:01:25Z`，下载时间 `2026-12-01T19:34:53Z`。本次复扫发生于 2026-12-02（Asia/Shanghai），数据库在扫描时仍有效。
- 默认镜像源 `mirror.gcr.io/aquasec/trivy-db:2` 连接超时；改用 `ghcr.io/aquasecurity/trivy-db:2` 成功下载数据库。
- 所有扫描均使用 `trivy image --image-src docker --scanners vuln --format json`，限定 Docker 本地镜像源；没有 pull、build、tag 或运行候选容器。
- Critical/High 按唯一 CVE ID 计数。该计数不等于可利用性判断。

## 正式运行镜像

| 服务 | 本机 Image ID | Critical 唯一 ID 数 | High 唯一 ID 数 |
| --- | --- | ---: | ---: |
| API `candidate-r2-public-20261121-5943647-v2` | `sha256:fc08f3e63c5869a101d0819cce16480e2f5a76c638eae2d0ce1ff56c359257a5` | 0 | 0 |
| Web `1.0.58-523eeb6` | `sha256:199532120bb388c391b32f79981e563250481daee4cfb98dbbc0468a0c6528a4` | 2 | 59 |
| PostgreSQL `16-alpine` | `sha256:cf78e76683b9ca8c5733cbbdce6c9262b45b6767934dd0a95e671f9a0fc20685` | 1 | 62 |
| MinIO `latest` | `sha256:14cea493d9a34af32f524e538b8346cf79f3321eff8e708c1e2960462bd8936e` | 7 | 71 |
| Meilisearch `v1.12` | `sha256:c9fac23131cca4db95173d41cc50fd5639121ee381795528fdd7522d7978a7b8` | 1 | 11 |
| Prometheus `v2.55.0` | `sha256:378f4e03703557d1c6419e6caccf922f96e6d88a530f7431d66a4c4f4b1000fe` | 2 | 54 |
| Grafana `11.2.0` | `sha256:408afb9726de5122b00a2576763a8a57a3c86d5b0eff5305bc994ceb3eb96c3f` | 7 | 78 |

## 本机候选复扫（不可直接发布）

| 候选 | 本机 Image ID | Critical | High | 限制 |
| --- | --- | ---: | ---: | --- |
| API `candidate-go-20261130-r5` | `sha256:3958585ba7dd43ba26c7c951b723f9d416681192c0f3a819b5a2ce22edd15e78` | 0 | 0 | `source-tree-state=dirty` |
| Web `candidate-go-20261130-r4` | `sha256:596433a70ed54742c4b75b109312c7876d7b4a5bf23ed1830e05e355de10f21e` | 0 | 1 | `source-tree-state=dirty` |
| Meilisearch `candidate-openssl-minimal-20261127` | `sha256:c2ace308d37ec3703eb8c4fd4b063646fd7204a84370ddcf5344a8098fe0e66b` | 0 | 0 | 定制 OpenSSL 包的兼容性和运行回归未完成；镜像 revision 为上游 Meilisearch commit，不是 SakuraFilter 源码构建证明 |
| PostgreSQL `18-alpine` | `sha256:0115267ab5a509022df9319c77be365cef335adb71556c75f60f5360ee247e71` | 1 | 33 | 主版本迁移/恢复未验证；Critical `CVE-2025-68121` 命中 Go stdlib v1.24.6 |
| Grafana 本地 `latest` | `sha256:0615ec4fbd4072004b7d86b46ded63013a74b7d6eb1119273dd89e8fa25c13cf` | 0 | 9 | mutable tag、本机 digest，无 revision 标签 |
| Prometheus 本地 `latest` | `sha256:e04987641b57704f408e31f6373ba4138ecf27cb4a165d24aabb6c38fddd0f06` | 0 | 1 | mutable tag、本机 digest，无 revision 标签 |

Prometheus `latest` 与此前 v3.16.0 版本化候选的 CVE 构成不同；不得把 mutable tag 的扫描结果当作固定版本发布证据。

- Web r4 的唯一 High 是 `CVE-2026-124709`：`libcrypto3/libssl3 3.5.9-r1`，Trivy 所列修复版本 `3.5.9-r2`。
- Grafana 本机 `latest` 的 9 个唯一 High 包含 Grafana 主程序或内置 MySQL/InfluxDB/CloudWatch/Tempo 插件二进制；因此即使当前容器只配置 Prometheus 数据源，也不能简单把全部插件告警视为不可达，需进一步查明插件注册、加载和可访问路由。
- Prometheus 本机 `latest` 的 1 个唯一 High 为 `CVE-2026-78661`（`golang.org/x/net v0.61.0`，修复版 `v0.62.0`）。

## 结论

- 本轮更新漏洞库后重新扫描，结果与 2026-12-01 记录存在差异。该旧记录只能用于历史对照，当前判断以本文件的新库扫描为准。
- API/Web 候选不构成发布候选：API/Web 都来自 dirty tree，Web 还有 1 个 High；生产 Compose 部署流程还会从当前 checkout 重建镜像，不能仅替换镜像 tag 来绕开源码冻结与构建可追溯性要求。
- PostgreSQL、MinIO、Meilisearch、Prometheus、Grafana 的 Critical/High 和固定版本/回滚兼容仍未关闭。`latest` tag 不可复现；PG18 不能替代主版本迁移演练。
- 生产仍为 **NO-GO**。本轮未改变生产服务、数据库、卷、网络、Cloudflare 或 R2。
