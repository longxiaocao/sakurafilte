# 生产运行态与 MinIO 暴露面复核（只读，2026-12-01 09:43 +08:00）

## 采集范围

- 仓库分支 `master`，HEAD `1cac14f`，工作区存在大量既有未提交/未跟踪改动；本次未改动代码、容器、数据库、镜像、凭据、网络或对象存储。
- Docker context 为 `desktop-linux`。只检查容器标签、端口映射、健康状态、既有 Trivy JSON 和仓库内 Nginx 配置；没有读取任何环境变量值或 `.env.prod` 内容。
- CodeGraph 首次查询命中了无关 `spike-test` 内容，不能作为本项源码证据；随后使用现有计划、运行态标签与精确配置文件进行定向核验。

## 当前运行态

| 容器 | 镜像 | Compose project / 配置来源 | 宿主机端口 | 状态 |
| --- | --- | --- | --- | --- |
| `sakura-api` | `sakurafilter-api:candidate-r2-public-20261121-5943647-v2` | `sakurafilter-real` / `F:\sakurafilter-real\docker-compose.prod.yml` | 无 | healthy；镜像无 OCI revision |
| `sakura-web` | `sakurafilter-web:1.0.58-523eeb6` | `sakurafilter-real` / `F:\sakurafilter-real\docker-compose.prod.yml` | `0.0.0.0:80/443`、`[::]:80/443` | healthy |
| `sakura-postgres` | `postgres:16-alpine` | `sakura-prod` / `F:\sakurafilter-real\docker-compose.prod.yml` | 无 | healthy |
| `sakura-minio` | `minio/minio:latest` | `sakura-prod` / `F:\sakurafilter-perf\docker-compose.prod.yml` | 无 | healthy |
| `sakura-meili` | `getmeili/meilisearch:v1.12` | `sakura-prod` / `F:\sakurafilter-perf\docker-compose.prod.yml` | 无 | running；无 Docker healthcheck |
| `sakura-grafana` | `grafana/grafana:11.2.0` | `sakura-prod` / `F:\sakurafilter-real\docker-compose.prod.yml` | `127.0.0.1:3100` | running；无 Docker healthcheck |
| `sakura-prometheus` | `prom/prometheus:v2.55.0` | `sakura-prod` / `F:\sakurafilter-real\docker-compose.prod.yml` | `127.0.0.1:9090` | running；无 Docker healthcheck |

回环 HTTP 探测结果：Grafana `/api/health`、Prometheus `/-/healthy`、Web 经 443 的 `/health/ready`、本机 `:8080` API `/health/ready` 与 `/health/live` 均返回 HTTP 200。Grafana/Prometheus 当前宿主绑定已是 loopback，与早期“全接口绑定”的历史检查结果不同；这不等同于来自外部网络的防火墙/公网实测。

Compose 归属存在实质分裂：API/Web 属于 `sakurafilter-real` project；PostgreSQL、Grafana、Prometheus 属于 `sakura-prod` project；MinIO、Meilisearch 的 labels 指向另一个工作区 `F:\sakurafilter-perf`。在两个 project 名称下运行 `docker compose ps` 会看到不同容器集合；未显式指定 project 时还会混入同名开发/E2E 容器。因此任何整体 `up/down` 或重建操作都不安全，须先由负责人确定唯一权威 Compose 来源及无损收敛方案。未读取 `F:\sakurafilter-perf` 内容。

## MinIO CVE 暴露面补充

- 生产 MinIO 没有宿主机端口映射；当前 Web Nginx 配置只代理 `/media/sakurafilter/` 下的 GET/HEAD，其他 `/media/` 路径返回 404。该配置文件通过容器 bind mount 提供给 `sakura-web`。
- 对 MinIO 容器只输出环境变量名称，没有发现 OIDC/LDAP 的 `MINIO_IDENTITY_*` 配置名称。但这不能证明持久化 MinIO 配置中未启用相关身份源，故 OIDC/LDAP 两项 Critical 的适用性仍未关闭。
- 扫描报告的 MinIO unsigned-trailer 对象写漏洞要求目标 MinIO 可达且攻击者持有有效 access key；对外 Nginx 图片代理限制方法，能缩小公开入口，但没有关闭同 Docker 网络内的攻击面，也不能替代此前生产存储凭据泄露后的轮换与验证。
- 结论：当前网络边界对 MinIO 有缓解，但 MinIO 无修复版本风险、实际身份提供者配置、凭据轮换及外部边界仍需证据；不据此关闭安全门槛或批准升级/发布。

## 状态与后续

- Grafana/Prometheus loopback 绑定这一条旧状态已更新为当前观察值；外部网络实测仍待有外部探测点时完成。
- 生产仍 **NO-GO**：运行 API/Web 不对应可追溯且冻结的当前源码 revision；Compose 所有权分裂；MinIO/Grafana/PostgreSQL/Meili/Prometheus/Web 的 CVE 逐项适用性与补丁兼容性未闭环；独立 R2 验收、受信域名/TLS、恢复/回滚演练和发布审批仍未完成。
- 本轮没有部署、停启或重建容器，没有对数据库或对象存储进行写入，没有提交或清理工作区。
