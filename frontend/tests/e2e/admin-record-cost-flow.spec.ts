// 本次迭代 E2E：优化新建产品与批量粘贴交互、降低录入成本
//   覆盖: ①OEM 2 / MR.1 均非必填，交叉引用 OEM NO.3 可作锚点 ②冲突原因映射为友好提示
//         ③粘贴结果「添加」改为复用「编辑」 ④原地全屏与 Esc/编辑并发边界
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
  await page.route('**/api/auth/refresh', (route) =>
    route.fulfill({ json: { accessToken: auth.token, refreshToken: auth.refreshToken, expiresIn: 1800, user: auth.user } }))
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

  test('新建产品弹窗：OEM 2 无必填标识、MR.1 可编辑，两者皆空时可用交叉 OEM NO.3 建档', async ({ page }) => {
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
    await mr1Input.fill('')

    let createPayload: any = null
    await page.route('**/api/admin/oem-catalog/products', (route) => {
      if (route.request().method() === 'POST') {
        createPayload = route.request().postDataJSON()
        route.fulfill({ status: 201, json: { oemNoDisplay: createPayload.oemNo1, mr1: null } })
      } else {
        route.continue()
      }
    })

    // OEM 2 与 MR.1 全空，但填写了交叉引用 OEM NO.3 → 以交叉号作目录锚点成功提交
    await dialog.getByRole('tab', { name: /交叉引用/ }).click()
    await dialog.getByRole('button', { name: '+ 添加交叉引用' }).click()
    await dialog.getByPlaceholder('品牌 (输入自动补全)').fill('BALDWIN')
    await dialog.getByPlaceholder('OEM 3 (输入自动补全)').fill('PT 23276 MPG')
    await dialog.getByRole('button', { name: '保存' }).click()
    await expect.poll(() => createPayload?.oemNo1).toBe('PT 23276 MPG')
    expect(createPayload.oem2).toBe('')
    expect(createPayload.mr1).toBe('')

    // 成功后弹窗关闭且不误弹「请粘贴 OEM 编号」；重新打开空白表单，无任何真实编号 → 前端拦截并提示补充编号，不提交创建请求
    await expect(dialog).toBeHidden()
    await expect(page.getByText('请粘贴 OEM 编号')).toHaveCount(0)
    createPayload = null
    await page.getByTestId('admin-new-product-btn').click()
    await page.getByRole('dialog').getByRole('button', { name: '保存' }).click()
    await expect(page.getByText('请至少填写 OEM 2、MR.1 或一条交叉引用 OEM NO.3')).toBeVisible()
    expect(createPayload).toBeNull()
  })

  test('409 冲突按原因映射友好提示，不泄漏后端原始信息', async ({ page }) => {
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.getByTestId('admin-new-product-btn').click()
    const dialog = page.getByRole('dialog')
    await dialog.getByRole('textbox', { name: 'OEM 2' }).fill('PT 23276 MPG')

    await page.route('**/api/admin/oem-catalog/products', (route) => {
      if (route.request().method() === 'POST') {
        route.fulfill({
          status: 409,
          json: { code: 'OEM_CATALOG_PRODUCT_EXISTS', title: '产品已存在', detail: '编号 PT 23276 MPG 已被产品 SH 75063 用作交叉引用 OEM NO.3，不能重复建档' }
        })
      } else route.continue()
    })
    await dialog.getByRole('button', { name: '保存' }).click()
    await expect(page.getByText('该编号已被既有产品用作交叉引用 OEM NO.3，不能重复建档，请核对 OEM 号')).toBeVisible()
    await expect(page.getByText(/SH 75063/)).toHaveCount(0)
  })

  test('批量查询后原地全屏，命中行「添加」改为「编辑」并正确处理 Esc 层级', async ({ page }) => {
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.getByTestId('admin-batch-paste-btn').click()
    const batchDialog = page.getByRole('dialog')
    await batchDialog.locator('textarea').fill('0H56617\nZZZ99999')
    await batchDialog.getByRole('button', { name: '查询' }).click()

    const section = page.getByTestId('batch-results-section')
    const table = page.getByTestId('batch-rows-table')
    await expect(section).toBeVisible()
    await expect(section).toHaveAttribute('data-batch-fullscreen', '1')
    await expect(section.getByTestId('batch-exit-fullscreen-btn')).toBeVisible()

    // 命中行「添加」已改为「编辑」，点击后复用产品列表的目录编辑抽屉
    await expect(table.getByText('添加', { exact: true })).toHaveCount(0)
    await table.getByTestId('batch-edit-btn').click()
    const drawer = page.getByTestId('catalog-edit-drawer')
    await expect(drawer).toBeVisible()
    await expect(drawer.getByText('0H56617').first()).toBeVisible()

    // 边界: 抽屉打开时 Esc 只关闭抽屉，全屏覆盖层保持不动
    await page.keyboard.press('Escape')
    await expect(drawer).toBeHidden()
    await expect(section).toHaveAttribute('data-batch-fullscreen', '1')

    // 再次 Esc 退出全屏，结果区恢复嵌入布局
    await page.keyboard.press('Escape')
    await expect(section).not.toHaveAttribute('data-batch-fullscreen', '1')

    // 内联结果提供「回到全屏」入口：点击后回到全屏，无需重新粘贴查询
    const enterFullscreenBtn = section.getByTestId('batch-enter-fullscreen-btn')
    await expect(enterFullscreenBtn).toBeVisible()
    await enterFullscreenBtn.click()
    await expect(section).toHaveAttribute('data-batch-fullscreen', '1')
    await expect(section.getByTestId('batch-exit-fullscreen-btn')).toBeVisible()
    // 再退出一次，回到内联布局继续后续断言
    await page.keyboard.press('Escape')
    await expect(section).not.toHaveAttribute('data-batch-fullscreen', '1')

    // 未命中行「＋ 快捷添加」保留语义（新建），不改成编辑
    await expect(table.getByTestId('quick-add-btn')).toBeVisible()
  })

  test('目录编辑抽屉 409 冲突后刷新乐观锁版本，重试可成功且批量结果保持同步', async ({ page }) => {
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
    await page.getByTestId('admin-batch-paste-btn').click()
    const batchDialog = page.getByRole('dialog')
    await batchDialog.locator('textarea').fill('0H56617')
    await batchDialog.getByRole('button', { name: '查询' }).click()
    await page.getByTestId('batch-rows-table').getByTestId('batch-edit-btn').click()

    const drawer = page.getByTestId('catalog-edit-drawer')
    await expect(drawer).toBeVisible()
    let putCalls = 0
    await page.route('**/api/admin/oem-catalog/products/override/**', (route) => {
      putCalls++
      if (putCalls === 1) {
        route.fulfill({ status: 409, json: { code: 'CATALOG_OVERRIDE_CONFLICT', detail: '版本冲突' } })
      } else {
        route.fulfill({ status: 200, json: { ok: true } })
      }
    })
    // 该 route 在抽屉加载完成后注册，故首次命中即为 409 后的版本刷新
    let detailCalls = 0
    await page.route('**/api/admin/oem-catalog/products/0H56617', (route) => {
      detailCalls++
      route.fulfill({
        json: {
          oemNo1: '0H56617', oemNo1Display: '0H56617',
          overrideRowVersion: 'v2',
          specPayload: {}, overrideValues: {}, productNameCandidates: ['Oil Filter']
        }
      })
    })

    await drawer.getByRole('button', { name: '保存覆盖值' }).click()
    await expect.poll(() => detailCalls).toBeGreaterThanOrEqual(1)
    await drawer.getByRole('button', { name: '保存覆盖值' }).click()
    await expect.poll(() => putCalls).toBe(2)
    await expect(drawer).toBeHidden()
    await expect(page.getByTestId('batch-results-section')).toHaveAttribute('data-batch-fullscreen', '1')
  })
})
