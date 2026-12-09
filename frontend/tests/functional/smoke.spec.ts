// P0-E2E-2: CI 功能性 smoke 测试 (不依赖数据, 只验证页面加载 + 路由 + 组件渲染)
//   WHY: 视觉回归 (dict-pages.spec.ts) 需要数据, CI 空库会失败
//        功能性 smoke 只验证页面能加载、关键 DOM 元素出现, 不依赖数据状态
//   覆盖:
//     1. 公开搜索页 (/search) 能加载
//     2. 公开产品详情页 (/product/:oem) 路由能匹配
//     3. admin token 注入后后台产品页 (/admin/products) 能加载
//     4. 8 个字典页 (/admin/dict/*) 能加载 (.dict-head 出现)
//     5. ETL 触发页 (/admin/etl) 能加载
//     6. 性能监控页 (/admin/perf) 能加载
//     7. 帮助页 (/admin/help) 能加载
//     8. 对比页 (/admin/compare) 能加载
import { test, expect } from '@playwright/test'
import { loginAsAdmin, injectAdminAuth, type AdminAuth } from '../e2e/helpers/auth'

// 默认端口与 vite.config.ts 的 server.port (5175) 对齐。
// fix(2026-12-10): 原默认值写的是 5173, 而本地 dev server 实际起在 5175
//   (5173 在本机被另一项目占用), 导致不带 BASE_URL 跑全量时这批用例集体
//   ERR_CONNECTION_REFUSED, 或被 5173 上的别的应用冒充。
//   CI 的 e2e.yml 会显式传 BASE_URL=http://localhost:5173, 不受本默认值影响。
const BASE = process.env.BASE_URL || 'http://localhost:5175'
let adminAuth: AdminAuth

test.beforeAll(async ({ request }) => {
  adminAuth = await loginAsAdmin(request)
})

// 注入 admin token 的辅助函数
async function injectAdminToken(page: import('@playwright/test').Page) {
  await injectAdminAuth(page, adminAuth)
}

test.describe('P0-E2E-2 功能性 smoke (CI 空库友好)', () => {
  test('1. 公开搜索页 /search 能加载', async ({ page }) => {
    await page.goto(`${BASE}/search`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    // 等待 AppHeader 出现 (说明 Vue 应用已挂载)
    await page.waitForSelector('nav, header, .app-header', { timeout: 10000 })
    // 截图存档 (不对比, 仅诊断)
    await page.screenshot({ path: 'test-results/smoke-search.png' })
  })

  test('2. 公开产品详情页路由能匹配 (404 也算 PASS, 只验证不白屏)', async ({ page }) => {
    // 用一个不存在的 OEM, 期望 404 提示而非白屏
    // 🔧 fix(2026-12-09 跨浏览器白屏): Firefox 不支持 application/problem+json 作为
    //   顶层导航响应 (报 NS_ERROR_NET_ERROR_RESPONSE, 白屏)。后端 /product/{oem}
    //   已显式返回 application/json; 此处断言该 Content-Type 防回归。
    const resp = await page.goto(`${BASE}/product/nonexistent-oem-12345`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    expect(resp?.status()).toBe(404)
    expect(resp?.headers()['content-type']).toContain('application/json')
    expect(resp?.headers()['content-type']).not.toContain('problem+json')
    await page.waitForTimeout(1000)
    // 页面应有内容 (不是空白), 且带结构化 errorCode
    const bodyText = await page.locator('body').innerText()
    expect(bodyText.length).toBeGreaterThan(0)
    expect(bodyText).toContain('PRODUCT_NOT_FOUND')
  })

  test('3. admin token 注入后后台产品页能加载', async ({ page }) => {
    await injectAdminToken(page)
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    // 等待页面标题或表格容器出现
    await page.waitForSelector('h1, .el-input, .admin-products', { timeout: 10000 })
    await page.screenshot({ path: 'test-results/smoke-admin-products.png' })
  })

  test.describe('4. 8 个字典页能加载', () => {
    const dicts = [
      { name: 'oem-brands', path: '/admin/dict/oem-brands' },
      { name: 'product-name1s', path: '/admin/dict/product-name1s' },
      { name: 'product-name2s', path: '/admin/dict/product-name2s' },
      { name: 'types', path: '/admin/dict/types' },
      { name: 'oem-no3s', path: '/admin/dict/oem-no3s' },
      { name: 'medias', path: '/admin/dict/medias' },
      { name: 'machines', path: '/admin/dict/machines' },
      { name: 'engines', path: '/admin/dict/engines' }
    ]
    for (const dict of dicts) {
      test(`字典页 ${dict.name} 能加载 (.dict-head 出现)`, async ({ page }) => {
        await injectAdminToken(page)
        await page.goto(`${BASE}${dict.path}`, { waitUntil: 'domcontentloaded', timeout: 15000 })
        // 等表头出现 (说明组件已渲染, 不依赖数据)
        await page.waitForSelector('.dict-head', { timeout: 10000 })
      })
    }
  })

  test('5. ETL 触发页能加载', async ({ page }) => {
    await injectAdminToken(page)
    // V24-F78/F79: ETL 页通过 useEtlProgress 建立 fetch + ReadableStream SSE 长连接
    //   持续接收进度 → networkidle 永远达不到 (15s 超时失败)
    //   改用 domcontentloaded: SSE 不影响 DOM 加载完成, 验证页面挂载即可
    await page.goto(`${BASE}/admin/etl`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.waitForSelector('h1, .el-card, .el-button', { timeout: 10000 })
  })

  test('6. 性能监控页能加载', async ({ page }) => {
    await injectAdminToken(page)
    await page.goto(`${BASE}/admin/perf`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.waitForSelector('h1, .el-card, .perf-card', { timeout: 10000 })
  })

  test('7. 帮助页能加载', async ({ page }) => {
    await injectAdminToken(page)
    await page.goto(`${BASE}/admin/help`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.waitForSelector('h1, .el-card, .help-section', { timeout: 10000 })
  })

  test('8. 对比页能加载 (空状态)', async ({ page }) => {
    await injectAdminToken(page)
    await page.goto(`${BASE}/admin/compare`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    // 对比页用 .compare-root 容器, 空状态用 .text-muted 提示
    await page.waitForSelector('.compare-root, .compare-toolbar', { timeout: 10000 })
  })
})
