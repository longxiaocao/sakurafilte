import { test, expect } from '@playwright/test'

const BASE = process.env.BASE_URL || 'http://127.0.0.1:5175'

const product = {
  id: 42,
  oemNoDisplay: 'SL 5678',
  oem2: null,
  productName1: 'Hydraulic Filter',
  productName2: null,
  type: 'Spin-on',
  d1Mm: 80,
  h1Mm: 100,
  media: 'Paper',
  mediaModel: null,
  crossReferences: [],
  machineApplications: [],
  machineApplicationCount: 0,
  images: []
}

test('公开 OEM 目录详情可加入并打开目录比较，使用 OEM NO 1 而非旧数字 ID', async ({ page }) => {
  const requestedUrls: string[] = []
  page.on('request', (request) => requestedUrls.push(request.url()))

  await page.route('**/api/public/oem-catalog/products/SL-5678', async (route) => {
    await route.fulfill({ json: product })
  })
  await page.route('**/api/public/oem-catalog/compare**', async (route) => {
    await route.fulfill({ json: {
      count: 1,
      items: [{ ...product, catalogId: 42, oemNo1: 'SL5678', oemNo1Display: 'SL 5678', mr1: null }]
    } })
  })

  await page.goto(`${BASE}/seo/SL-5678`, { waitUntil: 'domcontentloaded' })
  await expect(page.getByText('SL 5678').first()).toBeVisible()
  const compareRequest = page.waitForRequest((request) => request.url().includes('/api/public/oem-catalog/compare'))
  await page.getByRole('button', { name: '加入对比' }).click()
  const request = await compareRequest

  const compareToggle = page.getByRole('button', { name: '打开 OEM 目录对比' })
  await expect(compareToggle).toContainText('目录对比 1/6')
  await compareToggle.click()

  await expect(page.locator('.el-drawer').filter({ hasText: 'OEM 目录对比 1/6' })).toBeVisible()
  expect(new URL(request.url()).searchParams.get('oemNo1')).toBe('SL 5678')
  expect(requestedUrls.some((url) => /\/api\/public\/compare\?ids=/.test(url))).toBe(false)
  await expect(page.locator('.compare-grid').getByText('SL 5678').first()).toBeVisible()
})

test('窄屏打开 OEM 目录比较时抽屉适配视口且页面无横向溢出', async ({ page }) => {
  const pageErrors: string[] = []
  page.on('pageerror', (error) => pageErrors.push(error.message))
  await page.setViewportSize({ width: 390, height: 844 })

  await page.route('**/api/public/oem-catalog/products/SL-5678', async (route) => {
    await route.fulfill({ json: product })
  })
  await page.route('**/api/public/oem-catalog/compare**', async (route) => {
    await route.fulfill({ json: {
      count: 1,
      items: [{ ...product, catalogId: 42, oemNo1: 'SL5678', oemNo1Display: 'SL 5678', mr1: null }]
    } })
  })

  await page.goto(`${BASE}/seo/SL-5678`, { waitUntil: 'domcontentloaded' })
  await expect(page.getByText('SL 5678').first()).toBeVisible()
  await page.getByRole('button', { name: '加入对比' }).click()
  await page.getByRole('button', { name: '打开 OEM 目录对比' }).click()

  const drawer = page.locator('.el-drawer').filter({ hasText: 'OEM 目录对比 1/6' })
  await expect(drawer).toBeVisible()
  const drawerBox = await drawer.boundingBox()
  expect(drawerBox).not.toBeNull()
  expect(drawerBox!.width).toBeLessThanOrEqual(390)

  const documentWidth = await page.evaluate(() => ({
    client: document.documentElement.clientWidth,
    scroll: document.documentElement.scrollWidth
  }))
  expect(documentWidth.scroll).toBeLessThanOrEqual(documentWidth.client + 1)
  expect(pageErrors).toEqual([])
})
