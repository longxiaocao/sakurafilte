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
    await page.route('**/api/public/search/batch-oem', (route) =>
      route.fulfill({
        json: {
          total: 2,
          hits: 1,
          miss: 1,
          results: [
            { oem: '0H56617', hit: true, productId: 1, oemBrand: 'KARCHER', productName1: 'Oil Filter', oem2: '0H56617' },
            { oem: 'ZZZ99999', hit: false, productId: null, oemBrand: null, productName1: null, oem2: null }
          ]
        }
      }))
  })

  test('命中在上、未匹配在下，未匹配项可在同一流程内快捷新建', async ({ page }) => {
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.getByRole('button', { name: '批量粘贴' }).click()
    const batchDialog = page.getByRole('dialog')
    await batchDialog.locator('textarea').fill('0H56617\nZZZ99999')
    await batchDialog.getByRole('button', { name: '查询' }).click()

    const hitSection = page.getByTestId('batch-hit-section')
    const missSection = page.getByTestId('batch-miss-section')
    await expect(hitSection).toBeVisible()
    await expect(missSection).toBeVisible()
    const hitBox = await hitSection.boundingBox()
    const missBox = await missSection.boundingBox()
    expect(hitBox!.y).toBeLessThan(missBox!.y)
    await expect(missSection.getByText('ZZZ99999')).toBeVisible()

    await page.getByTestId('quick-add-btn').click()
    const dialog = page.getByRole('dialog')
    await expect(dialog).toBeVisible()
    const oemInput = dialog.getByRole('textbox', { name: 'OEM 2 (必填)' })
    await expect(oemInput).toHaveValue('ZZZ99999')
    const mr1Input = dialog.getByRole('textbox', { name: 'MR.1' })
    await expect(mr1Input).toHaveValue('')
    await expect(mr1Input).toBeDisabled()
    // 完整表单自带图片槽位，无需跳转页面
    await expect(dialog.getByText(/图片/).first()).toBeVisible()

    await page.keyboard.press('Escape')
    await expect(dialog).toBeHidden()
    await page.getByTestId('batch-clear-btn').click()
    await expect(page.getByTestId('batch-hit-section')).toBeHidden()
    await expect(page.getByTestId('batch-miss-section')).toBeHidden()
  })
})
