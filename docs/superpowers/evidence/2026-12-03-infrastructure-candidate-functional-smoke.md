# 基础设施候选镜像隔离功能冒烟（2026-12-03）

## 范围与隔离

- 仅运行本机已存在并在 [`2026-12-03-infrastructure-candidate-image-screen.md`](2026-12-03-infrastructure-candidate-image-screen.md) 记录过 digest 的 Grafana、Prometheus、Meilisearch 候选；未拉取或改标镜像。
- 使用新建的 Docker `--internal` 临时网络 `sf-infra-smoke-20261203-085113`，无宿主端口映射、无持久卷。Grafana/Prometheus/Meilisearch 的写路径分别挂到容器 tmpfs；Meilisearch 使用一次性随机 master key。
- 未复用同名但 `Internal=false`、且仍连接既存隔离 API/PG/Meili/MinIO/Web 的 `sakurafilter-prod-image-smoke_default` 网络；未触碰生产网络、容器、卷、数据库、R2 或凭据。
- 验收后按精确容器名删除本轮 3 个容器并删除临时网络。复核本机 7 个正式样式容器的 container ID 与测试前列出的 ID 一致，均仍为 running；原有 `sakurafilter-prod-image-smoke_default` 仍有 5 个连接容器且未变化。

## 候选与结果

| 服务 | 镜像 digest | 冒烟结果 |
|---|---|---|
| Grafana 13.3.2 | `sha256:1b8b4d34bde1e7c95dd639523a0dab6481f4d4e4b9727022c66f28cf3c708060` | `/api/health` 就绪 |
| Prometheus 3.16.0 | `sha256:89c1a644817e9ad70fa2af76c84898e327c1de7063735f962e8313b1e28672c3` | `/-/ready`、`/-/healthy` 成功，build info 返回 3.16.0 |
| Meilisearch 1.57.0 | `sha256:91bf09897482c17205c8faeca8daa8d57999fb9de20d862763cdfa92ba4ec790` | `/health` 成功；创建临时索引、写入文档、检索命中、删除索引及各异步任务成功 |

## 限制与结论

- 本轮证明候选进程可在隔离容器中启动并完成上述最小功能，不证明官方来源/签名、生产配置适配、持久化恢复、Prometheus/Grafana 仪表板与数据源适配、API 对 Meilisearch 1.57 的兼容、回滚兼容或完整安全风险接受。
- Grafana、Prometheus、Meilisearch 仍有未关闭的 High finding，详情及风险评审状态见前述离线筛查报告；MinIO 也仍是独立阻塞。
- 首次测试中 Alpine BusyBox `wget` 不支持 DELETE 方法选项；改用隔离网络内原始 HTTP DELETE 后成功。该为测试探针能力问题，不是服务端失败。
- 结论：候选基础启动/最小 API 冒烟通过，但生产 **NO-GO**，不得据此替换正式容器。

## 工具

- CodeGraph context（主题召回无关，按项目规则回退）；PowerShell、Git status、Docker CLI（image/container/network inspect、临时 run、容器内 HTTP 冒烟）。
