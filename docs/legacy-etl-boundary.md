# Legacy ETL 边界

当前正式 OEM 数据导入以 OEM NO 1 为业务锚点，必须按以下顺序执行：

`staging -> clean -> catalog`

三份 Excel 的原始行先进入 `staging`，再由清洗函数合并和去重，最后发布到 `catalog`。MR.1 尚未由客户定义，因此正式导入不得生成或填充 MR.1；ADR #103 / 迁移 069 进一步收口 legacy 投影：`public.products.mr_1` 恒 NULL，真实 MR.1 的唯一载体是 `catalog.oem_mr1_mappings`（当前 0 行）。

`EtlImportService` 以及 `/api/etl/*`、`/api/admin/etl/trigger` 曾是旧版 JSONL 导入兼容入口（**ADR #71 已正式退役删除**，见文末阶段 F）。它们直接写入 legacy `products/xrefs/apps` 表，不是本次三份 Excel 的正式导入路径。新增导入功能不得复用这些入口。

在 legacy 入口完全下线前，保留鉴权、限流和现有兼容行为；生产导入检查清单必须明确确认没有调用这些端点。

## 正式导入入口（2026-12-30，ADR #68）

- 后台「数据导入」页（`/admin/etl`）顶部已提供正式导入卡片（`OemCatalogImportCard.vue`）：下载三类 Excel 模板（`specs` / `oem-numbers` / `applications`），上传后创建异步任务，按 `staging -> clean -> catalog` 顺序执行并轮询展示每阶段结果。
- 对应 API 为 `/api/admin/oem-import/*`（`template` / `upload` / `jobs` / `jobs/latest` / `jobs/{jobId}`，见 [api-contract.md §4.3.1](./api-contract.md)），与 4.3 legacy ETL 端点、`EtlImportService` 在代码层完全隔离；`catalog-write-boundary.test.ts` 的 ADR #68 守卫锁死该隔离。
- 客户及运维的正式数据导入一律使用该入口；旧版表单与 `/api/admin/etl/*` 仅保留为历史兼容，待阶段 D 统一下线。

## 写路径收敛状态（2026-12-29，ADR #67）

- 后台 OEM 3 排序/白名单管理（`/api/admin/xrefs/reorder` 的 `POST/PUT/DELETE /items` 与 `POST /` 批量排序）已收敛到 catalog 写入：同一事务内先写 `catalog.oem_cross_references` + `catalog.oem_cross_reference_admin`，再由 `catalog.sync_public_xref` 派生同步 `public.cross_references`，并在 `public.search_index_pending` 入队索引重建。
- `public.products.catalog_product_id` 与 `public.cross_references.catalog_xref_id` 是投影回指列：前者在迁移 066 中按 `catalog.normalize_oem_no1(oem_no_normalized)` 回填，后者在首次经管理端写某条交叉号时按「目录交叉号收编/补建」回填。
- `EtlImportService` 是当前唯一保留的「直接写 public」兼容写入方，只写 public 投影、**不反向写 catalog**（反向写会让真相源出现第二写入口，ADR #61 已排除该方案）。因此 legacy ETL 被显式排除在「public 完全由 catalog 派生」的保证之外：
  - 禁止对已有 catalog 数据的生产库调用 legacy ETL；生产迁移/补数一律走 `staging -> clean -> catalog`。
  - 如历史运维任务必须调用，调用前备份、调用后执行 `scripts/check-catalog-public-consistency.sh` 只读巡检并人工核对差异；出现分叉时以 catalog 为准修复 public 投影。
- 写边界由 `frontend/tests/unit/catalog-write-boundary.test.ts` 的 ADR #67 守卫锁死：xref 管理端点不得再出现直接写 `public.cross_references` 的 DML，legacy ETL 端点必须保留鉴权与限流，正式导入链路（`StagingImportService` / `StagingCleanService` / `OemCatalogPublishService`）不得引用 `EtlImportService`。

## 旧写面收口（2026-12-30，ADR #69 阶段 D-2）

- 旧产品写端点与旧图片写端点已下线：`POST /api/admin/products`、`PUT /api/admin/products/{id}`、`DELETE /api/admin/products/{id}`、`POST /api/admin/products/{id}/restore`、`POST /api/admin/products/{mr1}/images/primary`、`POST /api/admin/products/{mr1}/images/detail`、`DELETE /api/admin/products/{mr1}/images/{imageRole}/{slot}`、`POST /api/admin/products/{mr1}/images/{imageRole}/{slot}/dimension`、`POST /api/admin/products/images/import-folder`（请求返回 405/404）。`AdminProductEndpoints` 只保留只读兼容端点（列表/搜索/对比/详情/历史/旧图片只读列表，策略 `ReadOnly`），写操作统一走 `/api/admin/oem-catalog/*`。
- 前端旧产品表单路由 `/admin/products/new`、`/admin/products/:id/edit` 已退役并重定向到 `/admin/products`；`AdminProductFormView.vue` 仅作为「批量粘贴 → 未匹配行 → 快捷添加」弹窗内表单，只调用 `oemCatalogApi.create` 与 `oemCatalogApi.uploadImage`，不再引用旧写 API。
- `AdminProductService` 写方法（`CreateAsync/UpdateAsync/DeleteAsync/RestoreAsync`）保留为领域逻辑与测试覆盖对象，但不再由 HTTP 暴露；`EtlImportService` 仍是唯一直接写 `public` 的兼容写入方（只写 public 投影、不反向写 catalog）。
- 守卫：`frontend/tests/unit/catalog-write-boundary.test.ts` 的 ADR #69 用例锁死旧端点不可回归、旧路由仅重定向、列表页非目录行只提示只读。

## 阶段 E：正式发布派生 public 投影（2026-12-30，ADR #70）

- 迁移 `067_catalog_public_projection_sync.sql` 重写 `catalog.publish_oem_clean_batch`：发布成功后在同事务将本次批次（`source_batch_id = 批次号`）涉及的目录产品投影到 `public.products`（含 `catalog_product_id` 回指、覆盖值 `oem_product_overrides` 优先）、`public.cross_references`（`catalog_xref_id` 回指）与 `public.machine_applications`；`catalog.refresh_product_families` 同事务把派生分类同步到 `public.products.type`（显式 `type` 覆盖优先）。
- 至此 `public` 成为 `catalog` 的派生投影：手工创建（同事务双写）、覆盖编辑（065）、OEM 3 白名单/排序（066）、正式导入发布（067）四条写路径在同事务维护 public；旧公开只读端点（`/api/public/search/aggregate`、`/api/public/product/{**slug}`、`/api/public/featured` 等）读取 public 即读到 catalog 派生结果。
- 发布不批量写 `public.search_index_pending`：与 ADR #68 口径一致，聚合搜索的 Meili 索引重建仍由运维入口 `/api/admin/etl/reindex-all` 触发；旧读端点与 SEO SSR 读取的是 public 表本身，已即时一致。
- `EtlImportService` 仍是唯一不经过 catalog 直接写 `public` 的 legacy 兼容写入方（/api/etl/* 与 /api/admin/etl/trigger），不反向写 catalog；其调用后仍需执行 `scripts/check-catalog-public-consistency.sh` 核对投影未分叉。
- 守卫：`frontend/tests/unit/catalog-write-boundary.test.ts` 的 ADR #70 用例锁死 067 迁移必须包含 publish 同事务投影（products / cross_references / machine_applications）与分类同步。

## 阶段 F：legacy JSONL ETL 正式退役（2026-12-30，ADR #71）

- 后端物理删除 legacy 实现：`EtlImportService`、`EtlTemplateGenerator`、`EtlSpreadsheetAdapter`、`EtlEntityDetector`、`IEtlProgressBroadcaster`、`EtlProgressBroadcaster`、`EtlEndpoints`、`AdminEtlEndpoints`；`Program.cs` / `WebApplicationExtensions` 的 `InitEtlBroadcaster` 一并移除；`appsettings.json` 的 `Auth:AdminPaths` 移除 `/api/etl`，`DevTokenAuthMiddleware` 默认前缀仅 `/api/admin`；`docker/nginx.conf` 删除 `/api/etl/progress` SSE 代理块。
- 下线端点（统一 404）：`/api/etl/{import,import-xrefs,import-apps,status}` 与 `/api/admin/etl/{upload,trigger,template,task,pause,resume,progress,progress/stream,history,history/aggregate}`。
- 保留的 `/api/admin/etl` 运维端点（`AdminMeiliEndpoints`，限流策略 `etl`）：`POST /api/admin/etl/reindex-all`（Operator）、`POST /api/admin/etl/reindex-resume?fromId=&limit=`（Operator）、`GET /api/admin/etl/reindex/status`（ReadOnly）。重建逻辑抽为独立 `MeiliReindexService`（保留 `EtlLockKeys.Global` advisory lock 与 `ReindexAllAsync`/`ReindexFromIdAsync`/`GetStatus`），`BusinessMetrics` 的 `sakurafilter_etl_progress_read` 改读 `MeiliReindexService.GetStatus().Indexed`。
- 孤儿机型端点（`GET /api/admin/apps/orphans`、`PATCH /api/admin/apps/orphan/{id}/link`）从 `AdminEtlEndpoints` 原样迁至 `AdminAppsEndpoints`，鉴权策略不变。
- 写边界：`EtlImportService` 退役后，`public` 投影只由 catalog 写路径维护（`catalog.publish_oem_clean_batch` 发布同事务派生、手工创建双写、`catalog.apply_oem_product_override` 覆盖编辑、`catalog.sync_public_xref` 白名单/排序派生），不再存在绕过 catalog 直接写 `public` 的 HTTP 入口；一致性仍由 `scripts/check-catalog-public-consistency.sh` 只读巡检。
- 前端：`AdminEtlView.vue` 只保留「正式 OEM 目录导入卡片 + 下线说明 + Meili 重建卡片（2s 轮询状态）+ 告警状态」；`etlApi` 只保留 `reindexAll`/`reindexStatus`；删除 `EtlPipeline.vue`/`EtlKpiCards.vue`/`EtlReasonCodePie.vue`/`useEtlProgress.ts` 及其单测；E2E `real-etl-flow.spec.ts` 重写为「旧端点 404 + 新端点鉴权/快照 + 页面无旧控件」，`real-meili-failover.spec.ts` 删除已失效的 mr_1 空行用例（保留 6 个用例）。
- CI/回归：`ci.yml`/`e2e.yml`/`scripts/ci-local.ps1` 的存活探针改 `/health/live`；删除仅覆盖 legacy ETL 的 `_test_day97.py`/`_test_day98.py`/`_test_p1_concurrency.py`/`_test_p2_etl_robust.py` 及对应 e2e job 步骤；`_test_day95.py`/`_test_day96.py`/`_test_ci_smoke.py` 改为验证旧端点 404 与新重建状态端点；`_test_p3_observability.py` 的 Correlation-Id 探针改 `/api/admin/etl/reindex/status`；`_test_regression.py` 移除指向已删除文件的 `P3-1`/`V2-SRCH-5`/`V2-ETL-1..6` 条目。
- 守卫：`frontend/tests/unit/catalog-write-boundary.test.ts` 的 ADR #71 用例锁死已删文件不存在、新端点与鉴权/限流、前端 `etlApi` 白名单、`AdminEtlView` 无旧控件、文档含阶段 F 口径。
