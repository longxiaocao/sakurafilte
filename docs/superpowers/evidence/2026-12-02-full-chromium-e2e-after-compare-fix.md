# 2026-12-02 比较流程修复后的完整 Chromium E2E

## 执行范围

- 目标仅为隔离 Compose 项目 `sakurafilter-e2e`，前端 `http://localhost:58080`、后端 `http://localhost:55148`、数据库 `sakurafilter_e2e`；测试连接和 Docker 容器身份由隔离环境变量闸门提供。
- 命令：`npx playwright test --project=chromium --workers=1`（在 `frontend/` 目录运行）。
- 串行执行以降低登录限流与共享测试数据竞争；没有关闭生产限流，也未触碰生产服务、生产数据库、正式 R2 桶或凭据。

## 结果

- 243 项收集：241 通过、2 跳过、0 失败，耗时 8.9 分钟。
- 通过场景覆盖：管理员核心模块与字典导航、产品管理筛选联想及 D4/H4 条件、OEM 目录与批量对比、图片上传/替换/删除路径、公开批量查询和详情返回、鉴权安全、ETL 导入/暂停恢复/取消、乐观锁冲突、Meilisearch 降级、分页与窄屏、主题/i18n、SEO SSR、功能 smoke 与视觉回归。
- 两个跳过项属于 `real-meili-failover.spec.ts` 中“Meili 正常 provider”与“Meili 恢复回切”场景。跳过条件是隔离数据库对 `filter` 的搜索总数为 0（测试文件在 `aggregateSearch.total === 0` 时显式跳过），不是 Meili 健康失败；本轮只读检查显示隔离 API 与 Meili 均 healthy，但同一查询确实返回 `total=0`。因此正常/恢复后的“有命中结果”路径尚未验收。另有真实停止 Meili 后 PG 降级、Meili 启动恢复和恶意上传等场景通过。
- 补充前端验证：`npx vitest run tests/unit/` 为 295 通过、1 跳过；`npx vitest run tests/contract/` 为 12/12 通过；`npm run type-check` 通过。单元测试仍输出既有未注册 Element Plus 组件警告和 Browserslist 数据过期警告。
- 该结果确认上轮比较流程修复后完整 Chromium 集合没有新增失败；它不覆盖 Firefox/WebKit，也不替代生产配置、生产数据和外部网络验收。

## 后续

- 维持未提交工作区原状；报告文件仅作为本次回归证据。
- 继续处理执行清单中生产 Compose 来源统一、运行镜像漏洞处置、外部 R2/TLS/备份恢复及回滚门槛。当前生产状态仍为 **NO-GO**。
