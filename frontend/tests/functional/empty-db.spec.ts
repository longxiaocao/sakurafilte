// ADR #72 阶段 G: CI 空库数据面契约 + legacy ETL 退役端点 404 锁
//
// WHY 需要这一组用例 (2026-12-30):
//   CI 的 frontend-contract job 一直是"空库"跑的 (只建表不灌数据), 但覆盖面只有
//   smoke.spec.ts — 它只验证"页面能加载", 验证不到两件事:
//     1. 零目录数据时后端公开接口返回什么 (total=0 / 空 items / 200 而不是 500);
//     2. legacy ETL 端点是否真的下线 (ADR #71 删掉了 EtlImportService 与 /api/etl/*,
//        但没有任何自动化把"404"这个事实钉住, 将来有人误加回一个 legacy 路由不会有任何红灯)。
//   空库不是"缺测试的借口", 而是客户首次部署目录系统时的真实状态 — 覆盖它才有价值。
//
// 覆盖:
//   1. 公开目录搜索: 空库 + 任意关键词 → 200, total=0, hits 为空
//   2. 公开联想: 空库 → 200, items 为空 (不 500)
//   3. 后台产品列表: 空库 → 200, total=0
//   4. legacy ETL 端点已下线: GET /api/etl/status → 404, POST /api/admin/etl/trigger → 404
//   5. Meili 重建状态端点 (ADR #71 新增): 无凭据 → 401; 带凭据 → 200 + inProgress=false
//   6. /admin/etl 页面: 空库下显示"legacy 已退役"提示 + 重建入口 (不得白屏)
//
// 运行前置 (硬性): 目标库必须是"空库" — 5 张目录表 0 行。
//   CI: .github/workflows/e2e.yml 的 frontend-contract job 在跑本用例前会先跑
//        "Guard: assert catalog DB is empty" 步骤, 数据一旦不空就直接 fail。
//   本地: 先清空 catalog.* / public.(products|cross_references|machine_applications),
//        再 BASE_URL=<前端> BACKEND_URL=<后端> INITIAL_ADMIN_PASSWORD=xxx \
//        npx playwright test tests/functional/empty-db.spec.ts
import { test, expect } from '@playwright/test'
import { loginAsAdmin, injectAdminAuth, type AdminAuth } from '../e2e/helpers/auth'

const BASE = process.env.BASE_URL || 'http://localhost:5175'
const BACKEND = process.env.BACKEND_URL || 'http://localhost:5148'

let adminAuth: AdminAuth

test.beforeAll(async ({ request }) => {
  adminAuth = await loginAsAdmin(request)
})

/** 管理端鉴权头: Bearer JWT (DevTokenAuthMiddleware 对 Bearer 请求放行, 交给 UseAuthorization) */
function adminHeaders(): Record<string, string> {
  return { Authorization: `Bearer ${adminAuth.token}` }
}

test.describe('空库数据面契约 (ADR #72 阶段 G)', () => {
  test('1. 公开目录搜索在空库返回 total=0 且无命中', async ({ request }) => {
    const res = await request.post(`${BACKEND}/api/public/oem-catalog/search`, {
      data: { q: 'zz-empty-db-no-such-keyword', page: 1, pageSize: 20 }
    })
    expect(res.status(), '空库搜索必须 200 而不是 500').toBe(200)
    const body = await res.json()
    expect(body.total).toBe(0)
    expect(body.hits ?? body.items ?? []).toHaveLength(0)
  })

  test('2. 公开联想在空库返回空列表 (不 500)', async ({ request }) => {
    const res = await request.get(
      `${BACKEND}/api/public/oem-catalog/typeahead?field=oem-brand&q=AB&limit=20`
    )
    expect(res.status(), '空库联想必须 200 而不是 500').toBe(200)
    const body = await res.json()
    expect(body.items ?? []).toHaveLength(0)
  })

  test('3. 后台产品列表在空库返回 total=0', async ({ request }) => {
    const res = await request.get(`${BACKEND}/api/admin/products?page=1&pageSize=10`, {
      headers: adminHeaders()
    })
    expect(res.status()).toBe(200)
    const body = await res.json()
    expect(body.total, '空库时后台产品数必须为 0').toBe(0)
  })

  test('4. legacy ETL 端点已下线 (ADR #71): /api/etl/status 与 /api/admin/etl/trigger 均 404', async ({
    request
  }) => {
    // WHY 带凭据: /api/admin/* 受 DevTokenAuthMiddleware 保护, 无凭据会先 401 掩盖路由状态
    const legacyStatus = await request.get(`${BACKEND}/api/etl/status`)
    expect(legacyStatus.status(), '/api/etl/status 必须已下线 (404)').toBe(404)

    const legacyTrigger = await request.post(`${BACKEND}/api/admin/etl/trigger`, {
      headers: adminHeaders(),
      data: { entityType: 'products' }
    })
    expect(legacyTrigger.status(), '/api/admin/etl/trigger 必须已下线 (404)').toBe(404)
  })

  test('5. Meili 重建状态端点: 无凭据 401, 带凭据 200 且未在运行', async ({ request }) => {
    const anon = await request.get(`${BACKEND}/api/admin/etl/reindex/status`)
    expect(anon.status(), '重建状态端点必须要求鉴权').toBe(401)

    const auth = await request.get(`${BACKEND}/api/admin/etl/reindex/status`, {
      headers: adminHeaders()
    })
    expect(auth.status()).toBe(200)
    const body = await auth.json()
    expect(body.inProgress, '空库 job 不得有重建任务在跑').toBe(false)
    expect(typeof body.indexed).toBe('number')
  })

  test('6. /admin/etl 页面在空库显示 legacy 退役提示与重建入口', async ({ page }) => {
    await injectAdminAuth(page, adminAuth)
    const resp = await page.goto(`${BASE}/admin/etl`, {
      waitUntil: 'domcontentloaded',
      timeout: 15000
    })
    expect(resp?.status()).toBeLessThan(500)
    await expect(page.getByTestId('etl-legacy-retired-notice')).toBeVisible({ timeout: 10000 })
    await expect(page.getByTestId('etl-reindex-btn')).toBeVisible({ timeout: 10000 })
  })
})
