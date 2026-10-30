// 高级筛选交互 E2E：不依赖真实登录凭据，注入前端鉴权态并 mock 目录接口。
import { test, expect } from '@playwright/test'

const BASE = process.env.BASE_URL || 'http://127.0.0.1:5175'

const auth = {
  token: 'eyJhbGciOiJub25lIn0.eyJzdWIiOiJ0ZXN0LWFkbWluIiwicm9sZSI6ImFkbWluIn0.test',
  refreshToken: 'rehearsal-refresh-token',
  user: { username: 'rehearsal-admin', role: 'admin' },
  expiresAt: Date.now() + 3600_000
}

test.describe('产品管理高级筛选交互', () => {
  test.beforeEach(async ({ page }) => {
    await page.addInitScript((value) => {
      localStorage.setItem('sakura_admin_auth', JSON.stringify(value))
      localStorage.setItem('sakura_locale', 'zh-CN')
    }, auth)
  })

  test('联想可选中、应用后面板保持、清空后条件与输入同步重置', async ({ page }) => {
    const typeaheadQueries: string[] = []
    const listQueries: URLSearchParams[] = []
    await page.route('**/api/admin/oem-catalog/**', async (route) => {
      const url = new URL(route.request().url())
      if (url.pathname.endsWith('/product-management/typeahead')) {
        typeaheadQueries.push(url.search)
        await route.fulfill({ json: { items: ['Glass Fiber'] } })
        return
      }
      if (url.pathname.endsWith('/product-management')) {
        listQueries.push(url.searchParams)
      }
      await route.fulfill({ json: { page: 1, pageSize: 50, total: 0, items: [] } })
    })

    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.getByRole('button', { name: '高级筛选' }).click()

    const mediaInput = page.getByPlaceholder('Media', { exact: true })
    await mediaInput.fill('Glass')
    await page.getByText('Glass Fiber').first().click()
    await expect(mediaInput).toHaveValue('Glass Fiber')
    expect(typeaheadQueries.some((query) => query.includes('field=media') && query.includes('q=Glass'))).toBe(true)

    const applyRequest = page.waitForRequest((request) =>
      request.url().includes('/product-management') && !request.url().includes('typeahead'))
    await page.getByTestId('admin-filter-apply').click()
    const appliedQuery = new URL((await applyRequest).url()).searchParams
    expect(appliedQuery.get('media')).toBe('Glass Fiber')
    // 应用后高级筛选面板保持展开，便于连续调整条件
    await expect(mediaInput).toBeVisible()

    const clearRequest = page.waitForRequest((request) =>
      request.url().includes('/product-management') && !request.url().includes('typeahead'))
    await page.getByTestId('admin-filter-clear').click()
    const clearedQuery = new URL((await clearRequest).url()).searchParams
    expect(clearedQuery.get('media')).toBeNull()
    await expect(mediaInput).toHaveValue('')
    await expect(mediaInput).toBeVisible()
    expect(listQueries.length).toBeGreaterThanOrEqual(3)
  })

  test('D4/H4 范围输入会作为筛选条件提交', async ({ page }) => {
    await page.route('**/api/admin/oem-catalog/**', async (route) => {
      await route.fulfill({ json: { page: 1, pageSize: 50, total: 0, items: [] } })
    })

    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.getByRole('button', { name: '高级筛选' }).click()
    await page.getByPlaceholder('D4 Min').fill('42')
    await page.getByPlaceholder('D4 Max').fill('42')
    await page.getByPlaceholder('H4 Min').fill('55')
    await page.getByPlaceholder('H4 Max').fill('55')

    const applyRequest = page.waitForRequest((request) =>
      request.url().includes('/product-management') && !request.url().includes('typeahead'))
    await page.getByTestId('admin-filter-apply').click()

    const appliedQuery = new URL((await applyRequest).url()).searchParams
    expect(appliedQuery.get('d4Min')).toBe('42')
    expect(appliedQuery.get('d4Max')).toBe('42')
    expect(appliedQuery.get('h4Min')).toBe('55')
    expect(appliedQuery.get('h4Max')).toBe('55')
  })
})
