# 镜像来源与本地备份保护只读检查（2026-11-25）

## 官方镜像 manifest

使用 `docker buildx imagetools inspect` 对 Docker Hub 官方命名空间只读请求以下 tag：

- `docker.io/getmeili/meilisearch:v1.57.0`
- `docker.io/grafana/grafana:13.3.1`
- `docker.io/prom/prometheus:v3.16.0`

三次请求均无法连接 `registry-1.docker.io`（TCP 443 超时）。未取得 manifest digest；不得将镜像代理 tag/source 标签当成官方来源证明，也没有拉取或替换任何镜像。

## 本地备份保护

- 已有 2026-11-24 数据库备份的哈希与归档可读性另见 `2026-11-24-fresh-backup-restore-validation.md` 及本轮前次复核；本次不重复恢复。
- F: 为健康 NTFS 固定卷，剩余空间约 175 GB；`Get-BitLockerVolume -MountPoint F:` 返回 Access Denied，因此磁盘静态加密状态未验证。
- 备份文件继承 ACL：`Authenticated Users` 有 Modify，`Users` 有 ReadAndExecute；不能证明最小权限保密。
- 按任务名称/路径筛查未发现 SakuraFilter/PostgreSQL 备份任务；没有读取计划任务参数。自动备份调度未获证实。
- 未改 ACL、BitLocker、计划任务、备份文件或生产数据。

## 发布影响

镜像来源/digest、备份加密和访问控制、自动调度/成功告警仍是 NO-GO 项。后续需从可达的可信 registry 验证不可变 digest，并由管理员核验 F: 加密、收窄备份 ACL，确定 RPO/RTO 后再配置和验证自动备份。不得因单个本地 dump 可恢复而认定灾备就绪。
