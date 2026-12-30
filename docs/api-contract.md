# SakuraFilter API 契约

> 后端 API 端点契约文档。所有端点基于 ASP.NET Core 8 Minimal API，路径前缀 `/api`。
> 完整 OpenAPI Schema 见 `/openapi/v1.json`（开发环境）或 Swagger UI `/swagger`（仅 Development）。

## 1. 鉴权机制

### X-Admin-Token

`DevTokenAuthMiddleware` 保护 `/api/admin/*` 路径（`/api/etl/*` 已随 legacy ETL 退役移除，ADR #71），要求请求头携带：

```
X-Admin-Token: <token>
```

**双 Key 模式**（零停机轮转）：

- `CurrentKey`：主用 token
- `PreviousKey`：过渡期保留的旧 token（使用时记 WARN 日志）

**鉴权失败响应**：

```json
HTTP 401 Unauthorized
{
  "error": "X-Admin-Token 缺失或无效"
}
```

**Token 管理**：参考 [Token 轮转 SOP](./token-rotation-sop.md)。

### 公开端点

以下端点无需鉴权：

- `GET /` - 服务信息
- `GET /health/live` / `GET /health/ready` - 健康检查
- `GET /api/perf` - 性能指标快照
- `POST /api/perf/ingest` - 前端性能埋点上报（豁免）
- `POST /api/search` - 产品搜索
- `GET /api/search/health` - 搜索引擎健康
- `GET /api/products/{oem}` - 按 OEM 查询产品
- `GET /api/public/product/{slug}` - 公开产品详情
- `GET /api/public/by-type` - 按 type 分组聚合

## 2. 统一响应格式

### 成功响应

- `GET` / `PUT` / `DELETE`：`200 OK` + JSON body
- `POST` 创建资源：`201 Created` + Location header + JSON body
- `POST` 动作类（如 ETL 触发）：`200 OK` + JSON body
- `DELETE` 无内容：`204 No Content`

### 错误响应（RFC 7807 ProblemDetails）

```json
HTTP 400 Bad Request
{
  "type": "https://httpstatuses.io/400",
  "title": "Bad Request",
  "status": 400,
  "detail": "字段长度超限: Oem2 不能超过 50 字符 (当前 60)",
  "instance": "/api/admin/products"
}
```

**5xx 错误（P0-2 修复）**：不泄露 `ex.Message`，统一返回：

```json
HTTP 500 Internal Server Error
{
  "title": "Internal Server Error",
  "detail": "服务内部错误,请联系管理员",
  "status": 500,
  "instance": "/api/admin/products"
}
```

详细堆栈仅记入服务端日志（`ILogger.LogError`）。

### 分页响应

游标分页（基于 `(updated_at, id)` keyset，O(1) 深分页）：

```json
{
  "items": [...],
  "nextCursor": "<HMAC 签名的游标>",
  "hasMore": true
}
```

> 游标用 Ticks（非 ISO 字符串）+ HMAC 签名，防止客户端篡改。

## 3. 公开端点

### 3.0 主路径 vs 兼容 / Perf 基准端点（2026-12-23 收敛标注）

当前前台主路径（聚合搜索页、联想、详情页）统一走 `catalog.oem_products` + `/api/public/oem-catalog/*`，**纯 PG trigram、查 catalog 明细、与搜索同源同可见性**：

| 主路径端点 | 用途 |
|---|---|
| `POST /api/public/oem-catalog/search` | 聚合搜索（8 字段 + 6 尺寸单值 + 容差） |
| `GET /api/public/oem-catalog/typeahead?field=` | 8 字段联想（与搜索同源同可见性） |
| `GET /api/public/oem-catalog/compare?oemNo1=` | 详情/目录对比（OEM NO 1 为键） |
| `GET /api/public/products/{**oemNo1}` / `GET /api/public/applications/{**oemNo1}` | 产品详情 / 适配应用分页 |

以下端点为 **兼容 / Perf 基准端点，非前台主路径**——保留但不得作为新功能的接入点：

| 遗留端点 | 实际用途（为何保留） | 暴露范围 |
|---|---|---|
| `POST /api/public/search/aggregate`（Meili 主 + PG 兜底） | **Perf Regression 门禁压测靶子**（`spike-test/_bench_aggregate.py`，Meili P95<200ms 基线）；E2E `real-meili-failover.spec.ts` / `real-search-compare.spec.ts` | `[AllowAnonymous]` + `search` 限流 300/min/IP（XFF 分区） |
| `GET /api/public/typeahead/{field}`（`typeahead_dict` + 基数守卫） | **Perf 门禁 typeahead 红线靶子**（`spike-test/_bench_typeahead.py`）；E2E `typeahead.spec.ts` | `[AllowAnonymous]` + `search` 限流 |
| `GET /api/public/compare`、`/product/{slug}`、`/by-type`、`/products/{oem3}/sibling-oem3`、`/product-applications/{oem}` | 旧 `public.products` 表只读投影；E2E `real-search-compare.spec.ts` 与本文档契约依赖；`/public/search` 页 legacy 分支（featured 明细表、搜索行对比）仍消费 | `[AllowAnonymous]` + `public` 限流 120/min/IP |

**暴露与风险**：全部只读、无限权写操作、受分区限流，攻击面可控。主要风险是**双轨语义分叉**——旧 typeahead 的基数守卫对 `oem-no3`/`engine-type` 短路返回空，新端点不短路；旧搜索走 Meili + PG、主路径走纯 PG catalog。外部调用方误用会拿到不同候选/口径。

**收敛规则**（由 `frontend/tests/unit/legacy-public-endpoint-guard.test.ts` 锁死）：
1. **不得关闭**：遗留端点是性能测量基准，关闭会直接打断每日 Perf Regression 门禁与多个 E2E；下线前必须先迁移门禁靶子与对应 E2E。
2. **不得回连**：前台主路径与新功能一律只用 `oem-catalog/*`；仅 `/public/search` 页已标注的 legacy 分支（featured 明细表、搜索行对比）暂留旧表，待该页整体退役时一并清理。
3. **注释与契约同步**：端点注释、`api-contract.md`、契约测试三者口径保持一致，防止"改字段时对着注释改错端点"复发。

**写路径收敛状态（2026-12-29，ADR #67；2026-12-30，ADR #70 阶段 E；2026-12-30，ADR #71 阶段 F）**：

- `catalog` 是唯一真相源。后台 OEM 3 排序/白名单管理（`/api/admin/xrefs/reorder` 的 `POST/PUT/DELETE /items` 与 `POST /` 批量排序）已收敛为「先写 `catalog.oem_cross_references` + `catalog.oem_cross_reference_admin`，同事务经 `catalog.sync_public_xref` 派生 `public.cross_references`」，`public.products.catalog_product_id` / `public.cross_references.catalog_xref_id` 为投影回指列。
- **阶段 E（ADR #70）**：`public` 成为 `catalog` 的派生投影——正式导入发布（`catalog.publish_oem_clean_batch`，迁移 067）在同事务内把本次批次涉及的目录产品派生到 `public.products` / `public.cross_references` / `public.machine_applications`；分类派生 `catalog.refresh_product_families` 同事务同步 `public.products.type`。加上既有的手工创建（同事务写 catalog + public）、覆盖编辑（065）、白名单/排序（066），catalog 的每一条写路径都会维护 public 投影；旧公开只读端点继续读 public 即读到 catalog 派生结果。发布不批量写 `search_index_pending`（与 ADR #68 口径一致：聚合搜索 Meili 索引重建仍走运维入口 `/api/admin/etl/reindex-all`）。
- **阶段 F（ADR #71）**：legacy JSONL ETL 正式退役——`EtlImportService` 及其上传/触发/模板/取消/暂停/恢复/进度 SSE/历史审计端点与 `/api/etl/*` 全部下线（404），`/api/admin/etl` 前缀仅保留 Meilisearch 索引重建运维端点（见 §4.3）；`public` 投影只由 catalog 写入路径维护（发布同事务派生 / 手工创建双写 / 覆盖编辑 / 白名单排序），不再存在绕过 catalog 直接写 `public` 的 HTTP 入口；孤儿机型绑定端点原样迁至 `AdminAppsEndpoints`（`/api/admin/apps/orphans*`）。
- 本节遗留只读端点的「不得关闭 / 不得回连」规则不变；Perf 靶子与旧 E2E 仍依赖这些端点，尚未到下线阶段。一致性巡检 `scripts/check-catalog-public-consistency.sh` 作为只读门禁防止再次分叉。

### 3.1 产品搜索

```
POST /api/search
```

**请求体**：

```json
{
  "q": "机油滤芯",
  "type": "oil",
  "d1Mm": 80,
  "d1Tolerance": 5,
  "limit": 20
}
```

**响应**：

```json
{
  "items": [
    {
      "id": 1234,
      "oemNoDisplay": "ABC-123",
      "productName1": "机油滤芯",
      "d1Mm": 80.0,
      "d2Mm": 65.0,
      "h1Mm": 120.0,
      "imageKey": null,
      "imageStatus": "pending"
    }
  ],
  "totalEstimate": 156,
  "searchEngine": "meili"
}
```

> Meili 不可用时降级到 PG 全文搜索（`searchEngine: "postgres"`），熔断器模式。

### 3.2 公开产品详情

```
GET /api/public/product/{slug}
```

`slug` 格式：`{name1}-{name2}-{oemBrand}-{oemNo}`，取最后一段作为 oem 匹配。

**匹配优先级**（P3-2 修复：合并为 1 次 OR 查询）：

1. `OemNoDisplay == oem`（优先级 1）
2. `Oem2 == oem`（优先级 2）
3. `Mr1 == oem`（优先级 3）

**响应**：`ProductDetailDto`（同管理端详情，含 xref + machine applications + 图片 URL）。

### 3.3 按 type 分组

```
GET /api/public/by-type
```

返回 `dict_type` 定义的 5 类（oil/fuel/air/cabin/others），每类至多 50 个产品。

## 4. 管理端点（X-Admin-Token）

### 4.1 产品 CRUD

> **ADR #69（阶段 D-2）**：旧版产品写端点 `POST /api/admin/products`、`PUT /api/admin/products/{id}`、`DELETE /api/admin/products/{id}`、`POST /api/admin/products/{id}/restore` 已下线（请求返回 404/405）。产品创建统一走 `POST /api/admin/oem-catalog/products`（后台产品管理「批量粘贴 → 未匹配行 → 快捷添加」唯一入口），产品编辑统一走 `/api/admin/oem-catalog/products/override/*` 等目录端点。本节仅保留只读兼容端点：

| 方法 | 路径 | 用途 |
|---|---|---|
| `GET` | `/api/admin/products` | 产品列表（分页） |
| `GET` | `/api/admin/products/search` | 后台搜索（含 ILike + EscapeLikePattern） |
| `POST` | `/api/admin/products/compare` | 产品对比 |
| `GET` | `/api/admin/products/{id}` | 产品详情 |

**ProductFormDto 请求体**（13 字段长度校验，P2-2 修复；目录创建端点 `POST /api/admin/oem-catalog/products` 沿用该结构，`oemNo1` 由目录端点写入）：

```json
{
  "oem2": "ABC-123",
  "productName1": "机油滤芯",
  "productName2": "高性能",
  "type": "oil",
  "mr1": "MR-001",
  "d1Mm": 80.0,
  "d2Mm": 65.0,
  "h1Mm": 120.0,
  "media": "纸质",
  "isPublished": true,
  "crossReferences": [
    { "oemBrand": "Toyota", "oemNo3": "90915-10004" }
  ],
  "machineApplications": [
    { "machineBrand": "Toyota", "machineModel": "Camry 2.5" }
  ]
}
```

### 4.2 产品图片

> **ADR #69（阶段 D-2）**：旧图片写端点（`POST /{mr1}/images/primary`、`POST /{mr1}/images/detail`、`DELETE /{mr1}/images/{imageRole}/{slot}`、`POST /{mr1}/images/{imageRole}/{slot}/dimension`、`POST /images/import-folder`）已下线。目录图片统一走 `/api/admin/oem-catalog/products/images/{oemNo1}`（`POST` 上传，`?slot=` 1 主图 / 2-6 详情图；`DELETE` 删除；`GET` 列表）。

| 方法 | 路径 | 用途 |
|---|---|---|
| `GET` | `/api/admin/products/{mr1}/images` | 查询旧兼容图片列表（只读） |
| `GET` | `/api/admin/products/{id}/history` | 变更历史 |

### 4.3 Meilisearch 索引重建运维（ADR #71 阶段 F）

> **ADR #71（阶段 F）**：旧版 JSONL ETL（`EtlImportService`）及其 `/api/admin/etl/{upload,trigger,template,task,pause,resume,progress,progress/stream,history,history/aggregate}` 与 `/api/etl/*` 端点已全部下线（请求返回 **404**）。`/api/admin/etl` 前缀仅保留 Meilisearch 索引重建运维端点，整组套限流策略 `etl`。正式 OEM 三表导入见 4.3.1（`/api/admin/oem-import/*`，ADR #68）。历史边界说明见 [legacy-etl-boundary.md](./legacy-etl-boundary.md)。

| 方法 | 路径 | 鉴权 | 用途 |
|---|---|---|---|
| `POST` | `/api/admin/etl/reindex-all` | Operator | 触发全量重建 Meilisearch 索引（后台执行）；已有重建任务运行中 → 409 `{ "error": "已有重建任务在运行, 请等待完成" }` |
| `POST` | `/api/admin/etl/reindex-resume?fromId={id}&limit={n}` | Operator | 按 `fromId` 断点续传重建（`limit` 可选）；任务运行中 → 409 |
| `GET` | `/api/admin/etl/reindex/status` | ReadOnly | 重建状态快照 `{ inProgress, status, stage, entityType, indexed, rowsTotal, progressPct, elapsedSec, startedAt, finishedAt, lastError }`（前端按 2s 轮询） |

**说明**：

- 重建任务使用 PostgreSQL advisory lock（`EtlLockKeys.Global`）防重入；`reindex-all` 返回 `{ message, hint }`，任务在后台 `Task.Run` 执行，不绑定 HTTP 请求生命周期。
- 状态快照保留在进程内存（单实例部署），服务重启后回到 idle。
- 旧 SSE 进度流（`/api/admin/etl/progress/stream`）已移除，`docker/nginx.conf` 对应 SSE 代理块一并删除。


### 4.3.1 正式 OEM 目录导入（staging -> clean -> catalog，ADR #68）

> 与 4.3 legacy ETL 完全隔离：不引用 `EtlImportService`，只走 `StagingImportService -> StagingCleanService -> OemCatalogPublishService`，发布后写入 `catalog.oem_products / oem_cross_references / oem_machine_applications`。整组端点限流策略 `etl`。

| 方法 | 路径 | 鉴权 | 用途 |
|---|---|---|---|
| `GET` | `/api/admin/oem-import/template?kind=specs\|oem-numbers\|applications` | ReadOnly | 下载对应 Excel 模板（缺省 `specs`，非法 kind → 400） |
| `POST` | `/api/admin/oem-import/upload?kind=...` | Operator | 上传单个 `.xlsx`（multipart 字段 `file`），返回 `{ uploadId, kind, fileName, sizeBytes }` |
| `POST` | `/api/admin/oem-import/jobs` | Operator | 用三个 uploadId 创建导入任务，202 + `OemImportJob` 快照（`Location: /api/admin/oem-import/jobs/{jobId}`）；已有活动任务 → 409 |
| `GET` | `/api/admin/oem-import/jobs/latest` | ReadOnly | 最近一个任务快照 `{ job }`（无任务为 `{ job: null }`） |
| `GET` | `/api/admin/oem-import/jobs/{jobId}` | ReadOnly | 任务快照；不存在或服务重启后丢状态 → 404 ProblemDetails |

**约束与口径**：

- 上传：仅接受 `.xlsx`，单文件 ≤ 100MB（端点请求体上限 110MB），文件暂存于 API 容器 `/tmp/sakurafilter-oem-import/<uploadId>/<fileName>`，24h 过期清理，任务结束即删除；`uploadId` 为 32 位小写 hex。
- 创建任务请求体：`{ "specsUploadId": "...", "oemNumbersUploadId": "...", "applicationsUploadId": "..." }`；uploadId 非法或 kind 错位 → 400 `{ error }`；同一时刻仅允许一个活动任务 → 409 ProblemDetails `title: "导入任务进行中"`。
- 任务快照：`{ jobId, status: "queued" \| "running" \| "succeeded" \| "failed", currentStep: "stage" \| "clean" \| "publish" \| "done" \| null, createdAt, startedAt, finishedAt, error, batchId, stage: { batchId, sources[], totalIssues } | null, clean: {...} | null, publish: {...} | null, files[] }`；前端以约 1.5s 间隔轮询 `GET /jobs/{jobId}`。
- 任务顺序执行 stage → clean → publish，内部命令超时禁用（`CommandTimeout = 0`），避免大目录清洗/发布超过默认 30s。
- 发布后公开目录搜索 `POST /api/public/oem-catalog/search` 直接读取 catalog 表即时可见，不自动触发 Meili 全量重建。
- nginx：`/api/admin/oem-import/upload` 单独放宽 `client_max_body_size 110m`、读写超时 300s；其余 `/api/` 仍为 10M / 60s。

### 4.4 字典管理

8 个字典复用同一套 7 操作（`BaseDictService<TItem>` 抽象）：

| 字典 | 路径前缀 | xrefCount 来源 |
|---|---|---|
| OEM 品牌 | `/api/admin/dict/oem-brands` | `cross_references.oem_brand` |
| Product Name 1 | `/api/admin/dict/product-name1s` | `products.product_name_1` |
| Product Name 2 | `/api/admin/dict/product-name2s` | `products.product_name_2` |
| Type | `/api/admin/dict/types` | `products.type` |
| OEM No3 | `/api/admin/dict/oem-no3s` | `cross_references.oem_no_3` |
| Media | `/api/admin/dict/medias` | `products.media` |
| Machine | `/api/admin/dict/machines` | `machine_applications.machine_brand` |
| Engine | `/api/admin/dict/engines` | `machine_applications.engine_brand` |

**统一操作**：

| 方法 | 路径 | 用途 |
|---|---|---|
| `GET` | `/{prefix}` | 列表（keyword + includeDeleted + limit，默认 200） |
| `GET` | `/{prefix}/typeahead` | 自动补全（limit 1-50） |
| `POST` | `/{prefix}` | 新增 |
| `PUT` | `/{prefix}/{id}` | 更新 |
| `DELETE` | `/{prefix}/{id}` | 软删除（`deleted_at = now()`） |
| `POST` | `/{prefix}/{id}/restore` | 恢复 |
| `POST` | `/{prefix}/reorder` | 批量重排序 |

**字典元数据**：

```
GET /api/admin/dict/_schema
```

返回所有字典的字段定义，前端动态生成表单。

### 4.5 死信队列

| 方法 | 路径 | 用途 |
|---|---|---|
| `GET` | `/api/admin/dead-letter` | 死信列表（分页） |
| `POST` | `/api/admin/dead-letter/{id}/recover` | 手动重试单条 |
| `POST` | `/api/admin/dead-letter/recover-batch` | 批量重试 |

### 4.6 性能告警

```
GET /api/admin/perf/alerts?limit=50
```

返回最近 100 条性能告警（FIFO，按时间倒序）：

```json
[
  {
    "atUtc": "2026-07-04T16:30:00Z",
    "level": "ERROR",
    "rule": "p95_error",
    "message": "P95 = 3500ms (阈值 3000ms)",
    "p50Ms": 12.3,
    "p95Ms": 3500.0,
    "p99Ms": 4200.5,
    "maxMs": 5100.0,
    "errorRate": 0.5,
    "sampleCount": 1000
  }
]
```

### 4.7 Auth 状态

```
GET /api/admin/auth/status
```

返回当前 token 状态（用于验证轮转是否生效）：

```json
{
  "loadedFromDb": true,
  "currentKeyPrefix": "dev-admin...",
  "previousKeyPrefix": "old-token...",
  "lastRotatedAt": "2026-07-04T10:00:00Z",
  "lastRotatedBy": "ops-alice@host01"
}
```

## 5. 旧 ETL 公开端点（已下线，ADR #71）

> **ADR #71（阶段 F）**：以下旧版 JSONL ETL 兼容入口已随 `EtlImportService` 退役全部下线，请求统一返回 **404**（`DevTokenAuthMiddleware` 的 `AdminPaths` 已移除 `/api/etl`，不存在路由）。正式数据导入统一走 4.3.1 `/api/admin/oem-import/*`（`staging -> clean -> catalog`）；历史说明见 [legacy-etl-boundary.md](./legacy-etl-boundary.md)。

| 方法 | 路径 | 状态 |
|---|---|---|
| `POST` | `/api/etl/import` | 已下线（404） |
| `POST` | `/api/etl/import-xrefs` | 已下线（404） |
| `POST` | `/api/etl/import-apps` | 已下线（404） |
| `GET` | `/api/etl/status` | 已下线（404） |

## 6. 限流

| 端点类别 | 限流策略 |
|---|---|
| `/api/admin/etl/*`（重建运维）、`/api/admin/oem-import/*`（正式导入） | 30 req/min（`etl` 策略） |
| `/api/admin/*` | 60 req/min（`admin` 策略） |
| `/api/search` | 300 req/min（`search` 策略） |
| 公开搜索 `/api/public/*` | 120 req/min（`public` 策略） |
| `/api/perf/ingest` | 60 req/min（豁免鉴权但不豁免限流） |

**限流响应**：

```json
HTTP 429 Too Many Requests
Retry-After: 60
{
  "error": "请求过于频繁,请稍后重试"
}
```

> 限流基于 `X-Forwarded-For`（P1-3 修复：`UseForwardedHeaders` 中间件解析真实客户端 IP）。

## 7. CORS

允许的来源（开发环境）：

- `http://localhost:5173`（Vite dev server）
- `http://localhost:3000`（Node dev server）

生产环境通过环境变量 `Cors__AllowedOrigins` 配置：

```bash
export Cors__AllowedOrigins="https://sakurafilter.example.com,https://admin.sakurafilter.example.com"
```

## 8. 数据库 Schema 概览

主要表：

| 表名 | 用途 | 索引 |
|---|---|---|
| `products` | 产品主表 | `uq_products_oem_normalized` + `ix_products_oem_no_display` + `ix_products_oem_2` + `ix_products_mr_1` + 复合索引 `(type, dX_mm)` |
| `cross_references` | 交叉引用 | `(oem_brand, oem_no_3)` + `product_id` |
| `machine_applications` | 车型应用 | `(machine_brand, machine_model)` + `product_id` |
| `product_history` | 变更历史 | `(product_id, changed_at)` |
| `product_images` | 产品图片 | `uq (product_id, slot)` |
| `dict_*` | 8 个字典表 | `(sort_order, value) WHERE deleted_at IS NULL` |
| `system_settings` | 运行时配置 | PK `key` |
| `auth_token_state` | Token 状态 | PK `id=1`（单行） |
| `etl_progress_log` | ETL 日志 | `(entity_type, finished_at)` + `status` |
| `search_index_dead_letters` | 死信队列 | `(status, recovery_count, last_recovery_at) WHERE status='active'` |
| `search_index_recovered` | 死信恢复 | `(operation)` + `moved_at` |

## 9. 相关文档

- [运维手册](./ops-manual.md) - 部署/监控/告警响应
- [Token 轮转 SOP](./token-rotation-sop.md) - 零停机 token 切换
