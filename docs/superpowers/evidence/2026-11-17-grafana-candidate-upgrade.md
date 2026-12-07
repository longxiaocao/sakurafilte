# Grafana 候选升级隔离验证

## 候选镜像

- 生产当前镜像保持 `grafana/grafana:11.2.0`，未修改或重启。
- 经镜像代理检查，Grafana `latest` 解析为 13.3.1，镜像 digest 为 `sha256:0615ec4fbd4072004b7d86b46ded63013a74b7d6eb1119273dd89e8fa25c13cf`。
- 扫描使用 Trivy 0.76.2、漏洞库 v2；`UpdatedAt=2026-11-16T18:50:18Z`，`NextUpdate=2026-11-17T18:50:18Z`，扫描时间为 `2026-11-17 18:59 +08:00`，数据库仍有效。
- 完整 JSON：`trivy-grafana-13.3.1-latest-20261117.json`。

## 扫描结果与判断

- Critical：0；High：7 个唯一 CVE；Medium：12；Low：1。
- Grafana 主程序 `usr/share/grafana/bin/grafana` 和 Alpine 3.24.3 OS 包均无 Critical/High；旧版 CVE-2024-9264 已不再命中。
- High 命中均位于内置数据源插件 Go 二进制，包括当前 provisioning 启用的 Prometheus datasource；CVE 为 CVE-2026-78661、CVE-2026-78669、CVE-2026-111943、CVE-2026-78667、CVE-2026-97031、CVE-2026-21728、CVE-2026-28377。因 Prometheus 插件实际启用，不能只按“内置但未使用”接受这些项。
- 镜像代理可解析 13.3.1；查询 13.3.2 和 13.4.0 返回 denied，Docker Hub tag API 超时。未将不存在/不可获取的版本当作修复版本，也未修改 Compose。

## 隔离升级演练

- 创建仅供本轮使用的临时 Docker volume；在 loopback `127.0.0.1:53002` 上运行生产现用 11.2.0 镜像，挂载只读 provisioning 配置，容器 readiness 为 `database=ok`，并验证 API 返回 1 个 Prometheus datasource。
- 停止 11.2.0 候选后，以 Grafana 13.3.1 复用该临时 volume 启动。升级后 readiness 仍为 `database=ok`，API 仍返回 1 个 Prometheus datasource。
- 临时容器与 volume 均已清理；镜像与 JSON 扫描报告保留。本演练未挂载生产 volume、未连接生产 Prometheus，也未验证生产数据/仪表盘/告警/插件及外部访问行为。

## 结论

Grafana 13.3.1 可作为升级候选继续评估，并通过了空白隔离数据库及 provisioning 的基本启动迁移验证；由于当前 Prometheus 插件仍有 High，且真实仪表盘、告警、生产 Grafana 数据和回滚未覆盖，不能据此关闭安全门槛或替换生产服务。生产继续 NO-GO。
