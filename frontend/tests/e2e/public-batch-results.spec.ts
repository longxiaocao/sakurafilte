// 批量粘贴结果与快捷新建 E2E：mock 公共接口，验证命中/未匹配分区与嵌入表单。
import { test, expect } from '@playwright/test'

const BASE = process.env.BASE_URL || 'http://127.0.0.1:5175'

const auth = {
  token: 'eyJhbGciOiJub25lIn0.eyJzdWIiOiJ0ZXN0LWFkbWluIiwicm9sZSI6ImFkbWluIn0.test',
  refreshToken: 'rehearsal-refresh-token',
  user: { username: 'rehearsal-admin', role: 'admin' },
  expiresAt: Date.now() + 3600_000
}

test.describe('批量粘贴结果', () => {
  test.beforeEach(async ({ page }) => {
    await page.addInitScript((value) => {
      localStorage.setItem('sakura_admin_auth', JSON.stringify(value))
      localStorage.setItem('sakura_locale', 'zh-CN')
    }, auth)

    await page.route('**/api/machine-catalog**', (route) => route.fulfill({ json: {} }))
    await page.route('**/api/admin/oem-catalog/product-management**', (route) =>
      route.fulfill({ json: { page: 1, pageSize: 50, total: 0, items: [] } }))
    await page.route('**/api/admin/oem-catalog/batch-lookup', (route) =>
      route.fulfill({
        json: {
          total: 2,
          hits: 1,
          miss: 1,
          rows: [
            {
              order: 1, firstOfOrder: true, inputOem: '0H56617', hit: true, fuzzy: false,
              oemNo1: '0H56617', oemBrand: 'KARCHER', oemNo3: '0H56617', productName1: 'Oil Filter',
              type: 'oil', isCatalog: true
            },
            {
              order: 2, firstOfOrder: true, inputOem: 'ZZZ99999', hit: false, fuzzy: false,
              isCatalog: false
            }
          ]
        }
      }))
  })

  test('按粘贴顺序逐行平铺，未匹配项可快捷新建，移除仅移出结果行不删产品', async ({ page }) => {
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.getByRole('button', { name: '批量粘贴' }).click()
    const batchDialog = page.getByRole('dialog')
    await batchDialog.locator('textarea').fill('0H56617\nZZZ99999')
    await batchDialog.getByRole('button', { name: '查询' }).click()

    const section = page.getByTestId('batch-results-section')
    const table = page.getByTestId('batch-rows-table')
    await expect(section).toBeVisible()
    await expect(table).toBeVisible()
    // 语义说明：移除 ≠ 删除产品
    await expect(section.getByText(/不是删除产品|does NOT delete/)).toBeVisible()
    await expect(table.getByText('0H56617').first()).toBeVisible()
    await expect(table.getByText('KARCHER')).toBeVisible()
    await expect(table.getByText('ZZZ99999').first()).toBeVisible()
    await expect(table.getByTestId('batch-add-compare-btn')).toBeVisible()

    // 「移除」只把这一行从结果列表移出，不触发任何产品删除请求
    let deleteCalls = 0
    await page.route('**/api/admin/**', (route) => {
      if (route.request().method() === 'DELETE') deleteCalls++
      route.continue()
    })
    const before = await table.locator('tbody tr').count()
    await table.getByTestId('batch-remove-row-btn').first().click()
    await expect.poll(async () => table.locator('tbody tr').count()).toBe(before - 1)
    expect(deleteCalls).toBe(0)

    // 移除后可逐行加回（按原粘贴顺序），再验证「全部加回」；全程 0 DELETE
    const removedBar = section.getByTestId('batch-removed-bar')
    await expect(removedBar).toBeVisible()
    await expect(removedBar.getByText(/已移出 1 行/)).toBeVisible()
    await expect(removedBar.getByTestId('batch-restore-row-btn')).toHaveCount(1)
    await removedBar.getByTestId('batch-restore-row-btn').first().click()
    await expect.poll(async () => table.locator('tbody tr').count()).toBe(before)
    await expect(removedBar).toBeHidden()

    await table.getByTestId('batch-remove-row-btn').first().click()
    await table.getByTestId('batch-remove-row-btn').first().click()
    await expect.poll(async () => table.locator('tbody tr').count()).toBe(before - 2)
    await removedBar.getByTestId('batch-restore-all-btn').click()
    await expect.poll(async () => table.locator('tbody tr').count()).toBe(before)
    await expect(removedBar).toBeHidden()
    expect(deleteCalls).toBe(0)

    await page.getByTestId('quick-add-btn').click()
    const dialog = page.getByRole('dialog')
    await expect(dialog).toBeVisible()
    const oemInput = dialog.getByRole('textbox', { name: 'OEM 2' })
    await expect(oemInput).toHaveValue('ZZZ99999')
    const mr1Input = dialog.getByRole('textbox', { name: 'MR.1' })
    await expect(mr1Input).toHaveValue('')
    // 放开 MR.1 输入，与 OEM 2 二选一即可保存
    await expect(mr1Input).toBeEnabled()
    // 完整表单自带图片槽位，无需跳转页面
    await expect(dialog.getByText(/图片/).first()).toBeVisible()

    await page.keyboard.press('Escape')
    await expect(dialog).toBeHidden()
    await page.getByTestId('batch-clear-btn').click()
    await expect(page.getByTestId('batch-results-section')).toBeHidden()
  })
})
