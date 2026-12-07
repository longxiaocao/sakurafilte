# 2026-11-29 隔离前端回归验收

## 范围与安全边界

- 所有浏览器测试均访问独立 `sakurafilter-e2e` Compose 栈（前端 `127.0.0.1:58080`、API `127.0.0.1:55148`）；没有访问生产站点、正式数据库或 R2。
- 未停止或重建容器，未改动数据库记录、对象存储、凭据或网络设置。
- 后台只读矩阵通过单次测试登录并复用 JWT；矩阵只导航/读取页面、执行列表筛选和清空条件。

## 验收结果

| 验收项 | 命令/范围 | 结果 |
|---|---|---|
| 产品管理高级筛选交互 | `admin-products-advanced-filter.spec.ts`，联想、应用后保持、清空、D4/H4 参数提交 | 2/2 通过 |
| 管理员模块只读浏览器矩阵 | `admin-module-regression.spec.ts`，23 个后台页面路由、筛选面板及 OEM 目录 MR.1 空值展示；单次登录、复用 JWT | 5/5 通过；页面加载均低于用例 5 秒阈值，未捕获页面脚本异常或 HTTP 4xx/5xx |
| 窄屏浏览器 | `real-ui-theme-i18n-mobile.spec.ts` 的 375px 搜索、详情、对比及导航用例 | 4/4 通过 |
| 公共搜索与批量查询 | `public-search-flow.spec.ts`、`public-batch-results.spec.ts` | 12/12 通过；包括搜索错误态、详情、导航、批量命中/未命中区块、完整快捷新建表单及移动布局 |
| 前端静态检查 | `npm run type-check`、`npm run lint` | 均退出码 0 |
| 前端单元/契约测试 | `npx vitest run tests/unit/ tests/contract/` | 28 个测试文件、293 项通过 |
| 前端生产构建 | `npm run build` | 退出码 0；Rollup 提示第三方注释位置及 router 静态/动态导入并存，未阻断构建 |

## 验收中观察到的事项

- 后台矩阵首次使用聊天中提供的管理员凭据登录隔离栈时得到 401；未对生产端点重试或进行密码猜测。改用仓库隔离 E2E 配置内置的测试管理员凭据后，矩阵单次登录成功且 5/5 用例通过。凭据本身不记录于此。
- Vitest 输出了组件未注册的 Vue 警告（如 `ErrorBoundary`/ETL 组件测试中的 Element Plus 图标与组件）；相关测试仍通过。此类测试装配警告可后续单独清理，不构成当前构建或断言失败。
- 构建仍提示 `@vueuse/core` PURE 注释位置无法解析，以及 router 同时静态/动态导入；本轮未调整打包结构。
- 后端验证补充：`dotnet test tests/SakuraFilter.Api.Tests/SakuraFilter.Api.Tests.csproj --filter "Category!=Integration"` 723/723 通过；`dotnet test tests/SakuraFilter.Etl.Tests/SakuraFilter.Etl.Tests.csproj` 75/75 通过；`dotnet build SakuraFilter.sln --no-restore` 0 警告、0 错误。API 集成测试未在本轮执行，以免清空/重置当前隔离 E2E 数据库。
- 生产运行镜像扫描补充：Trivy 0.76.2 漏洞库成功从 GHCR 刷新（DB `UpdatedAt=2026-11-29 12:59 UTC`，本机下载约 2026-11-29 16:50 UTC；扫描时间 2026-11-30 00:50 +08，仍在 DB 有效期内）。对本机已存在的生产 API/Web/PostgreSQL/Meilisearch/MinIO/Grafana/Prometheus 镜像只读扫描，不拉取、不重建容器：API 0 Critical/High；Web 3 Critical、74 High（61 个唯一 ID）；PostgreSQL 1/63（62 唯一）；Meilisearch 2/21（12 唯一）；MinIO 9/127（78 唯一）；Grafana 9/137（85 唯一）；Prometheus 4/112（56 唯一）。这些是扫描器对镜像的原始匹配，尚未按组件实际可达性、运行功能、修复版本及缓解逐项评审，不能据此判定每项可利用，也不能视为风险已接受；须完成风险处置矩阵后才可解除此门槛。
- 这些结果是当前工作树在隔离栈上的验收证据，不等同于冻结候选镜像的完整回归，也不关闭 TLS、独立 R2、生产网络边界、备份恢复/异地保护、镜像来源与漏洞审查、生产回滚和发布窗口等上线门槛。生产状态继续 **NO-GO**。
