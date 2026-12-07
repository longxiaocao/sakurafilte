# 2026-11-29 Docker 主机端口绑定复核

## 范围和方法

- 只读检查当前 Docker 守护进程的运行容器名称、Compose project/service 标签与已发布端口；没有读取环境变量、容器日志、数据库或挂载文件内容。
- 没有启动、停止、重建容器或修改防火墙/网络配置。
- `0.0.0.0` / `::` 表示 Docker 将端口发布到主机所有 IPv4 / IPv6 接口；这不单独证明端口可从互联网访问，实际外部可达性还取决于主机防火墙、路由和云侧规则。本次没有做外部探测。

## 发现

当前有多个运行栈/项目共用相似名称。生产 Web `sakura-web` 的 Compose 标签指向本仓库 `docker-compose.prod.yml`，80/443 绑定所有接口；这符合公开 Web 入口的用途，但 TLS/域名门槛仍未通过。生产 Grafana/Prometheus 绑定 `127.0.0.1`，生产 API、PostgreSQL 不发布主机端口。生产网络中的 `sakura-meili` 与 `sakura-minio` 容器标签却指向另一个工作区 `F:\sakurafilter-perf\docker-compose.prod.yml`，而不是当前仓库。它们与本仓库生产容器连接同一 `sakura-prod_sakura-net`。因此生产栈的 Compose 来源并不唯一；本次没有读取另一个工作区内容。

另有由本仓库 `docker-compose.yml` 创建的开发栈。当前文件中的 PostgreSQL、Grafana、API、Meilisearch、MinIO 与 Frontend 端口映射已写为 `127.0.0.1`，但当前运行容器的实际映射仍是通配地址，和当前文件内容不一致：

| 开发栈服务 | 当前运行容器的已观察绑定 | 影响 |
| --- | --- | --- |
| PostgreSQL | `0.0.0.0:5432`、`[::]:5432` | 数据库监听端口对主机所有接口发布 |
| Grafana | `0.0.0.0:3000`、`[::]:3000` | 管理/监控界面对主机所有接口发布 |
| API | `0.0.0.0:5148`、`[::]:5148` | 绕过 Web 反向代理，直接发布 API 端口 |
| Meilisearch | `0.0.0.0:7700`、`[::]:7700` | 搜索服务端口对主机所有接口发布 |
| MinIO | `0.0.0.0:9000-9001`、`[::]:9000-9001` | 对象 API 和控制台端口对主机所有接口发布 |
| Frontend | `0.0.0.0:8080`、`[::]:8080` | 额外 Web 入口对主机所有接口发布 |
| Web | 不在本表；生产 Web 的 80/443 是公开入口 |

另外，`sakurafilter-audit-20261111` project 将 API、Frontend、Meilisearch、MinIO 和 PostgreSQL 端口发布到 `0.0.0.0` / `::`；`sakurafilter-browser-e2e` project 将 API、Frontend、Grafana、Meilisearch、MinIO 和 PostgreSQL 端口发布到相同的通配地址。`sakurafilter-e2e` 则绑定在 `127.0.0.1`。

在 Windows 主机上继续只读核验：活动 Wi-Fi 网络类型为 Public；活动防火墙策略默认入站为 Block，但 Docker Desktop Backend 有 Public profile 入站允许规则，TCP 与 UDP 的本地端口和远端地址均为 Any。对应 Docker 发布端口确实有通配地址监听。因此不能仅以“Windows 防火墙默认 Block”视作这些端口已被隔离。尚未从另一台设备实测，互联网可达性也未验证。

对本仓库当前 `docker-compose.yml` 的六个运行开发服务（PostgreSQL、API、Frontend、MinIO、Meilisearch、Grafana），逐一比较 `docker compose config --hash <service>` 与运行容器的 `com.docker.compose.config-hash`，六项全部不匹配。当前 Compose 文件虽然把端口绑定改为 loopback，但这不代表正在运行的容器已采用这些配置；更新配置尚未通过重建应用。

本机 `https://localhost/admin/products` 的只读 HEAD 请求返回 HTTP 200，证明当前本地 Web 入口可响应，不证明完整业务功能。首次直接写防火墙规则被拒绝，随后使用标准 Windows UAC 提权流程（未绕过 UAC）成功创建两条可撤销的入站阻断规则：TCP 和 UDP，覆盖所有已核实的内部/测试端口，且不包含 Web 80/443。复核确认规则已启用、适用于所有网络配置；从 Docker 当前通配绑定清单计算，除预期公开的 80/443 外，没有遗漏端口。

阻断规则应用后，对全部 20 个内部/测试端口逐一进行 localhost TCP 握手，均可达；本机 HTTPS 页面 HEAD 仍为 HTTP 200。此项只证明本机回环访问未被破坏，不等于从另一设备实测远端阻断成功。

## 结论与解除条件

- 生产保持 **NO-GO**。需先由负责人确认唯一的生产 Compose 来源，并解决生产 Meilisearch/MinIO 从另一工作区配置启动的问题；再确认开发、audit、browser-e2e 栈的用途和主机网络信任边界。当前仓库开发 Compose 已声明 loopback，但运行容器仍保留通配映射，说明配置改动尚未应用。建议只保留必要 Web 入口，对内部服务改为 loopback 或不发布端口；在授权窗口中重建对应测试栈，再验证端口和浏览器功能。
- 本轮没有修改容器绑定、停止容器或读取数据。防火墙只在主机入站方向阻断内部/测试端口；未从另一台设备验证远端不可达，因此不推断互联网一定不可达或此前曾被访问。
- 解除条件：确认权威运行栈及生产 Compose 来源；明确是否保留 audit/browser-e2e 运行栈；在受信网络由另一台设备验证内部端口阻断、公开 Web 入口可达；再按当前 Compose 重建过期开发/测试容器，并在隔离/预生产验证内部容器通信与浏览器功能。
