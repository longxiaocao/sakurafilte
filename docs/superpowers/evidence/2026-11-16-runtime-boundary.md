# 生产与候选运行边界证据（2026-11-16）

## 存储配置差异

代码路径已核对：公开图片 `GET /api/public/images/{*key}` 注入当前 `IObjectStorage` 并通过 API 读流返回；key 通过白名单校验，存储读取异常对外返回 404。正式 API 在部署环境选择 R2 时，由服务注册使用 R2 endpoint、区域 `auto` 及 R2 bucket 建立对象存储实现；`R2__PublicEndpoint` 未配置时使用代码中的 bucket 默认 R2 地址。候选 revision 来自同一源码 revision，因此实现逻辑一致，但候选当前 provider/凭据与生产不一致，运行时路径尚未实际验证。

脱敏读取 Docker runtime 环境变量名和值状态后确认：

| 项目 | 正式 `sakura-api` | 隔离候选 `sakura-release-api-20261114` |
| --- | --- | --- |
| `Storage__Provider` | `r2` | `minio` |
| R2 endpoint/bucket | 已配置 | 未配置 |
| R2 access key/secret | 已注入 | 未注入 |
| MinIO endpoint/bucket | `minio:9000` / 已配置 | `minio:9000` / 已配置 |
| API 发布宿主机端口 | 无 | 无 |

正式 API 的 `R2__PublicEndpoint` 为空；R2 endpoint、bucket 和凭据存在。没有读取或记录任何凭据值。正式 `docker-compose.prod.yml` 可使用 `.env.prod` 成功渲染；渲染结果只记录服务、镜像、端口、挂载和环境变量名，不包含变量值。候选 API/Web 没有 Compose labels，无法从容器反查生成它的完整 Compose 文件，因此候选/生产 Compose 差异尚未完全闭合。

## API 运行参数/挂载差异

| 项目 | 正式 API | 候选 API |
| --- | --- | --- |
| DataProtection keys 挂载 | 有，named volume，可写 | 无 |
| `/backups` 挂载 | 有，bind mount，只读 | 无 |
| `/tmp/etl` 挂载 | 有，bind mount，只读 | 无 |
| ETL replay batch/poll 参数 | `500` / `10` | 未配置 |
| restart policy | `unless-stopped` | `no` |
| 健康状态 | healthy | healthy |

候选的健康状态只能证明当前隔离容器已启动，不证明它具备生产需要的数据保护、备份访问、ETL 文件读取或重启行为。正式配置中的备份和 ETL 挂载均为只读，候选应使用隔离的测试挂载/副本，而不是连接正式路径。

候选服务与正式服务使用独立 Docker 网络；候选 API 同网络有候选 MinIO。当前候选走 MinIO 而正式配置走 R2，不满足候选与生产存储配置一致的上线约束。不得将正式 R2 凭据直接复制给候选，也不得用正式 bucket 做 PUT/DELETE 探针；需要独立测试 bucket/prefix 和专用凭据后重新配置、重启候选并验证。

## 暴露面

- 正式 Web 绑定 `0.0.0.0:80/443` 与 `[::]:80/443`，符合公开 Web 入口预期。
- 正式 Grafana 绑定 `0.0.0.0:3100` 与 `[::]:3100`；Prometheus 绑定 `0.0.0.0:9090` 与 `[::]:9090`。
- Windows Domain/Private/Public 防火墙 profile 均启用，但默认入站动作显示 `NotConfigured`，未找到端口 3100/9090 的显式启用入站 Allow 规则。由于 Docker 发布端口、宿主防火墙及上游路由共同决定外部可达性，本机检查无法证明公网或非管理网络不可达。
- 在确认非管理网络不可达前，监控端口暴露保持 NO-GO；需要受控外部网络探测，或在获批变更窗口将端口限制到管理网/VPN/loopback 并验证。

## MinIO 依赖判断

正式 Compose 仍定义 MinIO，容器未映射宿主机端口且与 API 同属生产 Docker 网络。正式 API 的活动 `Storage__Provider` 为 `r2`；依赖注入按此选择 R2 配置构造的 `IObjectStorage`，底层虽复用 MinIO SDK/`MinioStorage`，endpoint 指向 Cloudflare R2。API 中后台存储配置测试端点仍直接创建 S3 客户端，因此不能仅凭主 provider 为 R2 断言 MinIO 容器已无消费者，也不能在本轮停止或退役。需进一步确认该测试端点是否使用生产 MinIO 配置及是否有其他运维消费者。

## 本轮结论

候选与正式对象存储配置不一致；监控服务的外部可达性未确认。阶段 2 未通过，整体 **NO-GO**。本轮只读，无容器重启、网络/防火墙变更、数据写入或凭据操作。
