# 2026-11-24 Docker 宿主机网络暴露面只读复核

## 检查范围

- 只读检查 Windows 当前网络配置、防火墙规则、Docker 已发布端口和本机 HTTPS 站点响应；没有改防火墙、容器、Compose、路由器或服务。
- `docker ps` 显示正式样式 Web `sakura-web` 将 80/443 发布到 IPv4/IPv6 所有网卡；同机还有 E2E、审计和开发容器发布多个主机端口。
- Windows 当前网络配置为 Public，活动网络名为“小丸子5G”。Windows 防火墙各配置文件均启用，但 `Docker Desktop Backend` 有两个启用的入站 Allow 规则，Profile 为 Public，分别允许 TCP/UDP 任意本地端口、任意远端地址。
- 已尝试仅为 Public profile 添加非网站 Docker 端口的 TCP/UDP 入站阻断规则（排除 80/443）；Windows 返回“拒绝访问”。复查确认两条规则均未创建，因此当前端口暴露状态没有改变。没有绕过管理员权限或继续尝试其他提权方式。
- 当前至少可见以下非正式 Web 服务发布到所有网卡：测试前端 58080/58081/58082、测试/审计 API 55148/55149/56149、PostgreSQL 55432/55433/56433、Meilisearch 57700/57701/57702、MinIO 59000-59003/59022-59023、Grafana 3000/53000/53001，以及开发后端 5148/8080。部分旧候选端口仅绑定 loopback。
- 本机 `https://localhost/health/live`、`/health/ready` 和 `/seo/SH56212` 均返回 HTTP 200；`/api/health/*` 返回 404，健康端点应以 Web 根路径访问。此项是宿主机本地探测，不代表外部网络访问测试。
- 对正式样式运行容器只读 inspect：Grafana 3100 与 Prometheus 9090 当前已绑定 `127.0.0.1`；API、PostgreSQL、Meilisearch、MinIO 无宿主机端口映射。API 仍为无 revision OCI label 的候选 tag，Web 仍为 `1.0.58-523eeb6` 且无 revision label；API、Web、PostgreSQL、Meilisearch、MinIO 均未启用只读 rootfs 或 `cap-drop`。这只是当前容器配置快照，不表示容器已被改动。

## 风险判断与限制

- Docker Desktop 入站规则与 Public 网络配置叠加，表明所有网卡发布的容器端口存在被同网段访问的现实风险；当前环境不能仅凭 Docker 端口映射声称这些服务只供本机使用。
- 尚未从独立外部网络探测，因此不能断言这些端口已从互联网可达；路由器/NAT/上游防火墙状态未知。
- 生产 Web 80/443 可能是有意开放的服务；测试、数据库、搜索和对象存储端口是否需对外开放尚无明确分类。为避免误断服务，本次没有擅自停容器或禁用 Docker 防火墙规则。
- 当前执行身份没有写入 Windows 防火墙策略的权限；需要由有管理员权限的会话应用策略，或改用受控容器网络配置。阻断规则未生效。
- `sakura-web` 的 80/443 对所有网卡开放，Grafana/Prometheus 已 loopback 限制，生产数据依赖服务未映射主机端口；但本机其他测试/审计栈仍有公开映射，且 Docker Backend 的 Public 入站规则范围是 Any。
- GO 前必须为每个监听端口确认业务所有者与必要来源范围：只供本机的端口应限制为 loopback；管理/测试端口应限制到 VPN/受信网段或关闭；生产网站端口则单独确认入口与防火墙策略，并做外部复测。

## 相关环境发现

- 旧回滚 Web 容器 `sakura-candidate-rollback-web-20261117-r2` 当前 Docker health 为 unhealthy；在容器内直接访问 `127.0.0.1/health` 返回 200，而 `localhost/health` 连接拒绝，符合 IPv6 localhost 解析与 IPv4-only listener 不匹配。该容器不是正式站点，但其 unhealthy 状态不能当成回滚容器通过健康检查。
- `C:` 与 `F:` 位于不同物理盘（C 为 NVMe、F 为 SATA HDD）；F 卷有约 193 GB 可用空间，但未发现 F: BitLocker 卷。它可作为额外本机盘副本的候选位置，但仍同处一台主机且当前没有静态加密证据，不是独立故障域灾备。
- 正式样式本地 Web `/health/live`、`/health/ready` 和 SEO 详情均通过。本机探测不能替代外部访问、R2/CDN 或发布窗口验收。

## 结论

生产仍为 **NO-GO**。当前最优先的网络门槛是明确公网与管理端口清单，并收敛 Public 网络下 Docker 入站规则和所有非必要发布端口；该操作需先确认依赖端口，避免中断现有服务。备份门槛仍未解除：最近 dump 为 2026-11-14，尚无已确认 RPO/RTO、自动备份告警或独立加密副本。
