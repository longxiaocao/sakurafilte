// 阶段 4: 正式 OEM 机型启停 E2E — 注入前端鉴权态并 mock 字典接口, 不依赖真实登录与数据库。
import { test, expect } from '@playwright/test'

const BASE = process.env.BASE_URL || 'http://127.0.0.1:5175'

const auth = {
  token: 'eyJhbGciOiJub25lIn0.eyJzdWIiOiJ0ZXN0LWFkbWluIiwicm9sZSI6ImFkbWluIn0.test',
  refreshToken: 'rehearsal-refresh-token',
  user: { username: 'rehearsal-admin', role: 'admin' },
  expiresAt: Date.now() + 3600_000
}

// 与后端 MachineItem 契约保持一致 (catalog.oem_machine_dictionary 行)
const oemMachine = {
  id: 9001,
  machineBrand: 'CATERPILLAR',
  machineModel: '320D',
  machineName: 'Caterpillar 320D',
  machineCategory: 'Construction',
  sortOrder: 0,
  createdAt: '2026-01-01T00:00:00Z',
  updatedAt: '2026-01-01T00:00:00Z',
  deletedAt: null,
  xrefCount: 12,
  isEnabled: true,
  disabledAt: null,
  disabledBy: null
}

test.describe('正式 OEM 机型启停', () => {
  test.beforeEach(async ({ page }) => {
    await page.addInitScript((value) => {
      localStorage.setItem('sakura_admin_auth', JSON.stringify(value))
      localStorage.setItem('sakura_locale', 'zh-CN')
    }, auth)
  })

  test('管理列表默认含停用项, 可停用并立即恢复', async ({ page }) => {
    const listQueries: URLSearchParams[] = []
    const toggleActions: string[] = []

    await page.route('**/api/admin/dict/machines**', async (route) => {
      const url = new URL(route.request().url())
      const method = route.request().method()

      // 启停端点: 记录动作并回写最新状态
      const actionMatch = url.pathname.match(/\/machines\/(\d+)\/(enable|disable)$/)
      if (method === 'POST' && actionMatch) {
        const enabled = actionMatch[2] === 'enable'
        toggleActions.push(actionMatch[2])
        await route.fulfill({
          json: {
            ...oemMachine,
            isEnabled: enabled,
            disabledAt: enabled ? null : '2026-10-21T00:00:00Z',
            disabledBy: enabled ? null : 'test-admin'
          }
        })
        return
      }

      if (url.pathname.endsWith('/machines')) {
        listQueries.push(url.searchParams)
        await route.fulfill({
          json: { total: 1, count: 1, items: [{ ...oemMachine }] }
        })
        return
      }

      // typeahead / export 等其它字典端点给空响应, 避免落到真实后端
      await route.fulfill({ json: { count: 0, items: [] } })
    })

    await page.goto(`${BASE}/admin/dict/machines`, { waitUntil: 'domcontentloaded', timeout: 15000 })

    await page.getByTestId('oem-machine-toggle-btn').click()

    const toggleBtn = page.getByTestId(`oem-machine-toggle-${oemMachine.id}`)
    await expect(toggleBtn).toBeVisible()
    await expect(toggleBtn).toHaveText('停用')
    // 管理查询默认包含停用项: 不应显式传 includeDisabled=false
    expect(listQueries.some((query) => query.get('includeDisabled') === 'false')).toBe(false)

    await toggleBtn.click()
    await expect(toggleBtn).toHaveText('启用')
    await expect(page.getByTestId('oem-machine-search')).toBeVisible()
    expect(toggleActions).toEqual(['disable'])

    await toggleBtn.click()
    await expect(toggleBtn).toHaveText('停用')
    expect(toggleActions).toEqual(['disable', 'enable'])
  })

  test('三级机型树正确展示后端 snake_case 机型叶子字段', async ({ page }) => {
    await page.route('**/api/admin/dict/machines**', async (route) => {
      await route.fulfill({ json: { total: 0, count: 0, items: [] } })
    })
    await page.route('**/api/admin/machine-tree', async (route) => {
      await route.fulfill({
        json: [{
          category: 'Construction',
          brands: [{
            brand: 'CATERPILLAR',
            models: [{ machine_id: 321, model_name: '320D' }]
          }]
        }]
      })
    })

    await page.goto(`${BASE}/admin/dict/machines`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.getByText('查看三级树', { exact: true }).click()
    const dialog = page.locator('.el-dialog:visible')
    await expect(dialog).toContainText('共 1 个机型')
    await dialog.locator('.el-tree-node__content').filter({ hasText: 'Construction' }).click()
    await dialog.locator('.el-tree-node__content').filter({ hasText: 'CATERPILLAR' }).click()
    await expect(dialog.locator('.el-tree-node__content').filter({ hasText: '320D (#321)' })).toBeVisible()
  })
})
