# 2026-12-03 PostgreSQL 18 本地镜像安全初筛

## 范围

- 仅扫描本机已有的 `postgres:18-alpine` 镜像，不拉取、不重标记、不启动容器，也未连接任何数据库。
- 候选镜像 ID：`sha256:0115267ab5a509022df9319c77be365cef335adb71556c75f60f5360ee247e71`；镜像创建时间为 2026-11-18；基础系统 Alpine 3.24.4。
- Trivy 0.76.2，使用本地漏洞数据库（`trivy version` 显示数据库更新时间 2026-12-02 19:16 UTC），扫描器只启用漏洞扫描。
- 生产 PostgreSQL 当前仍为 `postgres:16-alpine`，image ID `sha256:cf78e76683b9ca8c5733cbbdce6c9262b45b6767934dd0a95e671f9a0fc20685`；本次没有替换或重启。

## 结果

| 镜像目标 | Critical | High | 主要命中 |
|---|---:|---:|---|
| PostgreSQL 18 Alpine OS 包 | 0 | 14 | BusyBox、OpenSSL、libxml2 等；报告已列出可修复包版本 |
| `/usr/local/bin/gosu` Go 标准库 | 1 | 25 | `CVE-2025-68121` Critical；Go stdlib 为 v1.24.6 |

与 12 月 3 日生产 PostgreSQL 16 镜像报告（1 Critical / 70 High）比较，18 镜像的本地扫描命中较少，但仍有 1 Critical / 39 High，且并非同一 PostgreSQL 主版本。该差异只能作为候选筛查，不能据此直接升级。

## 阻塞与结论

- `postgres:18-alpine` 镜像创建于 11 月 18 日，OS 包已落后于 Trivy 当前数据库列出的修复版本；本机未找到更新的 PostgreSQL 17 镜像。
- Docker Hub registry 元数据访问失败（IPv6 连接超时；curl IPv4 连接也超时），因此不能获得或验证官方新 digest，也没有执行 `docker pull`。
- 未对隔离恢复备份做 PG16→PG18 迁移、扩展兼容、回滚和应用回归；重大版本升级保持未批准、未执行。
- 下一步应在 registry 网络恢复后，按不可变 digest 获取受支持的 PG17/18 官方候选，先更新 OS 安全包并复扫，再用独立恢复副本验证升级/回滚。生产仍为 **NO-GO**。

## 工具

- Trivy 0.76.2 离线镜像扫描、本地 Docker 镜像元数据查询
- Docker Hub registry 元数据连接检查（失败；未下载镜像）
- PowerShell / Git 工作区状态只读检查
