// Day 11 P4.3 (Task 14.3): Playwright 视觉回归 — 产品对比页 (P3.5)
// P0-E2E-1 修复: ESM 模式下 __dirname 不存在, 用 fileURLToPath 兼容
import { test, expect } from '@playwright/test'
import path, { dirname } from 'path'
import { fileURLToPath } from 'url'
import fs from 'fs'
import { loginAsAdmin, injectAdminAuth, type AdminAuth } from '../e2e/helpers/auth'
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
const DIFF_THRESHOLD = 0.05
let adminAuth: AdminAuth

test.beforeAll(async ({ request }) => {
  adminAuth = await loginAsAdmin(request)
})

const mockProduct = (id: number) => ({
  id,
  oemNoDisplay: `P-TEST-${id}`,
  oem2: `OEM2-${id}`,
  mr1: '',
  productName1: 'Test Filter',
  productName2: '',
  type: 'OIL',
  isPublished: true,
  rowVersion: 1,
  crossReferences: [],
  machineApplications: [],
  images: [],
  d1Mm: id * 10,
  h1Mm: 20,
  media: 'PAPER',
  mediaModel: '',
})

const BASELINE_DIR = path.join(__dirname, '__screenshots__', 'baselines')
const CURRENT_DIR = path.join(__dirname, '__screenshots__', 'current')

test('P4.3 产品对比页 (P3.5) 视觉回归', async ({ page }) => {
  if (!fs.existsSync(BASELINE_DIR)) fs.mkdirSync(BASELINE_DIR, { recursive: true })
  if (!fs.existsSync(CURRENT_DIR)) fs.mkdirSync(CURRENT_DIR, { recursive: true })

  await injectAdminAuth(page, adminAuth)
  await page.route('**/api/admin/products/compare', async (route) => {
    const body = route.request().postDataJSON() as { ids?: number[] }
    const ids = body?.ids ?? []
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ count: ids.length, items: ids.map(mockProduct) })
    })
  })

  // 6 个产品 ID (需后端已导入 ≥ 6 个产品)
  await page.goto(`${BASE}/admin/compare?ids=1,2,3,4,5,6`, { waitUntil: 'domcontentloaded', timeout: 15000 })
  await page.waitForSelector('.compare-grid', { timeout: 10000 })
  await page.waitForTimeout(500)

  const currentPath = path.join(CURRENT_DIR, 'compare-6.png')
  await page.screenshot({ path: currentPath, fullPage: true })

  const baselinePath = path.join(BASELINE_DIR, 'compare-6.png')
  if (!fs.existsSync(baselinePath)) {
    fs.copyFileSync(currentPath, baselinePath)
    console.log(`[BASELINE] 创建: ${baselinePath}`)
    return
  }

  const baselinePng = PNG.sync.read(fs.readFileSync(baselinePath))
  const currentPng = PNG.sync.read(fs.readFileSync(currentPath))

  if (baselinePng.width !== currentPng.width || baselinePng.height !== currentPng.height) {
    throw new Error(`对比页尺寸变化: ${baselinePng.width}x${baselinePng.height} → ${currentPng.width}x${currentPng.height}`)
  }

  const diff = new PNG({ width: baselinePng.width, height: baselinePng.height })
  const changed = pixelmatch(baselinePng.data, currentPng.data, diff.data, baselinePng.width, baselinePng.height, { threshold: 0.1 })
  const ratio = changed / (baselinePng.width * baselinePng.height)
  if (ratio > DIFF_THRESHOLD) {
    fs.writeFileSync(path.join(CURRENT_DIR, 'compare-6.diff.png'), PNG.sync.write(diff))
    throw new Error(`对比页视觉退化: ${(ratio * 100).toFixed(2)}% > ${(DIFF_THRESHOLD * 100).toFixed(0)}%`)
  }
  console.log(`[OK] 对比页视觉差 ${(ratio * 100).toFixed(2)}%`)
})
