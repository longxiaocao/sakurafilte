import { expect, test } from '@playwright/test'

const BASE = process.env.BASE_URL || 'http://127.0.0.1:5175'

test('高级搜索结果进入详情后使用浏览器返回仍保留筛选与结果', async ({ page }) => {
  const searchRequests: string[] = []
  const pageErrors: string[] = []
  page.on('pageerror', (error) => pageErrors.push(error.message))

  await page.route('**/api/public/oem-catalog/search', async (route) => {
    searchRequests.push(route.request().url())
    await route.fulfill({
      json: {
        total: 1,
        page: 1,
        pageSize: 20,
        totalPages: 1,
        elapsedMs: 8,
        countMode: 'exact',
        hits: [{
          key: 'SH56212',
          oemNo1Display: 'SH 56212',
          productName1: 'Hydraulic filter',
          type: 'Spin-on',
          oemList: [{ productName1: 'Hydraulic filter', oemBrand: 'MANN', oemNo3: 'W 962' }],
          machineList: []
        }]
      }
    })
  })
  // ADR #100: featured 端点改 catalog 口径后 URL 仍为 /api/public/featured (此前 mock URL 拼错, 顺带修正)
  await page.route('**/api/public/featured**', async (route) => {
    await route.fulfill({ json: { total: 0, page: 1, pageSize: 20, totalPages: 0, items: [] } })
  })
  await page.route('**/api/public/oem-catalog/products/**', async (route) => {
    await route.fulfill({
      json: {
        id: 900001,
        oemNoDisplay: 'SH 56212',
        productName1: 'Hydraulic filter',
        productName2: null,
        oem2: null,
        type: 'Spin-on',
        d1Mm: 80,
        h1Mm: 100,
        crossReferences: [],
        machineApplications: [],
        machineApplicationCount: 0,
        images: []
      }
    })
  })

  await page.goto(`${BASE}/public/search?oemBrand=MANN`, { waitUntil: 'domcontentloaded' })
  const resultRow = page.locator('.el-table__body-wrapper .el-table__row').filter({ hasText: 'SH 56212' }).first()
  await expect(resultRow).toBeVisible()

  await resultRow.click()
  await expect(page).toHaveURL(/\/seo\//)
  await expect(page.getByRole('heading', { name: 'Hydraulic filter' })).toBeVisible()

  await page.goBack()
  await expect(page).toHaveURL(/\/public\/search\?oemBrand=MANN/)
  await expect(page.getByPlaceholder(/e\.g\. MANN, Bosch, CAT/)).toHaveValue('MANN')
  await expect(page.locator('.el-table__body-wrapper .el-table__row').filter({ hasText: 'SH 56212' }).first()).toBeVisible()
  await expect.poll(() => searchRequests.length).toBeGreaterThanOrEqual(2)
  expect(pageErrors).toEqual([])
})
