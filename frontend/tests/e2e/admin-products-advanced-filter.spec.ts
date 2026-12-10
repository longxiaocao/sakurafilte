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

    // 🔧 fix(2026-12-10): 与 D4/H4 同因 — 防抖请求可能抢在 waitForRequest 注册前发出。
    //   改为直接断言 route 收集到的查询串, 消除时序依赖。
    await page.getByTestId('admin-filter-apply').click()
    await expect.poll(
      () => listQueries.some((q) => q.get('media') === 'Glass Fiber'),
      { message: '未观察到 media=Glass Fiber 的筛选请求', timeout: 8000 }
    ).toBe(true)
    // 应用后高级筛选面板保持展开，便于连续调整条件
    await expect(mediaInput).toBeVisible()

    const beforeClear = listQueries.length
    await page.getByTestId('admin-filter-clear').click()
    await expect.poll(
      () => listQueries.slice(beforeClear).some((q) => q.get('media') === null),
      { message: '未观察到清空 media 后的请求', timeout: 8000 }
    ).toBe(true)
    await expect(mediaInput).toHaveValue('')
    await expect(mediaInput).toBeVisible()
    expect(listQueries.length).toBeGreaterThanOrEqual(3)
  })

  test('D4/H4 范围输入会作为筛选条件提交', async ({ page }) => {
    // 🔧 fix(2026-12-10): 修掉 fill 防抖导致的 waitForRequest 竞态。
    //   现象: 全量并发跑偶发 d4Min=null, 单跑 8/8 通过。
    //   根因: 四个范围输入框在 fill 过程中各自触发防抖列表请求; 原写法在填完 4 个字段后
    //         才注册 waitForRequest, 先到的防抖请求(字段尚未填全)被误当成"应用"请求,
    //         断言自然拿到 null。
    //   修法: 全程收集所有列表请求 URL, 点击"应用"后用 expect.poll 等待
    //         "四个参数齐全"的那一次请求出现 — 按内容判定, 不依赖请求先后顺序。
    const listUrls: string[] = []
    await page.route('**/api/admin/oem-catalog/**', async (route) => {
      const url = route.request().url()
      if (url.includes('/product-management') && !url.includes('typeahead')) listUrls.push(url)
      await route.fulfill({ json: { page: 1, pageSize: 50, total: 0, items: [] } })
    })

    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.getByRole('button', { name: '高级筛选' }).click()
    await page.getByPlaceholder('D4 Min').fill('42')
    await page.getByPlaceholder('D4 Max').fill('42')
    await page.getByPlaceholder('H4 Min').fill('55')
    await page.getByPlaceholder('H4 Max').fill('55')

    await page.getByTestId('admin-filter-apply').click()

    // 只认四个参数齐全的请求; 防抖的半成品请求会被自然忽略
    await expect.poll(() => {
      for (const u of listUrls) {
        const q = new URL(u).searchParams
        if (q.get('d4Min') === '42' && q.get('d4Max') === '42'
          && q.get('h4Min') === '55' && q.get('h4Max') === '55') return true
      }
      return false
    }, { message: '未观察到含完整 D4/H4 四参数的筛选请求', timeout: 8000 }).toBe(true)
  })
})
