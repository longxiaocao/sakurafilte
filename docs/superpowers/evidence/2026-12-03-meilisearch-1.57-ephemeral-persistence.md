# Meilisearch 1.57.0 临时卷重建持久性验证（2026-12-03）

## 环境

- 候选镜像 digest：`sha256:91bf09897482c17205c8faeca8daa8d57999fb9de20d862763cdfa92ba4ec790`。
- 新建、带 `purpose=ephemeral-meili-persistence-test` 标签的 Docker 命名卷；只挂载到本轮 Meilisearch 容器的 `/meili_data`。
- 使用 Docker `--internal` 网络，无宿主端口；根文件系统只读，`/tmp` 使用 tmpfs；API 请求使用一次性 master key。
- 未挂载或连接任何生产数据卷、数据库、现存候选网络、MinIO 或 R2。

## 操作与结果

1. 首次启动候选后创建临时索引、添加文档并搜索命中：通过。
2. 停止并删除容器（保留本轮命名卷），使用相同镜像、临时 key 与该卷重新创建容器。
3. 重新启动后查询原索引，文档 `persist-1` 仍命中：通过。
4. 按精确容器名清理容器；仅在检查到预期 ownership label 后删除本轮命名卷，并删除内部网络。

## 结论与边界

- 这验证了 Meilisearch 1.57.0 在一个空白本地卷上的容器重建持久性；不等于从 1.12 升级现有索引、从 dump/备份恢复、与当前 API 的兼容性或真实恢复副本规模下的重建性能验收。
- 不改变生产 GO/NO-GO 结论。生产数据、正式 Meili 索引和容器均未触碰。

## 工具

- Docker CLI（internal network、带标签临时命名卷、候选容器重建、容器内 HTTP API 验证）；PowerShell。
