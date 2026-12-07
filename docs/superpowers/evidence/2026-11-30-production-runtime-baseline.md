# 生产运行容器基线（只读，2026-11-30）

采集来源为 Docker 容器状态、镜像元数据、端口绑定和 Compose labels；没有读取环境变量值、连接字符串、密钥或 `.env.prod` 内容，也没有更改任何运行资源。

| 服务/容器 | 镜像 tag / Image ID | 状态 | 宿主机绑定 | OCI revision | Compose project / working_dir / config_files |
| --- | --- | --- | --- | --- | --- |
| API `sakura-api` | `sakurafilter-api:candidate-r2-public-20261121-5943647-v2` / `sha256:fc08f3e63c5869a101d0819cce16480e2f5a76c638eae2d0ce1ff56c359257a5` | running, healthy | 无（8080 仅容器端口） | 未设置 | `sakurafilter-real` / `F:\sakurafilter-real` / `F:\sakurafilter-real\docker-compose.prod.yml` |
| Web `sakura-web` | `sakurafilter-web:1.0.58-523eeb6` / `sha256:199532120bb388c391b32f79981e563250481daee4cfb98dbbc0468a0c6528a4` | running, healthy | `0.0.0.0:80/443` 与 `[::]:80/443` | 未设置 | `sakurafilter-real` / `F:\sakurafilter-real` / `F:\sakurafilter-real\docker-compose.prod.yml` |
| MinIO `sakura-minio` | `minio/minio:latest` / `sha256:14cea493d9a34af32f524e538b8346cf79f3321eff8e708c1e2960462bd8936e` | running, healthy | 无（9000 仅容器端口） | 未设置 | `sakura-prod` / `F:\sakurafilter-perf` / `F:\sakurafilter-perf\docker-compose.prod.yml` |
| PostgreSQL `sakura-postgres` | `postgres:16-alpine` / `sha256:cf78e76683b9ca8c5733cbbdce6c9262b45b6767934dd0a95e671f9a0fc20685` | running, healthy | 无（5432 仅容器端口） | 未设置 | `sakura-prod` / `F:\sakurafilter-real` / `F:\sakurafilter-real\docker-compose.prod.yml` |
| Meilisearch `sakura-meili` | `getmeili/meilisearch:v1.12` / `sha256:c9fac23131cca4db95173d41cc50fd5639121ee381795528fdd7522d7978a7b8` | running；无 Docker healthcheck | 无（7700 仅容器端口） | 未设置 | `sakura-prod` / `F:\sakurafilter-perf` / `F:\sakurafilter-perf\docker-compose.prod.yml` |
| Grafana `sakura-grafana` | `grafana/grafana:11.2.0` / `sha256:408afb9726de5122b00a2576763a8a57a3c86d5b0eff5305bc994ceb3eb96c3f` | running；无 Docker healthcheck | `127.0.0.1:3100` | 未设置 | `sakura-prod` / `F:\sakurafilter-real` / `F:\sakurafilter-real\docker-compose.prod.yml` |
| Prometheus `sakura-prometheus` | `prom/prometheus:v2.55.0` / `sha256:378f4e03703557d1c6419e6caccf922f96e6d88a530f7431d66a4c4f4b1000fe` | running；无 Docker healthcheck | `127.0.0.1:9090` | 未设置 | `sakura-prod` / `F:\sakurafilter-real` / `F:\sakurafilter-real\docker-compose.prod.yml` |

对当前工作区配置执行 `docker compose --env-file .env.prod -f docker-compose.prod.yml config -q` 成功；有 Compose 顶层 `version` 已废弃提示。该验证仅表示当前文件可渲染，不证明以上所有容器均由该单一配置创建。实际 Compose 来源横跨 `F:\sakurafilter-real` 与 `F:\sakurafilter-perf`，后者未读取或修改；生产 Compose 收敛仍未完成。

部署防护脚本结果：`test-deploy-prod-scope.ps1` 通过（生产 app 更新仅 web、无 PowerShell 时 schema gate 失败关闭、生产网络校验早于备份/迁移）；`test-compose-loopback-bindings.ps1` 通过（dev/E2E loopback、生产只公开 Web 80/443、监控 loopback、其余服务不发布宿主机端口）。`test-nginx-minio-dns.ps1` 首次因映射端口就绪早于 Nginx listener 启动而出现首请求提前断开；加入代理+上游真实响应就绪轮询后复跑通过：GET/HEAD 成功、PUT 被拒绝、其他桶路径 404、后端切换后 DNS 重新解析成功。此项使用临时 fake MinIO HTTP 服务，不是正式 MinIO/R2 数据验收；临时资源由脚本 `finally` 清理。

## 退出条件影响

- 基线已采集，但 API/Web/基础设施镜像均未设置 `org.opencontainers.image.revision`，不能从运行镜像标签证明完整源码 revision。
- 多个服务没有 Docker healthcheck；`running` 仅说明容器进程在运行，不能等同于应用健康。
- 数据库版本为 PostgreSQL 16；本机 PostgreSQL 17 的需求与生产迁移/兼容策略仍需单独确认，不在本次变更中升级。
- 运行 Compose 来源不一致，需先确定单一权威文件并制定无损收敛/回滚计划；在此之前不得执行生产 `up/down` 或服务替换。
