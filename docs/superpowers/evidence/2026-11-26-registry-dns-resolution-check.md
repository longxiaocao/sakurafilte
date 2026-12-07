# 2026-11-26 官方 Registry DNS 与 manifest 只读核验

## 结果

- 对官方引用执行只读 `docker buildx imagetools inspect`，均失败：
  - `getmeili/meilisearch:v1.57.0`
  - `grafana/grafana:13.3.1`
  - `prom/prometheus:v3.16.0`
- 错误发生在对 `registry-1.docker.io:443` 发起 HEAD 请求期间，连接超时；没有取得任何官方 manifest/digest，没有拉取镜像。
- Windows 当前 WLAN DNS 配置为 `10.0.0.1`。通过系统解析以及显式指定 `1.1.1.1`、`8.8.8.8` 查询时，`registry-1.docker.io` 均返回 A 记录 `31.13.85.169`，AAAA 查询返回 `2a03:2880:f11c:8083:face:b00c:0:25de`；这两个地址落在 Meta 网络段，与 Docker Hub Registry 访问不符。经 Cloudflare DNS-over-HTTPS 交叉查询失败（TLS 建连失败）。当前证据只能说明本机 DNS 查询路径结果异常且外部 Registry 连接不可用，不能仅据此判断是路由器、运营商、终端代理还是其他网络设备导致。
- Docker daemon 当前配置 Registry mirror `https://docker.m.daocloud.io/`。它可解释本地镜像出现 Daocloud digest 别名，但镜像代理缓存/转发不是官方 manifest 或签名来源证明。
- Docker Hub 镜像来源/digest 验收继续阻塞；不得以 Daocloud/其他代理 tag 作为官方来源证据。

## 安全边界

- 只进行 DNS/HTTPS manifest 只读探测，没有更改 DNS、hosts、代理、路由、防火墙或 Docker 配置。
- 没有拉取镜像、变更 tag 或触碰生产容器。

## 后续

- 由网络管理员核对 `10.0.0.1` 的 DNS 转发/过滤策略，确认 `registry-1.docker.io` 解析结果；网络恢复后重新从官方 registry 获取 manifest digest，再继续候选来源验证。
- 生产继续 **NO-GO**。

## 2026-11-26 后续只读复测

- Windows 系统 DNS 与显式指定 `1.1.1.1` 的查询当前均返回 A 记录 `74.86.228.110`、AAAA 记录 `2001::c085:4dbd`；这与前次记录的 Meta 网段结果不同，不能据此认定 DNS 路径已完全恢复。
- `docker buildx imagetools inspect docker.io/getmeili/meilisearch:v1.57.0` 仍失败，BuildKit 尝试连接 IPv6 `2a03:2880:f117:83:face:b00c:0:25de:443` 并超时；Windows `curl.exe -4 https://registry-1.docker.io/v2/` 也在 7 秒内超时，未取得 HTTP 响应。
- `docker buildx ls` 显示 `default` 与 `desktop-linux` 两个 builder 都使用 Docker driver/BuildKit 0.34.0；在当前 `desktop-linux` 和显式 `--context default` 下重复官方 manifest HEAD，均尝试连接 Meta 网段 IPv6 并超时。两套 Docker context 都复现，不能归结为单一 CLI context 配置。
- 因主机查询与 BuildKit 实际连接地址不同，现有证据只能确认 Registry 网络路径仍不可用且 DNS/解析路径表现不一致；不能把故障归咎于某一设备，也不能据此证明任何镜像来源。未拉取镜像或更改 DNS、hosts、代理、路由、防火墙及 Docker 配置。
- 下一步应核对 Docker Desktop/BuildKit 使用的 DNS 与网络出口，并由网络管理员同时验证 Windows 与 Docker Desktop 的官方 Registry IPv4/IPv6 可达性；恢复前继续禁止以 Daocloud mirror 代替官方来源证明。

## 2026-11-26 分层网络诊断

- 再次查询时，系统 resolver、显式指定 `1.1.1.1`、显式指定 `8.8.8.8` 三者对 `registry-1.docker.io` 均返回 A=`31.13.90.33`、AAAA=`2001::6ca0:a92e`；A 属 Meta 网段，AAAA 使用 `2001::/32` Teredo 前缀。答案在不同 resolver 间一致，但与该官方 Registry 目标不相符。
- 固定 DoH 地址以排除域名解析：对 `8.8.8.8:443` 请求 Google DNS-over-HTTPS、对 `1.1.1.1:443` 请求 Cloudflare DNS-over-HTTPS，均在 7 秒内超时；Windows 与 Docker 的代理配置均未设置。
- 当前 WLAN 默认路由为 IPv4 `10.0.0.1`、IPv6 链路本地网关 `fe80::767d:24ff:fe60:bee1`。这些只读证据显示 DNS/HTTPS 出口异常发生在主机网络路径上或更上游；仍无法仅凭本机证据区分路由器、网络运营方或其他透明过滤设备。
- 未改 DNS、路由、hosts、防火墙、代理或 Docker Desktop 设置；未拉取镜像。应由网络管理员检查 DNS 53/DoH 443 是否被重定向/过滤，以及双栈路由策略；修复后再运行官方 Registry manifest 验证。

## 切换网络后的复测

- 切换网络后，Windows 系统 resolver 与显式指定 `1.1.1.1`、`8.8.8.8` 的查询仍一致返回 A=`154.85.102.32`、AAAA=`2a03:2880:f10f:83:face:b00c:0:25de`。AAAA 属 Meta IPv6 网段；A 记录未能通过可信 DoH 验证其归属，故不推断其所有者。
- `curl.exe -4 https://registry-1.docker.io/v2/` 8 秒超时，无 HTTP 状态；`docker buildx imagetools inspect docker.io/getmeili/meilisearch:v1.57.0` 仍尝试连接上述 Meta IPv6 并超时，未取得官方 manifest/digest。
- 切网没有恢复 Registry 连接；未拉取镜像、改 DNS/路由/代理/防火墙或触碰生产服务。证据支持当前 DNS/Registry 出口路径仍异常，但不确定 A 记录归属或具体责任设备。

## Docker Hub 以外的官方来源核验

- Prometheus 官方仓库 `prometheus/prometheus` 的 `v3.16.0` README（`https://raw.githubusercontent.com/prometheus/prometheus/v3.16.0/README.md`）明确列出 Quay 与 Docker Hub 两个官方镜像来源；因此 Docker Hub 不是该镜像唯一的来源验证路径。
- `quay.io/prometheus/prometheus:v3.16.0` 的 OCI index manifest 可读取，index digest 为 `sha256:9332054523223e2ddc18d8101799d54a4a8d823b030c53216f063a6c117773cd`，其中 Linux/amd64 manifest digest 为 `sha256:89c1a644817e9ad70fa2af76c84898e327c1de7063735f962e8313b1e28672c3`。这为后续候选提供了官方 Quay 来源和不可变 digest，但尚未拉取或做应用兼容测试。
- Meilisearch 的 `ghcr.io/meilisearch/meilisearch:v1.57.0` 与 Grafana 的 `ghcr.io/grafana/grafana:13.3.1` manifest 查询均在获取匿名 token 时返回 403；`quay.io/grafana/grafana:13.3.1` 返回 401；Docker Hub tags API 请求超时。以上只表示本次路径未能取得 manifest，不据此断言这些镜像在对应 registry 不存在。
- 当前本地 Daocloud 命名的镜像仍不能替代官方 digest 校验：Meilisearch `latest` 的镜像 ID 为 `sha256:91bf09897482c17205c8faeca8daa8d57999fb9de20d862763cdfa92ba4ec790`，OCI version label 为 `v1.57.0`、revision 为 `1b782653f25c6ff70084c1a510cd6d2608af458d`；Prometheus `latest` digest 为 `sha256:e04987641b57704f408e31f6373ba4138ecf27cb4a165d24aabb6c38fddd0f06`；Grafana `latest` digest 为 `sha256:0615ec4fbd4072004b7d86b46ded63013a74b7d6eb1119273dd89e8fa25c13cf`。它们与已读取的 Quay Prometheus index/amd64 digest 不同，不能将本地镜像认定为该官方候选。
- 下一步可直接以官方 Quay digest 构建隔离 Prometheus 候选；Meilisearch/Grafana 则需继续找发布者认可的可达 registry、签名/证明或经可信网络取得官方 digest。任何镜像都不得仅凭 Daocloud tag/OCI labels 宣称来源已验证。

## 官方 Quay Prometheus 候选安全扫描

- Trivy 0.76.2 的漏洞数据库通过官方 `ghcr.io/aquasecurity/trivy-db:2` 更新成功，DB `UpdatedAt=2026-11-26T01:07:25Z`。
- 对官方 Quay Linux/amd64 manifest `sha256:89c1a644817e9ad70fa2af76c84898e327c1de7063735f962e8313b1e28672c3` 运行完整漏洞扫描（未使用 `--ignore-unfixed`）。Trivy 检查 `bin/prometheus` 与 `bin/promtool`，两者均报告相同 4 项 Go 漏洞：1 High、2 Medium、1 Unknown、0 Critical。
- High 项 `CVE-2026-78661`：`golang.org/x/net v0.61.0`，修复版本 `v0.62.0`；NVD 记录 CVSS 7.5，描述为 HTML 解析中对分段文本重复拼接导致 O(n²) 分配/复制。另有 `CVE-2026-97045`（Medium，x/net）、`CVE-2026-97054`（Medium，Go stdlib v1.27.3，修复版本含 1.27.4）及 `GO-2026-5932`（Unknown，x/crypto）。漏洞均在两个二进制里重复计数，按唯一 ID 计为 4 项。
- GitHub 官方 Prometheus Releases API 当前返回最新 release `v3.16.0`（2026-11-05）；该官方候选仍含上述高危依赖。需要确认利用路径并等待/取得修复版，再扫描后才可考虑采用；当前候选不得因来源已验证就直接部署。
- 本次只下载 Trivy 漏洞数据库并读取 Quay manifest/扫描镜像；未将该镜像拉入 Docker daemon、未运行服务、未修改生产环境。扫描结果不替代应用可达性分析与兼容测试。

## 工具

PowerShell `Resolve-DnsName`/`Get-DnsClientServerAddress`/`Get-NetRoute`、固定 IP 的 Google/Cloudflare DoH HTTPS 请求、Docker `buildx ls`/`context inspect`/`imagetools inspect`/`image inspect`/`info`、Windows `curl.exe -4`、Prometheus 官方 GitHub README/Releases API、Trivy 0.76.2、NVD API。
