# Windows Docker 发布端口防火墙复核

## 检查范围

- 只读检查 Windows ActiveStore 防火墙 profile、入站 Allow 规则及当前正式样式容器的 Docker 端口映射；未修改防火墙、容器、网络或数据。
- 检查时间：2026-11-18（Asia/Shanghai）。

## 初始只读检查结果

- Domain、Private、Public profile 均启用，默认入站动作为 Block。
- ActiveStore 同时存在启用的 `Docker Desktop Backend` 入站 Allow 规则，Profile 为 Public，协议分别覆盖 TCP/UDP，LocalPort 与 RemoteAddress 均为 Any，程序为 Docker Desktop 后端。
- 当前正式样式 `sakura-grafana` 将容器 3000 映射到宿主机 3100，`sakura-prometheus` 将容器 9090 映射到宿主机 9090；两者的 HostIp 均为空，即绑定全部宿主机接口。
- 因 Docker Desktop 后端的 Public profile Allow 规则范围为 Any，单凭 profile 默认 Block 不能证明 3100/9090 已被防火墙阻断。当前证据也不能证明这些端口确实可从外部网络访问；需要从非管理网络受控探测，或由负责人确认监控端口只需本机/管理网访问后，采用窄范围规则/loopback 映射并复验。

## 后续候选配置收紧

- 已将 `docker-compose.prod.yml` 中 Prometheus 9090 和 Grafana 3100 的宿主机绑定收紧为 `127.0.0.1`；`docker compose ... config --format json` 确认两者均只绑定 loopback，`config --quiet` 与 `git diff --check` 通过。
- 本次没有添加防火墙规则，没有重启或重建现有服务，也没有进行外部网络探测。现有运行容器仍保留原有全接口绑定，直到批准的发布窗口执行配置更新并复核。

## 结论

候选部署配置已采用本机 loopback 限制，但运行态尚未切换，故生产网络边界门槛仍未关闭。后续需在窗口部署该配置，并从本机确认监控访问可用；若存在管理网远程访问需求，需另行采用明确的 VPN/管理网地址，不能恢复全接口绑定。
