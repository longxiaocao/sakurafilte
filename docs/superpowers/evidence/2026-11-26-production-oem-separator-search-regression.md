# 2026-11-26 生产 OEM 分隔符搜索回归

## 范围与结论

- 通过正式只读 API 对 `SH56212`、`SH 56212`、`SH-56212` 执行 `POST /api/public/search/aggregate`。
- 观测到结果总数分别为 87、5、1000；连字符写法产生了明显过宽的近似命中，属生产搜索缺陷。
- 修复已在工作树中完成：仅在 PostgreSQL 精确 OEM 补位确认存在对应 OEM 命中后，将带分隔符的数字 OEM 输入规范化再提交给 Meilisearch；无精确 OEM 命中的普通含数字短语保留原始查询。
- 生产容器尚未更新，当前生产仍运行旧 API 镜像；该修复目前仅在隔离测试库和测试 Meilisearch HTTP handler 验证，未部署。

## 验证

- 新增回归覆盖 `SH56212`、`SH 56212`、`SH-56212` 统一提交紧凑查询 `SH56212`。
- 新增回归确认无 OEM 命中的 `Hydraulic Filter 12345` 不被改写。
- `PostgresSearchProviderIntegrationTests`：38/38 通过，连接到专用 `sakurafilter_int_tests`。
- `SakuraFilter.Api.Tests`：821/821 通过，集成测试已启用，0 跳过。
- `dotnet build SakuraFilter.sln --no-restore`：成功，0 警告、0 错误。
- `scripts/test-deploy-prod-scope.ps1` 和 `scripts/test-compose-loopback-bindings.ps1` 均通过。
- `docker compose config --quiet` 及 `docker compose --env-file .env.prod -f docker-compose.prod.yml config --quiet` 成功；生产配置有 Compose `version` 弃用提示。
- `git diff --check` 通过。

## 安全边界

- 未写入生产数据库、Meilisearch 或对象存储。
- 未重启、替换或停止任何容器。
- 正式 API/Web 镜像仍缺少 `org.opencontainers.image.revision` 标签，且 API 当前运行 tag 与本次未提交源代码不同。
- 生产仍为 **NO-GO**；本证据不能作为部署或发布批准。

## 工具

CodeGraph MCP、PowerShell、Docker、HTTP 只读请求、`dotnet test`、`dotnet build`、Git。
