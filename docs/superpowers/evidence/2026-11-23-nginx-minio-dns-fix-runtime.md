# Nginx-MinIO 动态 DNS 修复验收记录

日期：2026-11-23

## 变更

- `docker/nginx.conf` 为 MinIO 增加共享内存 upstream，并使用 Docker DNS `resolve` 定期刷新 `minio:9000` 地址。
- `/media/sakurafilter/` 代理切换到该 upstream；GET/HEAD 限制、bucket 路径映射及其他 `/media/` 路径 404 规则保持不变。
- 新增 `scripts/test-nginx-minio-dns.ps1`，用隔离 Docker 网络模拟 MinIO 容器替换和 IP 变化。

## 验证

1. 隔离 DNS 回归通过：GET/HEAD 成功，PUT 被拒绝，非产品 bucket 返回 404，转发 URI 映射正确；旧模拟 MinIO 容器替换后，Nginx 在 DNS TTL 后访问新容器。
2. 使用当前 Web 镜像、完整站点 Nginx 配置、证书和安全头 include，在独立 Docker 网络接入模拟 MinIO；`nginx -t`、GET、HEAD、PUT 拒绝和非产品 bucket 404 全部通过。
3. 运行中的 `sakura-web` 执行 `nginx -t` 通过后进行了 graceful reload，未重建容器。
4. 对唯一随机且不存在的图片 key 做只读探测：reload 前为 HTTP 502，reload 后为 HTTP 404。404 来自已连通的 MinIO 对象查询，不代表该对象存在；本次没有上传、删除或修改任何 MinIO/R2 对象。
5. `sakura-web` 和 `sakura-minio` 状态均为 healthy/running；临时测试容器与网络均已清理。

## 边界

- 本记录只证明 MinIO 代理 DNS 失效已修复；未验证 R2/CDN、现存图片对象完整性、上传流程或全站上线门槛。
- 生产上线整体状态仍为 NO-GO，其他上线阻塞项需按生产就绪计划单独验收。

## 额外生产检查

- `docker-compose.prod.yml` 的有效配置已限定 Prometheus `9090` 与 Grafana `3100` 绑定 `127.0.0.1`，但原运行容器曾绑定所有网卡。使用明确的 Compose 项目 `sakura-prod`、`--no-deps --force-recreate` 仅重建这两个服务；数据库、API、Web 和 MinIO 未触碰。
- 重建后端口绑定均为 `127.0.0.1`；Prometheus `/-/healthy` 和 Grafana `/api/health` 均返回 HTTP 200。原 `sakura-prod_prometheus-data` 与 `sakura-prod_grafana-data` 命名卷保持不变。
- `sakura-candidate-rollback-web-20261117-r2` 的 unhealthy 是旧容器 healthcheck 使用 `localhost` 导致 IPv6 连接拒绝；容器内 `127.0.0.1/health` 成功，宿主机只读 `/health` 和 `/health/ready` 均返回 200。当前生产 Compose healthcheck 已使用 `127.0.0.1`；指定 release Web 容器为 healthy。该旧测试容器尚未重建，保留以避免改变回滚演练现场。
- 当前 API 运行配置 `Storage__Provider=r2`，R2 endpoint/bucket/凭据配置存在，但 `R2__PublicEndpoint` 为空；代码在该配置下让图片 URL 回退到 `/api/public/images/{key}`，图片字节会经过 API，不会经 R2 自定义域名/CDN 直出。Compose 渲染出的生产配置同样没有 R2 公网 endpoint。
- 当前数据库只读统计：`public.product_images=0`、`catalog.oem_product_images=0`。因此没有真实图片样本可验收 R2 公开 GET/CDN 命中；对随机不存在 key 的 API 图片代理 GET 返回 404，但该端点把存储读取异常也转换成 404，不能单独证明 R2 凭据可读或公网域名可用。
- R2 上传/读取/删除探针需要调用 `/api/admin/storage/test`，该端点会对配置 bucket 执行写和删；本轮未调用，避免对 `sakurafilter-images-prod` 做测试写入。完成 R2 验收仍需 Cloudflare 公网自定义域名写入 `R2__PublicEndpoint`，并准备独立测试 bucket/凭据和图片 fixture。
- 后续只读回滚基线：生产数据库 `__EFMigrationsHistory` 共 17 个 EF migration，最新 `20261002235022_SyncTypeaheadAndMr1BindingExclusions`；`__sakura_migrations` 共 39 个 SQL migration，最新 `049_sync_oem_brand_dictionary.sql`。Meilisearch `/health` 返回 `available`。这些只说明当前 schema/search 服务状态，不构成旧 API 回滚兼容证明。
- 当前运行 API 镜像仍为 `candidate-r2-public-20261121-5943647-v2` 且缺 OCI revision label；因此还需先生成有 revision 标记的候选，再在隔离的生产数据/索引副本上验证旧 API + DB schema + Meilisearch 回滚兼容，不能对正式数据库做试回滚。
