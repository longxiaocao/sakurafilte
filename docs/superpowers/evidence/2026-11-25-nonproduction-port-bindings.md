# 非生产 Compose 端口收窄（2026-11-25）

## 改动

- `docker-compose.yml`：开发 MinIO、Meilisearch、API、前端和 Grafana 绑定 `127.0.0.1`；开发 PostgreSQL 删除宿主 `5432` 映射，仅保留 Compose 内部网络访问。
- `docker-compose.e2e.yml`：E2E 的 PostgreSQL、MinIO、Meilisearch、API、前端和 Grafana 端口全部绑定 `127.0.0.1`。
- `scripts/test-compose-loopback-bindings.ps1`：渲染开发/E2E Compose JSON，断言每个宿主发布端口为 loopback，并断言开发 PostgreSQL 没有宿主端口。

## 验证

- 回归脚本通过：`PASS: development and E2E published ports are loopback-only; development PostgreSQL has no host port mapping.`
- `docker compose -f docker-compose.yml config --quiet` 通过。
- `docker compose -f docker-compose.yml -f docker-compose.e2e.yml config --quiet` 通过。
- `docker compose --env-file .env.prod -f docker-compose.prod.yml config --quiet` 通过；生产 Compose 未修改。
- `git diff --check` 通过。

## 运行态边界

本轮没有执行 Compose `up`、`down`、重启或容器重建；当前已运行的开发/E2E 容器仍可能保持原有全网卡绑定。下次启动/重建这些非生产栈时，端口才会按新配置收窄。生产 Web 80/443 未收窄，生产入口仍需单独的管理员网络策略和外部设备验证。
