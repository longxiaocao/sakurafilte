# Prometheus 候选镜像升级与漏洞复核

## 扫描基线

- Scanner: Trivy 0.76.2；数据库 v2 `UpdatedAt=2026-11-17T13:00:16Z`、`NextUpdate=2026-11-18T13:00:16Z`。两次扫描发生于 `2026-11-18 00:26` 与 `00:38 +08:00`，均在有效期内。
- 正式运行容器 `sakura-prometheus` 的 image ID 与本地 `prom/prometheus:v2.55.0` 相同：`sha256:378f4e03703557d1c6419e6caccf922f96e6d88a530f7431d66a4c4f4b1000fe`。
- 新鲜扫描报告：`trivy-prometheus-prod-v2.55.0-20261118.json`、`trivy-prometheus-latest-20261118.json`。

## 结果

| 镜像 | 版本 / digest | Critical | High | 结论 |
| --- | --- | ---: | ---: | --- |
| 正式镜像 | 2.55.0 / `sha256:378f4e03703557d1c6419e6caccf922f96e6d88a530f7431d66a4c4f4b1000fe` | 2 | 55 | 仍有大量旧版 Go 依赖告警 |
| 隔离候选 | 3.16.0 / `sha256:e04987641b57704f408e31f6373ba4138ecf27cb4a165d24aabb6c38fddd0f06` | 0 | 1 | 唯一 High 为主程序与 promtool 中 `golang.org/x/net v0.61.0` 的 CVE-2026-78661，修复版本为 `0.62.0` |

漏洞数按每个镜像去重后的唯一 CVE 统计。候选使用无 OS 层清单的轻量镜像，扫描覆盖 Go 二进制；不应将“0 个 OS 包漏洞”误读成整体零风险。

## 隔离功能验证

- `promtool check config /etc/prometheus/prometheus.yml` 返回 `SUCCESS`。
- 用候选镜像 3.16.0、只读挂载仓库 Prometheus 配置、`--network none`、无端口发布、无 named volume 启动；TSDB 使用容器临时文件系统并把 retention 缩短至 1 小时。
- 日志显示配置加载完成及 `Server is ready to receive web requests`；容器内 `/-/ready` 返回 `Prometheus Server is Ready.`。候选容器随后已删除。
- 此验证没有挂载/读取正式 `prometheus-data`，没有连接生产 API，也未验证从 2.55.0 直接读取生产 TSDB 后的完整查询/保留策略兼容。

## 上线判断

3.16.0 显著收敛现有漏洞，但 `CVE-2026-78661` 仍在实际运行的 Prometheus 主程序中，且端口 9090 当前发布到所有主机接口。镜像代理对 3.16.1/3.17.0 manifest 查询返回拒绝，故未假设存在修复版，也未更改 Compose。当前结果只用于候选选择；在获取含 `golang.org/x/net >= 0.62.0` 的受支持镜像并重扫、执行 TSDB 兼容及 dashboard 验证前，Prometheus 安全门槛仍未关闭，生产仍 NO-GO。
