# 宿主公开端口边界只读核验（2026-11-25）

检查使用 Docker inspect/ps、Windows TCP listener、`Get-NetConnectionProfile`、`Get-NetFirewallProfile` 与本机 LAN IPv4 TCP/HTTP 探测；未修改防火墙、容器、服务或数据。

## 网络状态

- WLAN 地址 `10.0.0.187`，网络类别为 `Public`，IPv4/IPv6 均有 Internet 连通性。
- Windows Domain/Private/Public firewall profile 均启用，入站默认动作均为 Block。此前 ActiveStore 已检查到 Docker Desktop Backend 存在 Public profile、远端 `Any` 的 Allow 规则；所以默认 Block 不能单独证明 Docker 发布端口被阻断。

## 生产入口及本机服务

| 端口 | Docker/宿主绑定 | 本机 LAN 地址探测 |
| --- | --- | --- |
| 80/443 | `sakura-web` 绑定 IPv4 `0.0.0.0`、IPv6 `::` | HTTP/HTTPS readiness 均返回 200 |
| 3100 | 正式 Grafana 仅绑定 `127.0.0.1` | LAN 不发布；loopback health 返回 200 |
| 9090 | 正式 Prometheus 仅绑定 `127.0.0.1` | LAN TCP 被拒绝；loopback health 返回 200 |
| 5148 | `sakurafilter-real-backend-1` 绑定 `0.0.0.0`、`::` | `10.0.0.187` 上 readiness 返回 200（Kestrel） |
| 3000 | `sakurafilter-grafana` 绑定 `0.0.0.0`、`::` | `10.0.0.187` 上 Grafana health 返回 200 |
| 5432 | `sakurafilter-real-postgres-1` 声明绑定 `0.0.0.0`、`::`；Windows PostgreSQL 18 服务 PID 同时持有 `0.0.0.0:5432` listener | LAN 地址 TCP connect 成功；不能据此确认连接落到哪个 PostgreSQL 实例或认证成功 |

此外，`docker ps` 显示多套 E2E/审计栈将前端、API、PostgreSQL、Meili、MinIO、Grafana 等端口映射到所有网卡；候选/回滚栈多为 loopback 绑定。具体列表应以本次只读检查及当前 Docker 状态为准，容器会随栈变化。

## 结论与安全处置

- 这台开发主机处于 Public 网络；多个非生产 API/监控/数据库服务从本机 LAN 地址可达。尚未从另一台设备或公网验证，因此不能声称公网可访问，也不能声称已被防火墙隔离。
- 正式 Grafana/Prometheus 的 loopback 绑定经本机 LAN 探测支持；但它们不抵消其它所有网卡绑定的风险。
- 上线前必须在受支持的管理策略下收窄 Docker Desktop Public 入站，限制不必要服务到 loopback/受信网段，并从独立设备验证 localhost/LAN/不可信外网矩阵。确认 Windows PostgreSQL 18 与 Docker 开发 PostgreSQL 的端口归属，避免同端口冲突/误连。
- 不要为了完成验收直接停止/重启这些栈或变更防火墙；可能中断本机其它工作，且需要管理员权限及确认保留的 LAN 访问范围。

生产结论仍为 **NO-GO**。
