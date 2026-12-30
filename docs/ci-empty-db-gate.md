# CI 空库门禁（ADR #72 阶段 G）

本门禁在 CI 的 `E2E Tests` workflow 的 `frontend-contract` job 中运行。该 job 使用**独立的空 PostgreSQL**
（只执行 `backend/migrations/*.sql` 建表，不导入任何目录数据），因此它验证的是「客户首次部署目录系统」
这一真实状态下的行为。

## 一、空库的定义

「空库」= 以下 5 张目录表**均为 0 行**：

| 表 | 含义 |
| --- | --- |
| `public.products` | 公开产品派生视图 |
| `public.cross_references` | 公开交叉引用 |
| `public.machine_applications` | 公开机型应用 |
| `catalog.oem_products` | 目录产品（真相源） |
| `catalog.oem_cross_references` | 目录交叉引用 |

CI 在跑 Playwright 之前用 psql 硬断言这一点（`Guard: assert catalog DB is empty` 步骤）：
任何一张表非 0 行即 `exit 1`，因为此时下面的用例跑在「有数据」环境里，「空库覆盖」就成了假覆盖。

## 二、门禁内运行的规格

一次 `npx playwright test` 调用同时跑三套规格（缺一即视为覆盖退化，由守卫测试 `frontend/tests/unit/ci-empty-db-gate.test.ts` 拦截）：

1. `tests/functional/smoke.spec.ts`（15 个用例）
   公开搜索页、公开详情页 404 JSON 契约、后台产品页、8 个字典页、`/admin/etl`、`/admin/perf`、`/admin/help`、`/admin/compare`。
2. `tests/functional/ui-walkthrough.spec.ts`（10+ 个用例）
   10 个后台/登录页面的语义级走查：页面不白屏、无 console error、无未解析 i18n key、无横向溢出、切换语言后文案确实变化。
   该规格不依赖业务数据，零数据时后台骨架必须仍然正确。
3. `tests/functional/empty-db.spec.ts`（6 个用例，ADR #72 新增）
   - 公开目录搜索：`200` + `total=0` + 无命中
   - 公开联想：`200` + `items` 为空
   - 后台产品列表：`200` + `total=0`
   - legacy ETL 端点下线锁：`GET /api/etl/status` → `404`，`POST /api/admin/etl/trigger` → `404`（ADR #71）
   - Meili 重建状态端点：无凭据 `401`，带凭据 `200` 且 `inProgress=false`
   - `/admin/etl` 页面：显示 `etl-legacy-retired-notice` 提示与 `etl-reindex-btn` 重建入口

## 三、本地复现

需要一套「零目录数据」的栈（表已建、数据为空）：

```bash
# 1) 清空 5 张目录表（本地隔离库示例）
PGPASSWORD=<pwd> psql -h localhost -p 55432 -U postgres -d sakurafilter_e2e -c "
  truncate public.products, public.cross_references, public.machine_applications,
           catalog.oem_products, catalog.oem_cross_references;"

# 2) 跑三套规格
cd frontend
BASE_URL=http://localhost:58080 BACKEND_URL=http://localhost:55148 \
INITIAL_ADMIN_PASSWORD=Admin@2026 \
npx playwright test tests/functional/smoke.spec.ts \
                    tests/functional/ui-walkthrough.spec.ts \
                    tests/functional/empty-db.spec.ts --reporter=line
```

> 注意：`tests/functional/write-op-audit.spec.ts`（写字典）与 `tests/functional/typeahead-search-consistency.spec.ts`
> （断言能采样到真实候选）**不属于空库门禁**，它们只能在有真实数据的栈上运行。

## 四、常见误判

- **「用例全绿但目录其实有数据」**：守卫步骤会直接失败，看到 `空库守卫失败` 就先查是谁往这个 job 灌了种子数据。
- **「legacy 端点返回 401 而不是 404」**：`/api/admin/*` 受 `DevTokenAuthMiddleware` 保护，无凭据会先 401 掩盖路由状态；
  规格里已带 Bearer 凭据断言 404。
- **「公开搜索 400 SEARCH_QUERY_REQUIRED」**：空库契约用例带 `q` 参数，避免命中「至少一个搜索条件」的前置校验。
