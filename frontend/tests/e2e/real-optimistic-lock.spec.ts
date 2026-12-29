// 目录覆盖乐观锁并发冲突 E2E (SakuraFilter)
//   ADR #64: 原靶子直接打旧 /api/admin/products 的 public.products.xmin 乐观锁与旧表单
//   /admin/products/:id/edit。客户可达写路径已全部收敛到 catalog，本 spec 迁移为验证：
//     1) catalog.apply_oem_product_override 的 overrideRowVersion 乐观锁（40001 → 409）
//     2) 目录编辑抽屉双开并发保存 → 后保存者收到 409 单条提示，且不覆盖先保存者的数据
//     3) 覆盖值恢复原状（不留测试写入）
//     4) 目录图片同槽位并发上传 → 单行 upsert，不产生 500/重复行
//
// 依赖:
//   - 隔离环境（TEST_ENV=isolated E2E_MUTATION_TESTS=1），见 tests/e2e/README-isolated.md
//   - 真实后端 + 真实前端；测试只针对隔离库中已有目录产品，不创建/删除产品
//
// 使用:
//   cd frontend
//   npx playwright test tests/e2e/real-optimistic-lock.spec.ts
import { test, expect, type Page, type APIRequestContext } from '@playwright/test'
import { requireIsolatedMutationEnv } from './helpers/isolated-env'

const BASE = process.env.BASE_URL || 'http://localhost:5175'
const BACKEND = process.env.BACKEND_URL || 'http://localhost:5148'
const ADMIN_USER = process.env.ADMIN_USER || 'admin'
const ADMIN_PWD = process.env.ADMIN_PWD || process.env.INITIAL_ADMIN_PASSWORD || 'Admin@2026'

// 1x1 透明 PNG（目录图片上传校验需真实图片签名）
const PIXEL_PNG = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==',
  'base64'
)

// 与 catalog.apply_oem_product_override 白名单保持一致（迁移 065）
const OVERRIDE_KEYS = [
  'productName1', 'productName2', 'type', 'oemBrand', 'oemNo3', 'oem2',
  'h1', 'h2', 'h3', 'h4', 'd1', 'd2', 'd3', 'd4', 'd7', 'd8',
  'media', 'mediaModel', 'sealingMaterial', 'efficiency1', 'efficiency2', 'remark'
]

interface AdminLogin {
  accessToken: string
  refreshToken: string
  user: { username: string; role: string }
  expiresIn: number
}

interface CatalogDetail {
  oemNo1: string
  oemNo1Display: string
  overrideValues: Record<string, string | null> | null
  overrideRowVersion: string | null
}

async function loginViaApi(request: APIRequestContext, username: string, password: string): Promise<AdminLogin> {
  const resp = await request.post(`${BACKEND}/api/auth/login`, {
    data: { username, password },
    headers: { 'Content-Type': 'application/json' },
    timeout: 15000
  })
  if (!resp.ok()) throw new Error(`登录失败 ${username}: ${resp.status()} ${await resp.text()}`)
  return await resp.json()
}

async function injectAuthState(page: Page, login: AdminLogin) {
  const payload = JSON.stringify({
    token: login.accessToken,
    refreshToken: login.refreshToken,
    user: login.user,
    expiresAt: Date.now() + (login.expiresIn || 1800) * 1000
  })
  await page.addInitScript((json: string) => {
    localStorage.setItem('sakura_locale', 'zh-CN')
    localStorage.setItem('sakura_admin_auth', json)
  }, payload)
}

async function getDetail(request: APIRequestContext, token: string, oemNo1: string): Promise<CatalogDetail> {
  const resp = await request.get(`${BACKEND}/api/admin/oem-catalog/products/${encodeURIComponent(oemNo1)}`, {
    headers: { Authorization: `Bearer ${token}` },
    timeout: 15000
  })
  if (!resp.ok()) throw new Error(`获取目录详情失败: ${resp.status()} ${await resp.text()}`)
  return await resp.json()
}

async function putOverride(
  request: APIRequestContext,
  token: string,
  oemNo1: string,
  values: Record<string, string | null>,
  rowVersion: string | null
) {
  return request.put(`${BACKEND}/api/admin/oem-catalog/products/override/${encodeURIComponent(oemNo1)}`, {
    headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
    data: { values, rowVersion, changeReason: 'E2E 乐观锁靶子' },
    timeout: 20000
  })
}

/** 用原始覆盖值重建覆盖 JSON：缺失键写 null，保留「未覆盖」语义并覆盖掉测试写入。 */
function restoreValues(original: Record<string, string | null> | null): Record<string, string | null> {
  const values: Record<string, string | null> = {}
  for (const key of OVERRIDE_KEYS) values[key] = original?.[key] ?? null
  return values
}

/** 打开目录编辑抽屉（真实走 /admin/products 列表搜索 → 行内「编辑」）。 */
async function openCatalogDrawer(page: Page, oemNo1: string) {
  await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 60000 })
  const search = page.getByTestId('admin-search-oem2')
  await expect(search).toBeVisible({ timeout: 20000 })
  await search.fill(oemNo1)
  await search.press('Enter')
  // 只取带「编辑」动作按钮的可见行：页面还存在批量结果/隐藏响应式表格行，不能只按单元格文本定位
  const row = page
    .locator('tr')
    .filter({ has: page.getByRole('button', { name: '编辑' }) })
    .filter({ has: page.getByRole('cell', { name: oemNo1, exact: true }) })
    .first()
  await expect(row).toBeVisible({ timeout: 30000 })
  await row.getByRole('button', { name: '编辑' }).click()
  const drawer = page.getByTestId('catalog-edit-drawer')
  await expect(drawer).toBeVisible({ timeout: 15000 })
  // 抽屉骨架屏结束、基础信息表单出现 = GET 目录详情已完成（overrideRowVersion 已回填）
  const oem2Input = drawer.locator('.el-form-item').filter({ hasText: 'OEM 2' }).locator('input').first()
  await expect(oem2Input).toBeVisible({ timeout: 15000 })
  return { drawer, oem2Input }
}

test.describe.serial('目录覆盖乐观锁并发冲突 E2E (SakuraFilter)', () => {
  test.beforeAll(() => requireIsolatedMutationEnv('real-optimistic-lock'))

  let adminLogin: AdminLogin | null = null
  let targetOem = ''
  let originalOverride: Record<string, string | null> | null = null
  let imageSlotPreexisting = false

  // 选择无图片的已有目录产品，测试覆盖与并发上传图片，避免在隔离库创建不可删除的产品。
  test.beforeAll(async ({ request }) => {
    requireIsolatedMutationEnv('real-optimistic-lock')
    adminLogin = await loginViaApi(request, ADMIN_USER, ADMIN_PWD)
    const headers = { Authorization: `Bearer ${adminLogin.accessToken}` }
    const listResp = await request.get(`${BACKEND}/api/admin/oem-catalog/product-management?page=1&pageSize=50`, { headers, timeout: 20000 })
    if (!listResp.ok()) throw new Error(`获取目录列表失败: ${listResp.status()} ${await listResp.text()}`)
    const list = await listResp.json() as { items?: Array<{ oemNoDisplay?: string; oemNo1?: string }> }
    const candidates = (list.items ?? [])
      .map((item) => item.oemNoDisplay || item.oemNo1 || '')
      .filter((oem) => oem.length > 0)

    let fallback: { oem: string; override: Record<string, string | null> | null } | null = null
    for (const candidate of candidates) {
      const detail = await getDetail(request, adminLogin.accessToken, candidate)
      if (!detail.oemNo1Display) continue
      const imgResp = await request.get(`${BACKEND}/api/admin/oem-catalog/products/images/${encodeURIComponent(detail.oemNo1Display)}`, { headers, timeout: 15000 })
      if (!imgResp.ok()) continue
      const images = await imgResp.json() as unknown[]
      if (images.length > 0) continue
      // 优先选择从未被覆盖过的产品，覆盖「无覆盖行时也必须返回行级 rowVersion」的首次编辑路径
      if (detail.overrideValues === null) {
        targetOem = detail.oemNo1Display
        originalOverride = null
        break
      }
      if (!fallback) fallback = { oem: detail.oemNo1Display, override: detail.overrideValues }
    }
    if (!targetOem && fallback) {
      targetOem = fallback.oem
      originalOverride = fallback.override
    }
    if (!targetOem) throw new Error('未找到可用的无图片目录产品，无法运行乐观锁靶子')
  })

  test.afterAll(async ({ request }) => {
    if (!adminLogin || !targetOem) return
    const token = adminLogin.accessToken
    try {
      const latest = await getDetail(request, token, targetOem)
      const resp = await putOverride(request, token, targetOem, restoreValues(originalOverride), latest.overrideRowVersion)
      if (!resp.ok()) console.warn(`[cleanup] 恢复原始覆盖值失败: ${resp.status()} ${await resp.text()}`)
    } catch (error) {
      console.warn('[cleanup] 恢复原始覆盖值异常:', error)
    }
    if (!imageSlotPreexisting) {
      try {
        await request.delete(`${BACKEND}/api/admin/oem-catalog/products/images/${encodeURIComponent(targetOem)}?slot=1`, {
          headers: { Authorization: `Bearer ${token}` },
          timeout: 10000
        })
      } catch { /* 用例 4 已清理时忽略 */ }
    }
  })

  test('1. 共享同一 rowVersion 的两个并发覆盖保存 → 恰好一个 200、一个 409', async ({ request }) => {
    expect(adminLogin).toBeTruthy()
    const token = adminLogin!.accessToken
    const before = await getDetail(request, token, targetOem)
    expect(before.overrideRowVersion, '目录详情必须返回 overrideRowVersion').toBeTruthy()

    const runId = `${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 6)}`.toUpperCase()
    const valuesA = { remark: `E2E-LOCK-A-${runId}` }
    const valuesB = { remark: `E2E-LOCK-B-${runId}` }

    const [respA, respB] = await Promise.all([
      putOverride(request, token, targetOem, valuesA, before.overrideRowVersion),
      putOverride(request, token, targetOem, valuesB, before.overrideRowVersion)
    ])
    const statuses = [respA.status(), respB.status()].sort()
    expect(statuses, `并发结果应为 [200, 409]，实际 [${respA.status()}, ${respB.status()}]`).toEqual([200, 409])

    const failed = respA.status() === 409 ? respA : respB
    const failedBody = await failed.json().catch(() => ({}))
    expect((failedBody as { code?: string }).code).toBe('CATALOG_OVERRIDE_CONFLICT')

    const winnerValues = respA.status() === 200 ? valuesA : valuesB
    const after = await getDetail(request, token, targetOem)
    expect(after.overrideValues?.remark).toBe(winnerValues.remark)
    expect(after.overrideRowVersion).not.toBe(before.overrideRowVersion)
  })

  test('2. 抽屉双开并发保存 → 后保存者收到 409 单条提示且不覆盖前者', async ({ browser, request }) => {
    test.setTimeout(180000)
    expect(adminLogin).toBeTruthy()
    const token = adminLogin!.accessToken
    const runId = `${Date.now().toString(36)}`.slice(-6).toUpperCase()
    const valueA = `E2ELOCKA${runId}`
    const valueB = `E2ELOCKB${runId}`

    const ctxA = await browser.newContext()
    const ctxB = await browser.newContext()
    const pageA = await ctxA.newPage()
    const pageB = await ctxB.newPage()

    try {
      await injectAuthState(pageA, adminLogin!)
      await injectAuthState(pageB, adminLogin!)

      const viewA = await openCatalogDrawer(pageA, targetOem)
      const viewB = await openCatalogDrawer(pageB, targetOem)

      // A 修改 OEM 2 并保存成功
      await viewA.oem2Input.fill(valueA)
      const putAPromise = pageA.waitForResponse(
        (resp) => resp.url().includes('/api/admin/oem-catalog/products/override/') && resp.request().method() === 'PUT',
        { timeout: 30000 }
      )
      await viewA.drawer.getByRole('button', { name: '保存覆盖值' }).click()
      const putA = await putAPromise
      expect(putA.status(), `A 保存应成功: ${await putA.text()}`).toBe(200)
      await expect(viewA.drawer).toBeHidden({ timeout: 10000 })

      // B 使用打开时加载的旧 rowVersion 保存 → 409
      await viewB.oem2Input.fill(valueB)
      const putBPromise = pageB.waitForResponse(
        (resp) => resp.url().includes('/api/admin/oem-catalog/products/override/') && resp.request().method() === 'PUT',
        { timeout: 30000 }
      )
      await viewB.drawer.getByRole('button', { name: '保存覆盖值' }).click()
      const putB = await putBPromise
      expect(putB.status()).toBe(409)
      expect(((await putB.json()) as { code?: string }).code).toBe('CATALOG_OVERRIDE_CONFLICT')

      // 409 只弹表单业务提示 1 条：拦截器的通用「资源已存在 (冲突)」必须被抑制
      await expect(pageB.locator('.el-message--error').filter({ hasText: '目录已被其他用户修改，请关闭后重新打开再保存' }).first())
        .toBeVisible({ timeout: 5000 })
      // 等消息入场动画完成再截图（toBeVisible 会在过渡动画中提前通过）
      await pageB.waitForTimeout(400)
      await pageB.screenshot({ path: 'test-results/real-lock-1-conflict.png' })
      await expect(pageB.locator('.el-message--error').filter({ hasText: '资源已存在' })).toHaveCount(0)
      // 冲突后抽屉保持打开，用户输入不丢（关闭后重新打开即可刷新 rowVersion）
      await expect(viewB.drawer).toBeVisible()
      await expect(viewB.oem2Input).toHaveValue(valueB)

      // 后保存者没有覆盖先保存者的数据
      const detail = await getDetail(request, token, targetOem)
      expect(detail.overrideValues?.oem2).toBe(valueA)
    } finally {
      await ctxA.close()
      await ctxB.close()
    }
  })

  test('3. 恢复原始覆盖值 → 不残留测试写入', async ({ request }) => {
    expect(adminLogin).toBeTruthy()
    const token = adminLogin!.accessToken
    const latest = await getDetail(request, token, targetOem)
    const resp = await putOverride(request, token, targetOem, restoreValues(originalOverride), latest.overrideRowVersion)
    expect(resp.status(), `恢复失败: ${await resp.text()}`).toBe(200)

    const after = await getDetail(request, token, targetOem)
    for (const key of ['oem2', 'remark']) {
      expect(after.overrideValues?.[key] ?? null, `${key} 应恢复原值`).toBe(originalOverride?.[key] ?? null)
    }
  })

  test('4. 同槽位并发上传目录图片 → 单行 upsert，无 500/重复行', async ({ request }) => {
    test.setTimeout(120000)
    expect(adminLogin).toBeTruthy()
    const token = adminLogin!.accessToken
    const encoded = encodeURIComponent(targetOem)

    const upload = (name: string, extraBytes: number) =>
      request.post(`${BACKEND}/api/admin/oem-catalog/products/images/${encoded}?slot=1`, {
        headers: { Authorization: `Bearer ${token}` },
        multipart: {
          file: {
            name,
            mimeType: 'image/png',
            buffer: Buffer.concat([PIXEL_PNG, Buffer.alloc(extraBytes, 1)])
          }
        },
        timeout: 20000
      })

    const [respA, respB] = await Promise.all([upload('a.png', 0), upload('b.png', 16)])
    expect(respA.status(), `并发上传 A 失败: ${await respA.text()}`).toBe(200)
    expect(respB.status(), `并发上传 B 失败: ${await respB.text()}`).toBe(200)

    const listResp = await request.get(`${BACKEND}/api/admin/oem-catalog/products/images/${encoded}`, {
      headers: { Authorization: `Bearer ${token}` },
      timeout: 15000
    })
    expect(listResp.ok()).toBeTruthy()
    const images = await listResp.json() as Array<{ slot: number }>
    expect(images.filter((image) => image.slot === 1)).toHaveLength(1)

    // 清理本次上传的槽位图，避免污染隔离库
    const del = await request.delete(`${BACKEND}/api/admin/oem-catalog/products/images/${encoded}?slot=1`, {
      headers: { Authorization: `Bearer ${token}` },
      timeout: 15000
    })
    expect(del.status()).toBe(204)
    imageSlotPreexisting = true // 避免 afterAll 重复删除
  })
})
