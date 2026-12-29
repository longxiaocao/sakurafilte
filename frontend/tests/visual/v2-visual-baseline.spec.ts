// V2 Task 5.3.5: V2 架构迁移视觉回归基线
//
// 设计:
//   - V2 改动了产品详情页 (Razor SSR 替代纯 Vue), 原 public-product.png 基线已失效
//   - V2 新增聚合搜索页 (AggregateSearchView) + OEM 3 排序管理页 (AdminXrefReorderView)
//   - 此文件为 V2 新页面建立视觉回归基线
//
// 基线重置说明 (V2 Task 5.3.5):
//   1. public-product.png (旧基线): V2 Razor SSR 渲染后页面结构变化, 需重置
//      - 重置命令: cd frontend && npm run test:visual:update -- tests/visual/public-product.spec.ts
//      - 重置原因: V2 用 Razor Pages SSR 替代纯 Vue SPA, HTML 结构 + CSS 类名变化
//      - 影响范围: 产品详情页 (旧 /product/{oem} → 新 /products/{pn1-mr1}/{pn2}/{brand}/{oem3})
//
//   2. compare-6.png / compare.png (对比页): V2 对比页 UI 基本不变, 暂不重置
//      - 若对比页引用了 SEO URL 跳转, 可能需重置
//      - 重置命令: cd frontend && npm run test:visual:update -- tests/visual/compare-6.spec.ts
//
//   3. dict-*.png (8 个字典页): V2 未改 dict 表, 但导航/布局可能有微小变化
//      - 若 dict 页测试失败, 先检查是否为 V2 导航改动导致
//      - 重置命令: cd frontend && npm run test:visual:update -- tests/visual/dict-pages.spec.ts
//
//   4. V2 新页面基线 (本文件创建):
//      - v2-aggregate-search.png: 聚合搜索页
//      - v2-admin-xref-reorder.png: OEM 3 排序管理页
//      - v2-admin-catalog-edit-drawer.png: 目录编辑抽屉 (ADR #64 阶段 B：旧 /admin/products/new 表单已退役)
//
// 重置策略:
//   - 首次运行此测试时, 基线不存在 → 自动创建基线 (不报错)
//   - 后续运行时, 与基线对比, 差异 > 5% 报视觉退化
//   - V2 升级后若 UI 故意变化, 用 npm run test:visual:update 重置基线
//
// 依赖:
//   - 前端 dev server 或 prod build
//   - 后端 API (含 V2 产品数据)
//   - Playwright + pixelmatch + pngjs
import { test, expect } from '@playwright/test'
import path, { dirname } from 'path'
import { fileURLToPath } from 'url'
import fs from 'fs'
import pixelmatch from 'pixelmatch'
import { PNG } from 'pngjs'

const __filename = fileURLToPath(import.meta.url)
const __dirname = dirname(__filename)

// 默认端口与 vite.config.ts 的 server.port (5175) 对齐。
// fix(2026-12-10): 原默认值写的是 5173, 而本地 dev server 实际起在 5175
//   (5173 在本机被另一项目占用), 导致不带 BASE_URL 跑全量时这批用例集体
//   ERR_CONNECTION_REFUSED, 或被 5173 上的别的应用冒充。
//   CI 的 e2e.yml 会显式传 BASE_URL=http://localhost:5173, 不受本默认值影响。
const BASE = process.env.BASE_URL || 'http://localhost:5175'
const ADMIN_TOKEN = process.env.ADMIN_TOKEN || 'dev-admin-token-rotate-in-prod-MZK4R9P3X6V2N7Q1L5F0B8H3C'
const DIFF_THRESHOLD = 0.05

const BASELINE_DIR = path.join(__dirname, '__screenshots__', 'baselines')
const CURRENT_DIR = path.join(__dirname, '__screenshots__', 'current')

async function injectAdminToken(page: import('@playwright/test').Page) {
  await page.addInitScript((token) => {
    localStorage.setItem('sakura_admin_token', token)
  }, ADMIN_TOKEN)
}

/**
 * 视觉回归对比通用函数
 *   - 首次运行: 自动创建基线 (不报错)
 *   - 后续运行: 与基线对比, 差异 > DIFF_THRESHOLD 报视觉退化
 */
async function compareVisual(page: import('@playwright/test').Page, baselineName: string) {
  if (!fs.existsSync(BASELINE_DIR)) fs.mkdirSync(BASELINE_DIR, { recursive: true })
  if (!fs.existsSync(CURRENT_DIR)) fs.mkdirSync(CURRENT_DIR, { recursive: true })

  const currentPath = path.join(CURRENT_DIR, baselineName)
  await page.screenshot({ path: currentPath, fullPage: true })

  const baselinePath = path.join(BASELINE_DIR, baselineName)
  if (!fs.existsSync(baselinePath)) {
    fs.copyFileSync(currentPath, baselinePath)
    console.log(`[V2 BASELINE] 创建: ${baselinePath}`)
    return
  }

  const baselinePng = PNG.sync.read(fs.readFileSync(baselinePath))
  const currentPng = PNG.sync.read(fs.readFileSync(currentPath))

  if (baselinePng.width !== currentPng.width || baselinePng.height !== currentPng.height) {
    throw new Error(`V2 视觉尺寸变化 (${baselineName}): ${baselinePng.width}x${baselinePng.height} → ${currentPng.width}x${currentPng.height}`)
  }

  const diff = new PNG({ width: baselinePng.width, height: baselinePng.height })
  const changed = pixelmatch(baselinePng.data, currentPng.data, diff.data, baselinePng.width, baselinePng.height, { threshold: 0.1 })
  const ratio = changed / (baselinePng.width * baselinePng.height)
  if (ratio > DIFF_THRESHOLD) {
    fs.writeFileSync(path.join(CURRENT_DIR, baselineName.replace('.png', '.diff.png')), PNG.sync.write(diff))
    throw new Error(`V2 视觉退化 (${baselineName}): ${(ratio * 100).toFixed(2)}% > ${(DIFF_THRESHOLD * 100).toFixed(0)}%`)
  }
  console.log(`[V2 OK] ${baselineName} 视觉差 ${(ratio * 100).toFixed(2)}%`)
}

test.describe('V2 Task 5.3.5: V2 视觉回归基线', () => {

  test('1. V2 聚合搜索页视觉基线', async ({ page }) => {
    // WHY 聚合搜索: V2 新增页面, 需建立视觉基线
    await page.goto(`${BASE}/aggregate-search`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.waitForSelector('.el-input, .el-empty, body', { timeout: 10000 }).catch(() => null)
    await page.waitForTimeout(500)
    await compareVisual(page, 'v2-aggregate-search.png')
  })

  test('2. V2 OEM 3 排序管理页视觉基线', async ({ page }) => {
    // WHY XrefReorder: V2 Task 2.2 新增页面, 需建立视觉基线
    await injectAdminToken(page)
    await page.goto(`${BASE}/admin/xrefs/reorder`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.waitForSelector('.el-table, .el-list, ul, body', { timeout: 10000 }).catch(() => null)
    await page.waitForTimeout(500)
    await compareVisual(page, 'v2-admin-xref-reorder.png')
  })

  test('3. 目录编辑抽屉视觉基线 (catalog 覆盖编辑 + 图片槽位)', async ({ page }) => {
    // ADR #64 阶段 B：旧 /admin/products/new 表单已退役，产品编辑统一收敛到目录编辑抽屉。
    //   WHY mock 目录接口: 抽屉内容依赖真实产品数据，mock 固定数据保证视觉基线跨环境稳定。
    await injectAdminToken(page)
    // 同时注入完整登录态：避免后台布局的会话检查请求触发「未登录或登录已过期」浮层污染基线截图
    await page.addInitScript((token) => {
      localStorage.setItem('sakura_admin_auth', JSON.stringify({
        token,
        refreshToken: '',
        user: { id: 1, username: 'admin', role: 'admin' },
        expiresAt: Date.now() + 3600000
      }))
    }, ADMIN_TOKEN)
    await page.route('**/api/admin/oem-catalog/**', async (route) => {
      const request = route.request()
      const path = new URL(request.url()).pathname
      if (request.method() === 'GET' && path.endsWith('/product-management')) {
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            page: 1,
            pageSize: 50,
            total: 1,
            items: [{ id: 1, isCatalog: true, oemNoDisplay: 'SH 56212', oemBrand: 'MANN', oemNo3: 'HF-001', mr1: null, type: 'hydraulic', d1Mm: 80, updatedAt: '2026-12-29T00:00:00Z' }]
          })
        })
        return
      }
      if (request.method() === 'GET' && decodeURIComponent(path).endsWith('/products/images/SH 56212')) {
        await route.fulfill({ status: 200, contentType: 'application/json', body: '[]' })
        return
      }
      if (request.method() === 'GET' && decodeURIComponent(path).endsWith('/products/SH 56212')) {
        await route.fulfill({
          status: 200,
          contentType: 'application/json',
          body: JSON.stringify({
            oemNo1: 'SH 56212',
            oemNo1Display: 'SH 56212',
            productNameCandidates: ['Hydraulic Filter'],
            specPayload: { type: 'hydraulic', d1: '80', media: 'Glass Fiber' },
            overrideValues: {},
            overrideRowVersion: '1'
          })
        })
        return
      }
      await route.fulfill({ status: 200, contentType: 'application/json', body: '{}' })
    })
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.getByRole('button', { name: '编辑' }).first().click()
    const drawer = page.getByTestId('catalog-edit-drawer')
    await expect(drawer).toBeVisible({ timeout: 10000 })
    const imageTab = drawer.locator('.el-tabs__item').filter({ hasText: '图片' }).first()
    await imageTab.click()
    await expect(imageTab).toHaveClass(/is-active/)
    await expect(drawer.locator('.el-tab-pane[aria-hidden="false"] input[type="file"]').first()).toBeAttached({ timeout: 5000 })
    await page.waitForTimeout(500)
    await compareVisual(page, 'v2-admin-catalog-edit-drawer.png')
  })

  test('4. V2 SEO URL 产品详情页视觉基线 (Razor SSR)', async ({ page }) => {
    // WHY V2 SEO URL: V2 用 Razor Pages SSR 替代纯 Vue SPA, 页面结构变化
    //   - 原 public-product.png 基线基于纯 Vue SPA, 已失效
    //   - 此测试为 V2 Razor SSR 渲染的产品详情页建立新基线
    //   注: 访问旧 URL /product/{oem} 会 301 到新 SEO URL, 这里直接访问新 URL
    const seoUrl = `${BASE}/products/air-filter-000001/premium/bosch/f0001`
    await page.goto(seoUrl, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.waitForSelector('.el-collapse-item, .el-empty, body', { timeout: 10000 }).catch(() => null)
    await page.waitForTimeout(500)
    await compareVisual(page, 'v2-public-product-seo.png')
  })
})
