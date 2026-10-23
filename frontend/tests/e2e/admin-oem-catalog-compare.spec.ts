import { test, expect } from '@playwright/test'

const BASE = process.env.BASE_URL || 'http://127.0.0.1:5175'
const auth = {
  token: 'eyJhbGciOiJub25lIn0.eyJzdWIiOiJ0ZXN0LWFkbWluIiwicm9sZSI6ImFkbWluIn0.test',
  refreshToken: 'rehearsal-refresh-token',
  user: { username: 'rehearsal-admin', role: 'admin' },
  expiresAt: Date.now() + 3600_000
}

function compareItem(oemNo1: string, oemBrand: string, oemNo3: string) {
  return {
    oemNo1,
    oemNo1Display: oemNo1,
    oemBrand,
    oemNo3,
    productName1: `Filter ${oemNo1}`,
    type: 'hydraulic',
    mr1: null,
    oem2: null,
    d1Mm: 80,
    d2Mm: null,
    d3Mm: null,
    d4Mm: null,
    h1Mm: 100,
    h2Mm: null,
    h3Mm: null,
    h4Mm: null,
    d7Thread: null,
    d8Thread: null,
    media: 'Paper',
    mediaModel: null,
    crossReferences: [],
    machineApplications: []
  }
}

test.describe('OEM 目录批量对比', () => {
  test.beforeEach(async ({ page }) => {
    await page.addInitScript((value) => {
      localStorage.setItem('sakura_locale', 'zh-CN')
      localStorage.setItem('sakura_admin_auth', JSON.stringify(value))
    }, auth)
  })

  test('从产品列表勾选目录项后进入对比结果', async ({ page }) => {
    await page.route('**/api/admin/oem-catalog/product-management**', async (route) => {
      await route.fulfill({ json: {
        page: 1,
        pageSize: 50,
        total: 2,
        items: [
          { id: 1, isCatalog: true, oemNoDisplay: 'FILTER-A', oemBrand: 'Brand A', mr1: null, oemNo3: 'OEM-A', type: 'hydraulic', d1Mm: 80, updatedAt: '2026-09-28T00:00:00Z' },
          { id: 2, isCatalog: true, oemNoDisplay: 'FILTER-B', oemBrand: 'Brand B', mr1: null, oemNo3: 'OEM-B', type: 'hydraulic', d1Mm: 80, updatedAt: '2026-09-28T00:00:00Z' }
        ]
      } })
    })
    await page.route('**/api/admin/oem-catalog/products/compare', async (route) => {
      await route.fulfill({ json: {
        count: 2,
        items: [compareItem('FILTER-A', 'Brand A', 'OEM-A'), compareItem('FILTER-B', 'Brand B', 'OEM-B')]
      } })
    })

    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded' })
    const firstRow = page.getByRole('row').filter({ hasText: 'FILTER-A' }).last()
    const secondRow = page.getByRole('row').filter({ hasText: 'FILTER-B' }).last()
    await expect(firstRow).toBeVisible()
    await firstRow.locator('.el-checkbox__inner').click()
    await secondRow.locator('.el-checkbox__inner').click()
    await page.getByRole('button', { name: '批量对比' }).click()

    await expect(page).toHaveURL(/\/admin\/oem-compare\?oemNo1=FILTER-A&oemNo1=FILTER-B/)
    const oemNo1Row = page.getByRole('row').filter({ has: page.getByRole('rowheader', { name: 'OEM NO 1' }) })
    await expect(oemNo1Row.locator('td')).toHaveText(['FILTER-A', 'FILTER-B'])
  })

  test('直达对比页保留 OEM 顺序并能返回产品管理', async ({ page }) => {
    let submittedOemNo1: string[] = []
    await page.route('**/api/admin/oem-catalog/product-management**', async (route) => {
      await route.fulfill({ json: { page: 1, pageSize: 50, total: 0, items: [] } })
    })
    await page.route('**/api/admin/oem-catalog/products/compare', async (route) => {
      submittedOemNo1 = (route.request().postDataJSON() as { oemNo1: string[] }).oemNo1
      await route.fulfill({ json: {
        count: 2,
        items: [compareItem('FILTER-B', 'Brand B', 'OEM-B'), compareItem('FILTER-A', 'Brand A', 'OEM-A')]
      } })
    })

    await page.goto(`${BASE}/admin/oem-compare?oemNo1=FILTER-A&oemNo1=FILTER-B`, { waitUntil: 'domcontentloaded' })

    await expect(page.getByRole('heading', { name: 'OEM 目录批量对比' })).toBeVisible()
    await expect(page.getByRole('cell').filter({ hasText: 'FILTER-A' }).first()).toBeVisible()
    const oemNo1Row = page.getByRole('row').filter({ has: page.getByRole('rowheader', { name: 'OEM NO 1' }) })
    await expect(oemNo1Row.locator('td')).toHaveText(['FILTER-A', 'FILTER-B'])
    expect(submittedOemNo1).toEqual(['FILTER-A', 'FILTER-B'])

    await page.getByRole('button', { name: '返回产品管理' }).click()
    await expect(page).toHaveURL(/\/admin\/products$/)
    await expect(page.getByTestId('admin-products-page')).toBeVisible()
  })

  test('少于两个 OEM 时提示补选且不发送比较请求', async ({ page }) => {
    let compareRequestCount = 0
    await page.route('**/api/admin/oem-catalog/products/compare', async (route) => {
      compareRequestCount += 1
      await route.fulfill({ status: 400, json: { detail: '至少需要 2 个 OEM' } })
    })

    await page.goto(`${BASE}/admin/oem-compare?oemNo1=FILTER-A`, { waitUntil: 'domcontentloaded' })

    await expect(page.getByText('至少需要选择 2 个 OEM 目录记录才能开始对比。')).toBeVisible()
    expect(compareRequestCount).toBe(0)
  })
})
