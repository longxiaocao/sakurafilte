# 2026-12-02 源码 revision 闸门与回归记录

## 本轮处理

- 发现生产部署脚本允许 `ALLOW_DIRTY_DEPLOY=1` 跳过工作树检查，但镜像 OCI revision 仍取 `git rev-parse HEAD`。工作树内容若含未提交更改，镜像标签会错误地声称其内容对应干净 HEAD。
- 删除该绕过入口，生产部署现在无条件拒绝 dirty worktree；只有拉取后的已提交 HEAD 才能作为镜像 revision。
- 先在 `scripts/test-deploy-prod-scope.ps1` 增加回归断言并确认旧脚本失败，再更新部署脚本并确认通过。
- 实际调用部署脚本验证 dirty guard：退出码 1，停在来源校验步骤；未执行 fetch、备份、构建、停机、迁移或容器更新。

## 验证结果

- `pwsh -NoProfile -File scripts/test-deploy-prod-scope.ps1`：通过。
- `pwsh -NoProfile -File scripts/test-compose-loopback-bindings.ps1`：通过。
- Git Bash `-n` 检查 `scripts/deploy-prod.sh`、`scripts/migrate.sh`、`backend/migrations/run-migrations.sh`：通过。
- `dotnet test tests/SakuraFilter.Api.Tests/SakuraFilter.Api.Tests.csproj --filter FullyQualifiedName~PublicOemCatalogEndpointsContractTests`：1/1 通过。
- 指向隔离数据库 `sakurafilter_int_tests` 的 OEM 目录搜索集成测试：1/1 通过。
- 后端 `Category=Integration`：100/100 通过；连接仅指向隔离 E2E PostgreSQL 的 `sakurafilter_int_tests`。
- `dotnet test SakuraFilter.sln --no-restore --filter 'Category!=Integration'`：API 730/730、ETL 74/74 通过。
- 前端 `npm run type-check`、`npm run build`、`npm run lint`：通过；`npx vitest run tests/unit/`：27 个文件、286/286 通过。
- `npx vitest run tests/contract/`：12/12 通过。
- 前端测试仍输出 Vue Test Utils 未注册组件警告；构建输出 Browserslist 数据过期和 router 动态/静态双重导入警告。这些未导致失败，尚未作为本轮改动处理。

## 上线状态与边界

- 本轮没有提交或部署；候选仍是 dirty worktree，尚无可绑定本轮完整源码的不可变 API/Web digest。
- 当前生产运行镜像仍没有 `org.opencontainers.image.revision` 标签；MinIO 与 Meilisearch 的 Compose 来源仍指向 `F:\\sakurafilter-perf`，其余生产服务指向 `F:\\sakurafilter-real`。权威部署来源尚未统一。
- CodeGraph CLI `index` 与 `status` 显示 906 个文件索引已是最新；但 MCP `codegraph_status` 仍显示基于 2026-11-27 快照的 stale dirty hash，精确 `get_file_slice(scripts/deploy-prod.sh)` 返回“not found”，上下文检索仍误命中 `spike-test`。CLI 与 MCP 状态不一致，索引刷新/查询可用性尚未闭环；本轮未能从当前会话重启 MCP 服务。
- 未停止或重启任何容器，未改动生产数据库、生产卷、网络、Cloudflare 或正式 R2 对象。
- 结论仍为 **NO-GO**；下一项是分类审阅所有 dirty/untracked 源码、部署文件和候选测试产物，再冻结唯一候选 revision。
