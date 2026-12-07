# 2026-11-25 运行镜像与候选镜像 Trivy 汇总

## 方法与范围

- 扫描器：Trivy 0.76.2；扫描显式使用独立临时缓存 `C:\Users\C\AppData\Local\Temp\sakurafilter-trivy-20261125` 中的漏洞库 v2，`UpdatedAt=2026-11-24T13:06:50Z`、`NextUpdate=2026-11-25T13:06:50Z`。报告文件生成于 2026-11-25 01:30–02:03（Asia/Shanghai），扫描时该数据库未过期。Trivy 默认缓存仍指向 2026-11-23 的过期数据库，不应用默认配置复用本轮报告结论。
- 逐个扫描本机正式样式栈的七个当前镜像及本轮 API/Web 候选镜像。运行镜像按 ImageID 固定，不通过可变 tag 重新解析；报告记录完整 digest。未重启或更改容器。
- 下表按每份报告中的 `VulnerabilityID` 去重后统计，包含 Trivy 对镜像 OS 包与应用二进制/依赖的发现；这不是漏洞可利用性或受影响代码路径结论。

## 结果

| 镜像 | 唯一项 | Critical | High | Medium | Low | Unknown |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 运行 API `candidate-r2-public-20261121-5943647-v2` | 26 | 0 | 0 | 22 | 4 | 0 |
| 运行 Web `1.0.58-523eeb6` | 147 | 2 | 52 | 68 | 25 | 0 |
| 运行 PostgreSQL `16-alpine` | 114 | 1 | 55 | 46 | 11 | 1 |
| 运行 Meilisearch `v1.12` | 37 | 1 | 11 | 11 | 14 | 0 |
| 运行 MinIO `latest` | 184 | 7 | 71 | 86 | 18 | 2 |
| 运行 Grafana `11.2.0` | 214 | 7 | 78 | 102 | 25 | 2 |
| 运行 Prometheus `v2.55.0` | 127 | 2 | 54 | 62 | 7 | 2 |
| API 候选 `candidate-1cac14f52a3b-dirty-20261124` | 19 | 0 | 0 | 15 | 4 | 0 |
| Web 候选 `candidate-1cac14f52a3b-dirty-20261124` | 5 | 0 | 0 | 3 | 2 | 0 |

另对本机已经存在的管理组件/基础镜像候选按同一份 DB 复扫，作为候选筛选线索（尚未做兼容回归）：

| 本地候选镜像 | Digest | 唯一项 | Critical | High | Medium | Low | Unknown |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Grafana `13.3.1` (`latest` 本地别名) | `0615ec4fbd4072004b7d86b46ded63013a74b7d6eb1119273dd89e8fa25c13cf` | 27 | 0 | 7 | 16 | 3 | 1 |
| Prometheus `3.16.0` (`latest` 本地别名) | `e04987641b57704f408e31f6373ba4138ecf27cb4a165d24aabb6c38fddd0f06` | 4 | 0 | 1 | 2 | 0 | 1 |
| Meilisearch `1.16.0` | `c0c45cb82a96221d7c855d1cc36ca04ff4b3ce6330fbd8df5ba82e86e632a053` | 31 | 1 | 9 | 11 | 10 | 0 |
| Meilisearch `1.57.0` (`latest` 本地别名) | `91bf09897482c17205c8faeca8daa8d57999fb9de20d862763cdfa92ba4ec790` | 5 | 0 | 0 | 3 | 2 | 0 |
| Web 基础镜像探针 `sakurafilter-web:probe-alpine-20261124` | `373821224e8f67a72ca5a26813a519a77b82f3580ed4f8948315f5b3fe96ce22` | 5 | 0 | 0 | 3 | 2 | 0 |

对应报告：`2026-11-25-trivy-candidate-grafana-latest-local.json`、`2026-11-25-trivy-candidate-prometheus-latest-local.json`、`2026-11-25-trivy-candidate-meilisearch-v1.16-local.json`、`2026-11-25-trivy-candidate-meilisearch-1.57.0-local.json`、`2026-11-25-trivy-candidate-web-probe-alpine-local.json`。Grafana/Prometheus 的 `latest` 本地镜像分别执行二进制版本命令确认为 13.3.1 / 3.16.0，但发布前仍要固定版本与 digest。Meilisearch 1.16 候选基于 Alpine 3.20.7，Trivy 提示该发行分支已停止安全更新，仍有 Critical/High，不能作为修复候选；1.57.0 则基于 Alpine 3.22.8，本轮有效 DB 复扫为 0 Critical/0 High（3 Medium/2 Low）。该 1.57.0 digest 曾在 2026-11-18 完成合成 CRUD、48,733 文档全量重建和规范化 OEM 搜索验证，但生产索引恢复、回滚兼容、真实性能和当前 API 候选再验证仍未关闭，不能直接替换。`latest` 标签也不是可冻结版本号，后续必须锁定经验证的官方版本和 digest。Web 探针不是完整站点镜像，扫描结果不能替代 Web 候选验收。

逐镜像原始 JSON 报告：

- 运行镜像：`2026-11-25-trivy-running-api.json`、`2026-11-25-trivy-running-web.json`、`2026-11-25-trivy-running-postgres.json`、`2026-11-25-trivy-running-meilisearch.json`、`2026-11-25-trivy-running-minio.json`、`2026-11-25-trivy-running-grafana.json`、`2026-11-25-trivy-running-prometheus.json`。
- 候选镜像：`2026-11-25-trivy-api-candidate-1cac14f52a3b-dirty.json`、`2026-11-25-trivy-web-candidate-1cac14f52a3b-dirty.json`。

## 结论与后续

- 这次完整刷新替代 2026-11-25 早前“等待有效漏洞库后复扫”的待办；候选 API/Web 没有被 Trivy 标为 High/Critical，但候选带 `dirty` revision，且仍有 Medium/Low，不能视作可发布的冻结产物。
- 当前运行 Web、PostgreSQL、Meilisearch、MinIO、Grafana、Prometheus 均有 High/Critical 扫描发现，发布门槛未满足。应先按包、二进制、修复版本、服务暴露面及具体漏洞前置条件做适用性/缓解评审，再选受支持修复版本做隔离候选、功能回归和同库复扫；禁止仅按扫描数量盲目升级或直接替换生产镜像。
- 本机已有 Grafana/Prometheus 候选相对运行镜像显著减少扫描项，但仍分别有 7/1 项 High；Meilisearch v1.16 候选基于已停止维护的 Alpine 3.20.7 且仍有 1 Critical/9 High，因此不能直接选用。所有这些只是按本地 digest 的复扫，不代表应用/仪表盘/索引兼容。
- Trivy severity 是分流信号，不证明可利用性；同一漏洞可能在同一镜像多个包/组件重复出现。该统计只在单报告内按 `VulnerabilityID` 去重。需与完整 JSON 中 package、installed/fixed version、target、primary URL 一起核实。
- 本轮未改变正式容器、数据库、卷、网络、防火墙、Cloudflare、MinIO/R2 对象或凭据；生产继续 **NO-GO**。
- 对 Meilisearch 官方 Docker Hub `getmeili/meilisearch:v1.57.0` 的只读 manifest 查询因 Docker Hub IPv6 连接超时失败；因此尚未将本地代理镜像 digest 与官方 registry manifest 建立可核实对应关系。此候选可继续隔离验证，但来源/镜像签名核验未闭合，不可据此发布。
