# 2026-11-26 生产运行态与候选来源只读复核

## 运行态

- `https://localhost/health/ready` 返回 HTTP 200。
- 443 当前证书 subject/issuer 均为 `CN=sakurafilter.local`，没有 SAN；用 `localhost` 作为目标名时验证错误仍为 `RemoteCertificateNameMismatch, RemoteCertificateChainErrors`。健康端点 200 不代表正常客户端 TLS 可用。
- `sakura-api` 环境变量中的 `R2__PublicEndpoint` 仍未配置。
- 当前运行的 API/Web 容器仍分别使用 `sakurafilter-api:candidate-r2-public-20261121-5943647-v2` 与 `sakurafilter-web:1.0.58-523eeb6`；两者 OCI revision 标签为空。

## 镜像来源观察

- 当前生产容器的本地镜像 RepoDigest 有官方命名引用，但 Meilisearch、Grafana、Prometheus、MinIO、PostgreSQL 镜像也保留 `docker.m.daocloud.io` RepoDigest 别名；本机 tag/digest 不能独立证明上游官方 manifest 来源。
- 2026-11-26 对候选 Meilisearch 1.57.0、Grafana 13.3.1、Prometheus 3.16.0 的官方 Docker Hub manifest 查询因 DNS/连接异常失败；详情见 `2026-11-26-registry-dns-resolution-check.md`。

## 安全边界与结论

- 本轮没有替换、重启容器，没有写生产 DB、Meili、R2，也没有改证书、DNS、防火墙或凭据。
- 健康检查通过不关闭 TLS、R2 和来源核验阻塞；生产仍 **NO-GO**。

## 工具

PowerShell SslStream/HTTPS、Docker inspect/image inspect、DNS 与 Registry 只读探测。
