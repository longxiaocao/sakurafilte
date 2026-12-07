# 2026-12-03 Web 安全候选反代与浏览器 Smoke

## 隔离边界

- 测试镜像：`sakurafilter-web:candidate-security-20261203`
- 镜像 digest：`sha256:965af798f479e4e429509e19418493ad63a5aaab89fc3853b601760f4287f57b`
- OCI revision：`1cac14f52a3baa598345ea8df7562332c37742e6-dirty-20261203`（dirty 源码候选，不能直接作为发布产物）
- 临时容器只加入 `sakurafilter-prod-image-smoke_default` 隔离 Docker 网络，宿主端口仅绑定 `127.0.0.1`；API 与数据库均为隔离候选。
- TLS 演练证书从工作区 `docker/certs` 以只读方式挂载。证书有效期截至 2027-08-22；浏览器测试忽略自签名信任错误，不代表真实 CA/域名验收。
- 测试容器在每轮结束后移除；未触碰生产网络 `sakura-prod_sakura-net`、生产容器、卷、数据库、R2 或 Cloudflare。

## 验收结果

| 检查 | 结果 |
|---|---|
| Nginx 容器健康端点 `GET /health` | HTTP 200 |
| HTTP 首页重定向 | HTTP 308，重定向到 HTTPS |
| HTTPS 首页 | HTTP 200，返回静态 SPA 内容 |
| Nginx → 隔离 API `GET /api/info` | HTTP 200，返回 `SakuraFilter API` / `running` |
| Nginx → 隔离 API `GET /health/ready` | HTTP 200；PostgreSQL、Meilisearch、fallback、后台服务检查均 healthy |
| Playwright `/search` | HTTP 200，页面有内容 |
| Playwright `/product/nonexistent-oem-12345` | HTTP 404，页面有内容（未白屏） |
| 390px 窄屏搜索页 | 未发现横向溢出 |
| Playwright `pageerror` | 0 |
| 搜索页提交 `HY 15267` | `/api/public/oem-catalog/search` HTTP 200；UI 显示空结果状态 |

## 限制与结论

- 证实候选镜像的 TLS 入口、SPA 回退、Nginx 到同 revision 隔离 API 的反向代理、readiness 以及一次浏览器搜索交互可工作。
- 搜索返回空结果，故本次没有验证正向命中卡片、详情跳转、图片加载；不能把它计为真实产品数据的完整功能验收。
- 未覆盖管理员登录/后台、浏览器网络请求全量错误、完整 Playwright E2E/视觉套件、Cloudflare/公网证书/CDN、生产数据库和生产对象存储。
- 裸启动候选镜像会因缺少 `/etc/nginx/certs/server.crt` 退出；这是预期部署契约，正式 Compose 已挂载该证书目录。本次通过只读挂载本机自签名演练证书完成验收。
- 候选仍基于 dirty 源码且未部署；生产仍为 **NO-GO**。

## 工具

- CodeGraph（上下文、精确文件切片、隔离测试路由与配置定位）
- PowerShell、Docker CLI（只读 inspect/health 与临时候选容器运行/清理）
- Playwright Chromium（候选页面、只读搜索交互、窄屏与运行时异常检查）
- Trivy 报告 JSON（后续基础镜像漏洞风险筛查）
