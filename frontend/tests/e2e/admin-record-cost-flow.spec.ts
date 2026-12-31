// 本次迭代 E2E：优化新建产品与批量粘贴交互、降低录入成本
//   覆盖: ①新建产品取消 OEM 2 必填、放开 MR.1（二选一） ②粘贴结果「添加」改为复用「编辑」
//         ③批量查询完毕后在当前界面原地全屏处理结果
//   WHY: mock 后端只读/批量接口，只读交互不写库，避免污染客户目录数据与环境凭据漂移
import { test, expect, type Page } from '@playwright/test'

const BASE = process.env.BASE_URL || 'http://127.0.0.1:5175'
const auth = {
  token: 'eyJhbGciOiJub25lIn0.eyJzdWIiOiJ0ZXN0LWFkbWluIiwicm9sZSI6ImFkbWluIn0.test',
  refreshToken: 'record-cost-refresh-token',
  user: { username: 'record-cost-admin', role: 'admin' },
  expiresAt: Date.now() + 3600_000
}

const BATCH_RESPONSE = {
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

async function setupMocks(page: Page) {
  page.on('pageerror', (e) => console.log('PAGEERROR:', e.stack || e.message))
  await page.addInitScript((value) => {
    localStorage.setItem('sakura_admin_auth', JSON.stringify(value))
    localStorage.setItem('sakura_locale', 'zh-CN')
  }, auth)
  await page.route('**/api/machine-catalog**', (route) => route.fulfill({ json: {} }))
  await page.route('**/api/admin/oem-catalog/product-management**', (route) =>
    route.fulfill({ json: { page: 1, pageSize: 50, total: 0, items: [] } }))
  await page.route('**/api/admin/oem-catalog/batch-lookup', (route) =>
    route.fulfill({ json: BATCH_RESPONSE }))
  await page.route('**/api/admin/oem-catalog/products/0H56617', (route) =>
    route.fulfill({
      json: {
        oemNo1: '0H56617',
        oemNo1Display: '0H56617',
        overrideRowVersion: 'v1',
        specPayload: {},
        overrideValues: {},
        productNameCandidates: ['Oil Filter']
      }
    }))
  // 契约: GET /admin/oem-catalog/products/images/{oemNo1} 返回图片数组，非 { items: [] }
  await page.route('**/api/admin/oem-catalog/products/images/**', (route) =>
    route.fulfill({ json: [] }))
}

test.describe('降低录入成本交互', () => {
  test.beforeEach(async ({ page }) => {
    await setupMocks(page)
  })

  test('新建产品弹窗：OEM 2 无必填标识、MR.1 可编辑，两者皆空时提示二选一', async ({ page }) => {
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.getByTestId('admin-new-product-btn').click()

    const dialog = page.getByRole('dialog')
    await expect(dialog).toBeVisible()
    // 取消「必须/必填」标识
    await expect(dialog.getByText('OEM 2 (必填)')).toHaveCount(0)
    const oem2Input = dialog.getByRole('textbox', { name: 'OEM 2' })
    await expect(oem2Input).toBeVisible()
    await expect(oem2Input).toHaveValue('')

    // 放开 MR.1 输入，可按格式填写
    const mr1Input = dialog.getByRole('textbox', { name: 'MR.1' })
    await expect(mr1Input).toBeEnabled()
    await mr1Input.fill('MR00001')
    await expect(mr1Input).toHaveValue('MR00001')

    // 两者皆空 → 前端拦截并提示二选一，不提交创建请求
    await mr1Input.fill('')
    let createCalls = 0
    await page.route('**/api/admin/oem-catalog/products', (route) => {
      if (route.request().method() === 'POST') createCalls++
      route.fulfill({ json: {} })
    })
    await dialog.getByRole('button', { name: '保存' }).click()
    // ElMessage 默认挂载到 body，不在弹窗容器内
    await expect(page.getByText('MR.1 与 OEM 2 至少填写一项')).toBeVisible()
    expect(createCalls).toBe(0)
  })

  test('批量查询后原地全屏，命中行「添加」改为「编辑」并打开目录编辑抽屉', async ({ page }) => {
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.getByTestId('admin-batch-paste-btn').click()
    const batchDialog = page.getByRole('dialog')
    await batchDialog.locator('textarea').fill('0H56617\nZZZ99999')
    await batchDialog.getByRole('button', { name: '查询' }).click()

    const section = page.getByTestId('batch-results-section')
    const table = page.getByTestId('batch-rows-table')
    await expect(section).toBeVisible()
    await expect(section).toHaveClass(/batch-fullscreen/)
    await expect(section.getByTestId('batch-exit-fullscreen-btn')).toBeVisible()

    // 命中行「添加」已改为「编辑」，点击后复用产品列表的目录编辑抽屉
    await expect(table.getByText('添加', { exact: true })).toHaveCount(0)
    await table.getByTestId('batch-edit-btn').click()
    await expect(page.getByTestId('catalog-edit-drawer')).toBeVisible()
    await expect(page.getByTestId('catalog-edit-drawer').getByText('0H56617').first()).toBeVisible()

    // 关闭抽屉后退出全屏，结果区恢复嵌入布局
    await page.keyboard.press('Escape')
    await expect(page.getByTestId('catalog-edit-drawer')).toBeHidden()
    await section.getByTestId('batch-exit-fullscreen-btn').click()
    await expect(section).not.toHaveClass(/batch-fullscreen/)

    // 未命中行「＋ 快捷添加」保留语义（新建），不改成编辑
    await expect(table.getByTestId('quick-add-btn')).toBeVisible()
  })
})
