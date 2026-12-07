# 2026-11-17 依赖安全修复与候选镜像复核

## 根因

`SakuraFilter.Cli` 的 `Microsoft.Extensions.Configuration.Json 8.0.0` 传递解析到 `System.Text.Json 8.0.0`。`dotnet list backend/SakuraFilter.sln package --vulnerable --include-transitive` 对该版本报告 GHSA-hh2w-p6rv-4g7w 与 GHSA-8g4q-xg66-9fp4。

当前资产图中没有 `Azure.Identity`、`Microsoft.Identity.Client`、`MySqlConnector` 或 `Pomelo.EntityFrameworkCore.MySql`，因此未对不存在的依赖做盲目升级。

## 修复

在 `backend/src/SakuraFilter.Cli/SakuraFilter.Cli.csproj` 增加显式 `System.Text.Json` `8.0.6` 包引用，仍保持 .NET 8 兼容范围，用于覆盖配置组件传递的 8.0.0 版本。

## 验证

- `dotnet restore backend/SakuraFilter.sln`：通过。
- `dotnet list backend/SakuraFilter.sln package --vulnerable --include-transitive`：8 个项目全部无漏洞。
- API 非集成测试：720/720 通过。
- ETL 非集成测试：74/74 通过。
- `dotnet build backend/SakuraFilter.sln --no-restore`：0 错误，0 警告。
- 生产 Docker 入口 `docker/Dockerfile.api`（`backend` 上下文）无缓存构建：通过。
- 候选镜像：`sakurafilter-api:candidate-665d8c4abdeb-secfix-20261117`。
- 候选镜像 digest：`sha256:bcbafe81e1f3a57b166a75a63af3bbecd412aad8f8b6cb76567610aaed501a8d`。
- Trivy（2026-11-17 04:22 +08:00，数据库更新时间沿用当前缓存）：0 Critical / 0 High / 0 Medium / 0 Low；明细见 `trivy-api-candidate-20261117.json`。

## 结论

依赖安全门槛已通过。工作树仍为 dirty，未提交、未替换生产容器；生产 GO 仍需完成 R2 独立探针、独立 Meilisearch 主路径验收、管理员只读浏览器矩阵、回滚演练及发布窗口确认。
