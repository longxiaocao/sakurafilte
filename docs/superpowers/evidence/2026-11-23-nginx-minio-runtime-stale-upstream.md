# 2026-11-23 Nginx-MinIO 运行态图片代理故障

## 只读复现与定位

- `sakura-web` 已运行 26 天；Nginx worker 已运行约 9 天 18 小时。只读 bind mount 的 `docker/nginx.conf` 修改时间为 `2026-11-18 02:59:18 UTC`，晚于当前 worker 启动时间，因此 `nginx -T` 反映的是当前挂载文件，不足以证明活跃 worker 已加载该配置。
- 通过当前 HTTPS Web 对 `/media/definitely-not-a-real-bucket/no-such-key` 和 `/media/sakurafilter/codex-read-only-probe-not-present` 发送只读 GET，均返回 HTTP 502。Nginx 错误日志明确显示连接到旧 upstream `172.23.0.2:9000` 被拒绝。
- Docker 当前网络检查：`sakura-web` 与 `sakura-minio` 均连接 `sakura-prod_sakura-net`；MinIO 当前 IP 为 `172.23.0.6`，网络 alias `minio` 正常解析到该 IP。在 Web 容器内访问 `http://minio:9000/minio/health/live` 返回 HTTP 200。
- 同一路径 `https://localhost/health/live` 经 Web 到 API 返回 HTTP 200。当前 `docker/nginx.conf` 的 API upstream 已配置 Docker DNS resolver 和 `server api:8080 resolve`；MinIO location 仍使用静态解析的 `proxy_pass http://minio:9000/...`，没有动态 DNS 刷新。
- 当前挂载配置文本包含 `/media/sakurafilter/` 仅允许 GET/HEAD，以及其他 `/media/` 返回 404 的收窄规则；活跃 worker 的旧 upstream 日志与 502 证明这份较新配置尚未由当前 worker 加载。`nginx -T` 不是活跃 worker 配置证明。

## 影响与处置边界

- 根因是活跃 Nginx worker 缓存了已失效的 MinIO 容器 IP；Docker 服务名解析和 MinIO health endpoint 当前正常。这使图片代理请求失败，并且新挂载的 bucket/方法访问限制尚未证实已在活跃 worker 生效。
- 未运行 `nginx -s reload`、未重启或替换 Web/MinIO、未写数据库或对象存储。当前没有生产图片样本可做成功下载验收。
- 建议的代码侧处理是在 MinIO location 使用 Docker DNS resolver 的动态 `proxy_pass`，使 MinIO 容器重建后 10 秒内刷新地址；保持现有 `/media/sakurafilter/` GET/HEAD 白名单与其他 `/media/` 404 规则不变。先在隔离 Nginx/MinIO 网络中验证 `nginx -t`、匿名只读请求与 MinIO IP 变化后重新解析。
- 候选配置通过后，仍需在明确维护窗口对当前 Web 执行 reload，验证 `/media/` 访问边界、API 健康和图片 GET；没有发布窗口前不应用运行态变更。该问题使生产维持 **NO-GO**。
