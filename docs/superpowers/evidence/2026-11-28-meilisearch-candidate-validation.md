# Meilisearch 安全候选验证（2026-11-28）

## 候选

- 本地镜像：`sakurafilter-meilisearch:candidate-openssl-minimal-20261127`
- 镜像 ID：`sha256:c2ace308d37ec3703eb8c4fd4b063646fd7204a84370ddcf5344a8098fe0e66b`
- 上游基底：`docker.m.daocloud.io/getmeili/meilisearch@sha256:91bf09897482c17205c8faeca8daa8d57999fb9de20d862763cdfa92ba4ec790`
- Meilisearch：`1.57.0`；Alpine：`3.22.8`
- 仅将 `libcrypto3`、`libssl3` 从 `3.5.9-r0` 更新到 `3.5.9-r2`；`zstd-libs` 保持 `1.5.7-r0`。
- Trivy 0.76.2 完整漏洞扫描：0 项；原始 JSON：`2026-11-28-trivy-meilisearch-openssl-minimal.json`。

## 隔离功能验证

所有容器均使用 `--network none`，临时 master key 和临时数据目录；未发布宿主机端口，也未接生产网络或持久卷。

- 当前配置基线 Meilisearch `1.12.8` 与候选 `1.57.0` 均通过健康、鉴权版本、建索引、写文档、异步任务完成和检索命中检查。
- `1.12.8` 创建的 dump 可被 `1.57.0` 导入，测试文档仍可检索。
- **反向回滚失败**：`1.57.0` 创建的 dump 无法由 `1.12.8` 导入。旧版启动日志报告未知权限动作 `*.get`，因此不能把新版 dump 导入旧版当作回滚方案。
- 比较候选 `1.16.0` 的基底为 Alpine `3.20.7`（已停止支持），Trivy 报告 62 项（17 High、2 Critical），不作为安全替代候选。

## 结论与未决门槛

候选在镜像扫描和基础 API 行为上通过，但当前仍不能作为生产 GO 候选：新版 dump 不可直接回灌旧版。代码提供从 PostgreSQL 全量重建 Meilisearch 的 `/api/admin/etl/reindex-all` 路径；该流程会先清空 Meili 文档再从 PostgreSQL 重放，必须在隔离的生产数据副本上验证完整数量、关键查询与可接受恢复时间，不能直接对生产执行来代替验证。

本轮没有更改生产 Compose、生产容器、数据库、R2、凭据或运行服务；也没有提交代码。候选镜像只留在本机。
