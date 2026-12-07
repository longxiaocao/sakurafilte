# 生产 TLS 与 R2 公共 endpoint 只读复核（2026-11-25）

## TLS 证书

只读读取 `sakura-web` 当前挂载证书并对 `127.0.0.1:443` 做 TLS handshake（不绕过后取证书链状态）：

- Subject/Issuer 均为 `CN=sakurafilter.local`，为自签名证书；证书没有 Subject Alternative Name。
- 有效期为 2026-08-22 至 2027-08-22，尚未过期；但对 `localhost` 和 `10.0.0.187` 都是 `RemoteCertificateNameMismatch` + `RemoteCertificateChainErrors (UntrustedRoot)`。
- TLS 1.3 handshake 可建立；正常 Windows HTTPS 客户端验证失败。`Invoke-WebRequest` 不忽略证书错误时，`https://localhost/health/ready` 和 LAN IP URL 均握手失败。
- 仅 `sakurafilter.local` SNI 时没有名称不匹配，但仍以 `UntrustedRoot` 失败。此自签名证书不能作为生产受信 TLS 证明。

未更换证书或重启 Nginx。生产上线需真实域名、受信 CA 完整链及 SAN 覆盖正式主机名，并从外部客户端验证；本机没有公网域名的情况下不能闭环生产证书验收。

## R2 公共 endpoint

- `sakura-api` 环境变量中存在 `R2__PublicEndpoint` 键，但值为空；只记录设置状态，没有输出 R2 endpoint、bucket URL 或任何凭据。
- 现状不能证明公开图片 URL/CDN 直出已启用，应用图片代理回退仍可能是实际路径。生产图片表为空；不得对正式桶进行对象写入测试。需要独立测试桶/前缀与专用凭据，或在获得公网域名并配置公开域后再验收。

## 结论

生产继续 **NO-GO**。本轮只执行容器证书读取、TLS handshake、配置变量存在性检查和 HTTPS GET；没有写 R2/数据库，没有改证书、防火墙、容器或数据。
