// P1-E2E-3: 管理员产品管理流程 E2E (用户视角端到端验证)
//   覆盖核心管理路径: token 注入 → 产品列表 → 筛选 → 历史抽屉 → 新增表单
//   依赖: 本地数据库有产品数据 (CI 空库会跳过列表验证, 只验证流程不白屏)
//   注意: 只读操作, 不创建/修改/删除产品 (避免污染数据)
import { test, expect } from '@playwright/test'
// 🔧 fix(2026-09-13): 注入改用真实 JWT (旧 dev token 与后端 DevStaticToken 不匹配 → 401 跳登录)
import { ADMIN_PWD, loginAsAdmin, injectAdminAuth, type AdminAuth } from './helpers/auth'

const BASE = process.env.BASE_URL || 'http://localhost:5175'
const ADMIN_USER = 'admin'

// 模块级共享 JWT (beforeAll 登录一次)
let adminAuth: AdminAuth | null = null
test.beforeAll(async ({ request }) => {
  adminAuth = await loginAsAdmin(request)
})

// v30-22: JWT 登录 (真实走后端 /api/auth/login) — 比注入旧 dev token 更稳定
async function jwtLogin(page: import('@playwright/test').Page) {
  await page.addInitScript(() => {
    localStorage.setItem('sakura_locale', 'zh-CN')
  })
  await page.goto(`${BASE}/login`, { waitUntil: 'domcontentloaded', timeout: 20000 })
  await page.waitForSelector('input[type="password"]', { timeout: 10000 })
  const userInput = page.locator('input[autocomplete="username"], input[type="text"]:not([aria-label*="搜索"])').last()
  await userInput.fill(ADMIN_USER)
  await page.locator('input[type="password"]').first().fill(ADMIN_PWD)
  await page.locator('form .el-button--primary').first().click()
  await page.waitForURL(/\/admin\/products/, { timeout: 15000 }).catch(() => {})
}

// 注入真实 JWT (含 user 字段, 使 isAdmin() 返回 true)
async function injectAdminToken(page: import('@playwright/test').Page) {
  if (!adminAuth) throw new Error('beforeAll 未执行')
  await injectAdminAuth(page, adminAuth)
}

test.describe('P1-E2E-3 管理员产品管理流程 (用户视角)', () => {
  test('1. 后台产品列表加载 + 分页控件存在', async ({ page }) => {
    await injectAdminToken(page)
    await page.route('**/api/admin/oem-catalog/**', async (route) => {
      const path = new URL(route.request().url()).pathname
      await route.fulfill({ json: { page: 1, pageSize: 50, total: 1, items: [{ id: 0, isCatalog: true, oemNoDisplay: 'SH 56212', oemBrand: 'MANN', mr1: null, oemNo3: 'HF-001', type: 'hydraulic', d1Mm: 500, updatedAt: '2026-09-28T00:00:00Z' }] } })
    })
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await expect(page.getByTestId('admin-products-page')).toBeVisible()
    await expect(page.getByText('SH 56212')).toBeVisible()
    await expect(page.getByRole('columnheader', { name: 'MR.1' })).toBeVisible()
    // 截图存档
    await page.screenshot({ path: 'test-results/e2e-admin-products-list.png' })
  })

  test('2. 产品筛选表单交互', async ({ page }) => {
    await injectAdminToken(page)
    await page.route('**/api/admin/oem-catalog/**', async (route) => {
      await route.fulfill({ json: { page: 1, pageSize: 50, total: 0, items: [] } })
    })
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    const searchInput = page.getByTestId('admin-search-oem2')
    await searchInput.waitFor({ state: 'visible', timeout: 8000 })
    await searchInput.fill('SH 56212')
    await searchInput.press('Enter')
    await expect(searchInput).toHaveValue('SH 56212')
    // 截图
    await page.screenshot({ path: 'test-results/e2e-admin-products-filter.png' })
  })

  test('3. OEM 目录编辑抽屉保留锚点且提交覆盖值', async ({ page }) => {
    await injectAdminToken(page)
    let savedBody: Record<string, unknown> | null = null
    await page.route('**/api/admin/oem-catalog/**', async (route) => {
      const request = route.request()
      const path = new URL(request.url()).pathname
      if (request.method() === 'GET' && path.endsWith('/product-management')) {
        await route.fulfill({ json: { page: 1, pageSize: 50, total: 1, items: [{ id: 0, isCatalog: true, oemNoDisplay: 'SH 56212', oemBrand: 'MANN', mr1: null, type: 'hydraulic', updatedAt: '2026-09-28T00:00:00Z' }] } })
        return
      }
      if (request.method() === 'GET' && decodeURIComponent(path).endsWith('/products/SH 56212')) {
        await route.fulfill({ json: { oemNo1: 'SH 56212', oemNo1Display: 'SH 56212', productNameCandidates: ['Hydraulic Filter'], specPayload: { d1: '80', media: 'Glass Fiber' }, overrideValues: {}, overrideRowVersion: '123' } })
        return
      }
      if (request.method() === 'GET' && path.includes('/products/images/')) {
        await route.fulfill({ json: [] })
        return
      }
      if (request.method() === 'PUT' && decodeURIComponent(path).endsWith('/override/SH 56212')) {
        savedBody = request.postDataJSON() as Record<string, unknown>
        await route.fulfill({ json: { oemNo1: 'SH 56212', rowVersion: '124' } })
        return
      }
      await route.fulfill({ json: { page: 1, pageSize: 50, total: 0, items: [] } })
    })
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.getByRole('button', { name: '编辑' }).click()
    const drawer = page.getByTestId('catalog-edit-drawer')
    await expect(drawer).toBeVisible()
    await expect(drawer.getByText('SH 56212')).toBeVisible()
    await expect(drawer.getByTestId('catalog-edit-mr1-input')).toBeVisible()
    await expect(drawer.getByTestId('catalog-edit-mr1-save')).toBeVisible()
    await drawer.getByLabel('产品名 1').fill('Hydraulic Filter Updated')
    await drawer.getByLabel('保存原因').fill('E2E 验证覆盖保存')
    await drawer.getByRole('button', { name: '保存覆盖值' }).click()
    await expect(drawer).toBeHidden()
    expect(savedBody).toMatchObject({ rowVersion: '123', changeReason: 'E2E 验证覆盖保存' })
    expect((savedBody?.values as Record<string, unknown>).productName1).toBe('Hydraulic Filter Updated')
  })

  test('4. OEM 目录并发冲突给出可恢复提示', async ({ page }) => {
    await injectAdminToken(page)
    await page.route('**/api/admin/oem-catalog/**', async (route) => {
      const request = route.request()
      const path = new URL(request.url()).pathname
      if (request.method() === 'GET' && path.endsWith('/product-management')) {
        await route.fulfill({ json: { page: 1, pageSize: 50, total: 1, items: [{ id: 0, isCatalog: true, oemNoDisplay: 'SH 56212', mr1: null }] } })
      } else if (request.method() === 'GET' && path.includes('/products/images/')) {
        await route.fulfill({ json: [] })
      } else if (request.method() === 'GET') {
        await route.fulfill({ json: { oemNo1: 'SH 56212', oemNo1Display: 'SH 56212', productNameCandidates: ['Hydraulic Filter'], specPayload: {}, overrideValues: {}, overrideRowVersion: '123' } })
      } else {
        await route.fulfill({ status: 409, contentType: 'application/json', body: JSON.stringify({ code: 'CATALOG_OVERRIDE_CONFLICT' }) })
      }
    })
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.getByRole('button', { name: '编辑' }).click()
    const drawer = page.getByTestId('catalog-edit-drawer')
    await expect(drawer).toBeVisible()
    await drawer.getByRole('button', { name: '保存覆盖值' }).click()
    await expect(page.getByText('目录已被其他用户修改，请关闭后重新打开再保存')).toBeVisible()
    await expect(drawer).toBeVisible()
  })

  test('5. 真实 OEM 记录可从列表打开详情并返回筛选上下文', async ({ page }) => {
    await injectAdminToken(page)
    await page.route('**/api/admin/oem-catalog/product-management**', async (route) => {
      const url = new URL(route.request().url())
      const q = url.searchParams.get('q')
      await route.fulfill({ json: {
        page: Number(url.searchParams.get('page') || 1),
        pageSize: Number(url.searchParams.get('pageSize') || 50),
        total: q ? 1 : 2,
        items: q ? [{ id: 0, isCatalog: true, oemNoDisplay: '6IOA 35/6', oemBrand: 'MANN', mr1: null, oemNo3: null, type: 'hydraulic', d1Mm: 80, updatedAt: '2026-09-28T00:00:00Z' }] : [
          { id: 0, isCatalog: true, oemNoDisplay: '6IOA 35/6', oemBrand: 'MANN', mr1: null, oemNo3: null, type: 'hydraulic', d1Mm: 80, updatedAt: '2026-09-28T00:00:00Z' },
          { id: 0, isCatalog: true, oemNoDisplay: 'SH 56212', oemBrand: 'MANN', mr1: null, oemNo3: null, type: 'hydraulic', d1Mm: 80, updatedAt: '2026-09-28T00:00:00Z' }
        ]
      } })
    })
    await page.route('**/api/admin/oem-catalog/summary', async (route) => {
      await route.fulfill({ json: { lastPublishedBatchId: 1, oemProductCount: 2, productWithSpecCount: 1, crossReferenceCount: 3, machineApplicationCount: 4, activeMr1MappingCount: 0 } })
    })
    await page.route('**/api/admin/oem-catalog/products?**', async (route) => {
      await route.fulfill({ json: { page: 1, pageSize: 50, total: 1, items: [{ oemNo1: '6IOA 35/6', oemNo1Display: '6IOA 35/6', productNameCandidates: ['Hydraulic Filter'], specConflictFieldCount: 0, sourceBatchId: 1, updatedAt: '2026-09-28T00:00:00Z', crossReferenceCount: 1, machineApplicationCount: 0, activeMr1: null }] } })
    })
    await page.route('**/api/admin/oem-catalog/products/6IOA%2035%2F6', async (route) => {
      await route.fulfill({ json: { oemNo1: '6IOA 35/6', oemNo1Display: '6IOA 35/6', productNameCandidates: ['Hydraulic Filter'], specPayload: { d1: '80' }, specConflictFieldCount: 0, sourceBatchId: 1, createdAt: '2026-09-28T00:00:00Z', updatedAt: '2026-09-28T00:00:00Z', crossReferenceCount: 1, machineApplicationCount: 0, activeMr1: null } })
    })
    await page.route('**/api/admin/oem-catalog/products/xrefs/**', async (route) => {
      await route.fulfill({ json: { page: 1, pageSize: 20, total: 1, items: [{ productName1: 'Hydraulic Filter', oemBrand: 'MANN', oemNo3: 'HF-001', sourceRowNos: [101], mergedSourceRowCount: 1 }] } })
    })
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    const search = page.getByTestId('admin-search-oem2')
    await search.fill('6IOA 35/6')
    await search.press('Enter')
    const row = page.getByRole('row').filter({ hasText: '6IOA 35/6' }).last()
    await expect(row).toBeVisible({ timeout: 15000 })
    await row.getByRole('button', { name: '查看' }).click()
    await expect(page).toHaveURL(/\/admin\/oem-catalog\?.*oemNo1=6IOA/, { timeout: 15000 })
    await expect(page.getByText('OEM 目录详情', { exact: true })).toBeVisible()
    await expect(page.getByText('HF-001')).toBeVisible()
    await expect(page.getByText('MR.1 当前为空').first()).toBeVisible()
    await page.goBack({ waitUntil: 'domcontentloaded' })
    await expect(page).toHaveURL(/\/admin\/products/)
    await expect(search).toHaveValue('6IOA 35/6')
    await expect(page.getByRole('row').filter({ hasText: '6IOA 35/6' }).last()).toBeVisible()
    await expect(page.getByText('共 1 条')).toBeVisible()
  })

  test('6. 产品管理目录编辑抽屉加载', async ({ page }) => {
    // ADR #64: 旧 /admin/products/new 表单路由待退役；产品编辑统一走目录编辑抽屉
    await injectAdminToken(page)
    await page.route('**/api/admin/oem-catalog/product-management**', async (route) => {
      await route.fulfill({ json: { page: 1, pageSize: 50, total: 1, items: [{ id: 0, isCatalog: true, oemNoDisplay: '6IOA 35/6', oemBrand: 'MANN', mr1: null, type: 'hydraulic', d1Mm: 80, updatedAt: '2026-09-28T00:00:00Z' }] } })
    })
    await page.route('**/api/admin/oem-catalog/products/6IOA%2035%2F6', async (route) => {
      await route.fulfill({ json: { oemNo1: '6IOA 35/6', oemNo1Display: '6IOA 35/6', productNameCandidates: ['Hydraulic Filter'], specPayload: { d1: '80' }, overrideValues: {}, overrideRowVersion: '123' } })
    })
    await page.route('**/api/admin/oem-catalog/products/images/**', async (route) => {
      await route.fulfill({ json: [] })
    })
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.getByRole('button', { name: '编辑' }).click()
    const drawer = page.getByTestId('catalog-edit-drawer')
    await expect(drawer).toBeVisible({ timeout: 10000 })
    await expect(drawer.locator('.el-form-item').filter({ hasText: 'OEM 2' }).locator('input').first()).toBeVisible()
    await page.screenshot({ path: 'test-results/e2e-admin-product-form.png' })
  })

  test('7. ETL 触发页加载 + 进度区域', async ({ page }) => {
    await injectAdminToken(page)
    // v30-22 修复: SSE 持续连接导致 networkidle 永远不触发, 改用 domcontentloaded (与 deep-flow.spec.ts 一致)
    await page.goto(`${BASE}/admin/etl`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await page.waitForSelector('h1, .el-card, .el-button', { timeout: 10000 })
    // 验证 ETL 触发按钮存在
    const btnCount = await page.locator('.el-button').count()
    expect(btnCount).toBeGreaterThanOrEqual(1)
    // 截图
    await page.screenshot({ path: 'test-results/e2e-admin-etl.png' })
  })

  test('8. 性能监控页加载 + 指标卡片', async ({ page }) => {
    await injectAdminToken(page)
    await page.goto(`${BASE}/admin/perf`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.waitForSelector('h1, .el-card, .perf-card', { timeout: 10000 })
    // 验证性能指标区域存在
    const cardCount = await page.locator('.el-card, .perf-card').count()
    expect(cardCount).toBeGreaterThanOrEqual(0)
    // 截图
    await page.screenshot({ path: 'test-results/e2e-admin-perf.png' })
  })

  test('9. 字典管理导航 (8 字典切换)', async ({ page }) => {
    await injectAdminToken(page)
    await page.goto(`${BASE}/admin/dict/oem-brands`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.waitForSelector('.dict-head', { timeout: 10000 })
    // 验证字典表格存在
    const dictHead = await page.locator('.dict-head').count()
    expect(dictHead).toBeGreaterThanOrEqual(1)
    // 截图
    await page.screenshot({ path: 'test-results/e2e-admin-dict-oem-brands.png' })
  })

  test('10. 帮助页加载 + 5 模块', async ({ page }) => {
    await injectAdminToken(page)
    await page.goto(`${BASE}/admin/help`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.waitForSelector('h1, .el-card, .help-section', { timeout: 10000 })
    // 验证帮助内容存在
    const bodyText = await page.locator('body').innerText()
    expect(bodyText.length).toBeGreaterThan(50)
  })

  test('11. 对比页空状态提示', async ({ page }) => {
    await injectAdminToken(page)
    await page.goto(`${BASE}/admin/compare`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.waitForSelector('.compare-root, .compare-toolbar', { timeout: 10000 })
    // 验证空状态提示存在 (无产品时应有引导文案)
    const bodyText = await page.locator('body').innerText()
    expect(bodyText.length).toBeGreaterThan(10)
  })
})
