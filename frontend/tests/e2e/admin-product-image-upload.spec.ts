// v27-5: 管理员产品图片上传 E2E (ADR #64 阶段 B：迁移到 catalog 编辑抽屉)
//
// 目的:
//   验证目录编辑抽屉的图片区（槽位 1-6）：加载、上传成功、上传失败单提示、详情槽位上传、删除与空槽位展示。
//   原靶子依赖旧 /admin/products/:id/edit 表单与 /api/admin/products/{oem}/images/*，
//   旧表单下线前迁移到 catalog 抽屉与 /api/admin/oem-catalog/products/images/{oem}。
//
// 设计:
//   - 用 page.route mock 所有目录 API，不依赖真实后端与对象存储
//   - 抽屉内上传/删除失败由抽屉 catch 展示 detail；uploadImage/removeImage 传 suppressErrorToast，
//     断言只出现一条具体提示且不出现拦截器通用「请求失败 (400)」
//   - 覆盖 6 个测试用例: 抽屉加载 / 主图上传成功 / 上传失败单提示 / 槽位 2 上传 / 删除 / 空槽位展示
//
// 使用:
//   cd frontend
//   npx playwright test tests/e2e/admin-product-image-upload.spec.ts
import { test, expect, type Page } from '@playwright/test'

const BASE = process.env.BASE_URL || 'http://localhost:5175'
const ADMIN_TOKEN = process.env.ADMIN_TOKEN || 'dev-admin-token-rotate-in-prod-MZK4R9P3X6V2N7Q1L5F0B8H3C'
const CATALOG_OEM = 'P-TEST-001'

// 1x1 透明 PNG (用于 setInputFiles 上传)
const PIXEL_PNG = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==',
  'base64'
)

// 目录产品管理列表行（isCatalog=true 才会打开目录编辑抽屉）
const MOCK_CATALOG_ROW = {
  id: 123,
  isCatalog: true,
  oemNoDisplay: CATALOG_OEM,
  oemBrand: 'BOSCH',
  oemNo3: 'OEM3-001',
  mr1: null,
  type: 'OIL FILTER',
  d1Mm: 80,
  updatedAt: '2026-12-29T00:00:00Z'
}

// 目录产品详情（抽屉回填字段）
const MOCK_CATALOG_DETAIL = {
  oemNo1: CATALOG_OEM,
  oemNo1Display: CATALOG_OEM,
  productNameCandidates: ['Test Product'],
  specPayload: { type: 'OIL FILTER', d1: '80', media: 'Paper' },
  overrideValues: {},
  overrideRowVersion: '1'
}

function mockCatalogImage(slot: number, ext = 'png', tag = 'primary') {
  return {
    slot,
    imageKey: `catalog-products/${CATALOG_OEM}/${slot}.${ext}`,
    imageUrl: `${BASE}/test-${tag}.jpg`,
    contentType: 'image/png',
    sizeBytes: 1024,
    uploadedBy: 'admin',
    uploadedAt: '2026-12-29T00:00:00Z'
  }
}

function problemDetails(status: number, errorCode: string, title: string, detail = title, instance = '/api/admin/oem-catalog/products/images') {
  return {
    type: `https://httpstatuses.io/${status}`,
    title,
    status,
    detail,
    instance,
    errorCode
  }
}

async function injectAdminToken(page: Page) {
  await page.addInitScript((token) => {
    localStorage.setItem('sakura_admin_token', token)
    localStorage.setItem('sakura_admin_auth', JSON.stringify({
      token: token,
      refreshToken: '',
      user: { id: 1, username: 'admin', role: 'admin' },
      expiresAt: Date.now() + 3600000
    }))
    localStorage.setItem('sakura_locale', 'zh-CN')
  }, ADMIN_TOKEN)
}

interface CatalogRoutesOptions {
  images?: ReturnType<typeof mockCatalogImage>[]
  onUpload?: (slot: number, route: any) => Promise<void>
  onDelete?: (slot: number, route: any) => Promise<void>
}

/** mock 目录 API：列表、详情、图片列表、上传、删除；返回当前图片列表供断言读取 */
async function mockCatalogRoutes(page: Page, options: CatalogRoutesOptions = {}) {
  const images = options.images ?? []
  await page.route('**/api/admin/oem-catalog/**', async (route) => {
    const request = route.request()
    const url = new URL(request.url())
    const path = url.pathname
    if (request.method() === 'GET' && path.endsWith('/product-management')) {
      await route.fulfill({
        status: 200,
        contentType: 'application/json',
        body: JSON.stringify({ page: 1, pageSize: 50, total: 1, items: [MOCK_CATALOG_ROW] })
      })
      return
    }
    if (request.method() === 'GET' && decodeURIComponent(path).endsWith(`/products/images/${CATALOG_OEM}`)) {
      await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(images) })
      return
    }
    if (request.method() === 'GET' && decodeURIComponent(path).endsWith(`/products/${CATALOG_OEM}`)) {
      await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(MOCK_CATALOG_DETAIL) })
      return
    }
    if (request.method() === 'POST' && decodeURIComponent(path).endsWith(`/products/images/${CATALOG_OEM}`)) {
      const slot = Number(url.searchParams.get('slot') || 1)
      if (options.onUpload) {
        await options.onUpload(slot, route)
      } else {
        const uploaded = mockCatalogImage(slot, 'png', `slot-${slot}`)
        const existing = images.findIndex((image) => image.slot === slot)
        if (existing >= 0) images[existing] = uploaded
        else images.push(uploaded)
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(uploaded) })
      }
      return
    }
    if (request.method() === 'DELETE' && decodeURIComponent(path).endsWith(`/products/images/${CATALOG_OEM}`)) {
      const slot = Number(url.searchParams.get('slot') || 1)
      if (options.onDelete) {
        await options.onDelete(slot, route)
      } else {
        const existing = images.findIndex((image) => image.slot === slot)
        if (existing >= 0) images.splice(existing, 1)
        await route.fulfill({ status: 204, body: '' })
      }
      return
    }
    // 其他目录只读请求（summary 等）返回空对象，避免真实后端依赖
    await route.fulfill({ status: 200, contentType: 'application/json', body: '{}' })
  })
  return images
}

/** 打开目录编辑抽屉并切换到图片 tab */
async function openCatalogImageTab(page: Page) {
  await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 40000 })
  await page.getByRole('button', { name: '编辑' }).first().click()
  const drawer = page.getByTestId('catalog-edit-drawer')
  await expect(drawer).toBeVisible({ timeout: 10000 })
  const imgTab = drawer.locator('.el-tabs__item').filter({ hasText: '图片' }).first()
  await expect(imgTab).toBeVisible({ timeout: 10000 })
  await imgTab.click()
  await expect(imgTab).toHaveClass(/is-active/)
  await expect(drawer.locator('.el-tab-pane[aria-hidden="false"] input[type="file"]').first()).toBeAttached({ timeout: 5000 })
  return drawer
}

test.describe('v27-5 管理员目录图片上传 E2E（catalog 抽屉）', () => {
  test('1. 编辑模式目录抽屉加载 + 图片区 6 个槽位可见', async ({ page }) => {
    await injectAdminToken(page)
    await mockCatalogRoutes(page)
    const drawer = await openCatalogImageTab(page)
    // OEM 锚点只读展示
    await expect(drawer.getByText(CATALOG_OEM)).toBeVisible()
    await expect(drawer.locator('.el-tab-pane[aria-hidden="false"] input[type="file"]')).toHaveCount(6)
    await expect(drawer.getByText('图片 1')).toBeVisible()
    await page.waitForTimeout(400)
    await page.screenshot({ path: 'test-results/e2e-v27-5-product-form-edit.png' })
  })

  test('2. 上传主图成功 → 单条成功提示 + 图片显示', async ({ page }) => {
    await injectAdminToken(page)
    const images = await mockCatalogRoutes(page)
    const drawer = await openCatalogImageTab(page)
    const fileInput = drawer.locator('.el-tab-pane[aria-hidden="false"] input[type="file"]').nth(0)
    await fileInput.setInputFiles({ name: 'test.png', mimeType: 'image/png', buffer: PIXEL_PNG })
    // 抽屉保存成功后重新拉取图片列表
    const successMsg = page.locator('.el-message__content').filter({ hasText: '目录图片已保存' })
    await expect(successMsg).toBeVisible({ timeout: 5000 })
    await expect(drawer.locator('img[src*="test-slot-1.jpg"]')).toBeAttached({ timeout: 5000 })
    expect(images).toHaveLength(1)
    expect(images[0].slot).toBe(1)
    await page.waitForTimeout(400)
    await page.screenshot({ path: 'test-results/e2e-v27-5-upload-primary-success.png' })
  })

  test('3. 上传失败 → 只显示一条具体错误提示（无拦截器通用提示重复弹窗）', async ({ page }) => {
    await injectAdminToken(page)
    await mockCatalogRoutes(page, {
      onUpload: async (_slot, route) => {
        await route.fulfill({
          status: 400,
          contentType: 'application/json',
          body: JSON.stringify(problemDetails(400, 'CATALOG_IMAGE_INVALID', 'Bad Request', '图片内容与声明的类型不匹配'))
        })
      }
    })
    const drawer = await openCatalogImageTab(page)
    const fileInput = drawer.locator('.el-tab-pane[aria-hidden="false"] input[type="file"]').nth(0)
    await fileInput.setInputFiles({ name: 'test.png', mimeType: 'image/png', buffer: PIXEL_PNG })
    const specificMsg = page.locator('.el-message__content').filter({ hasText: '图片内容与声明的类型不匹配' })
    await expect(specificMsg).toHaveCount(1, { timeout: 5000 })
    await expect(page.locator('.el-message__content').filter({ hasText: /请求失败.*400/ })).toHaveCount(0)
    await page.waitForTimeout(400)
    await page.screenshot({ path: 'test-results/e2e-v27-5-upload-primary-error-single-toast.png' })
  })

  test('4. 上传槽位 2 详情图成功 → 按 slot=2 提交并显示图片', async ({ page }) => {
    await injectAdminToken(page)
    const uploadSlots: number[] = []
    const images = await mockCatalogRoutes(page, {
      onUpload: async (slot, route) => {
        uploadSlots.push(slot)
        const uploaded = mockCatalogImage(slot, 'png', `slot-${slot}-detail`)
        images.push(uploaded)
        await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(uploaded) })
      }
    })
    const drawer = await openCatalogImageTab(page)
    const slot2Input = drawer.locator('.el-tab-pane[aria-hidden="false"] input[type="file"]').nth(1)
    await slot2Input.setInputFiles({ name: 'detail.png', mimeType: 'image/png', buffer: PIXEL_PNG })
    await expect(page.locator('.el-message__content').filter({ hasText: '目录图片已保存' })).toBeVisible({ timeout: 5000 })
    expect(uploadSlots).toEqual([2])
    await expect(drawer.locator('img[src*="test-slot-2-detail.jpg"]')).toBeAttached({ timeout: 5000 })
    await expect(drawer.locator('img[src*="test-slot-1"]')).toHaveCount(0)
    await page.waitForTimeout(400)
    await page.screenshot({ path: 'test-results/e2e-v27-5-upload-detail-slot2-success.png' })
  })

  test('5. 删除主图成功 → 单条已删除提示 + 槽位恢复为空', async ({ page }) => {
    await injectAdminToken(page)
    const images = await mockCatalogRoutes(page, { images: [mockCatalogImage(1, 'png', 'primary')] })
    const drawer = await openCatalogImageTab(page)
    await expect(drawer.locator('img[src*="test-primary.jpg"]')).toBeAttached()
    const deleteBtn = drawer.locator('.el-tab-pane[aria-hidden="false"] button').filter({ hasText: '删除' }).first()
    await deleteBtn.click()
    await expect(page.locator('.el-message__content').filter({ hasText: '目录图片已删除' })).toBeVisible({ timeout: 5000 })
    await expect(drawer.locator('img[src*="test-primary.jpg"]')).toHaveCount(0)
    expect(images).toHaveLength(0)
    await page.waitForTimeout(400)
    await page.screenshot({ path: 'test-results/e2e-v27-5-delete-primary-success.png' })
  })

  test('6. 空槽位显示暂无图片 + 无旧表单保存提示', async ({ page }) => {
    await injectAdminToken(page)
    await mockCatalogRoutes(page)
    const drawer = await openCatalogImageTab(page)
    // 6 个槽位均为空 → 6 处「暂无图片」
    await expect(drawer.locator('.el-tab-pane[aria-hidden="false"]').getByText('暂无图片')).toHaveCount(6)
    // 目录抽屉无旧表单的图片暂存区提示
    await expect(page.locator('[data-testid="image-section-save-hint"]')).toHaveCount(0)
    await page.waitForTimeout(400)
    await page.screenshot({ path: 'test-results/e2e-v27-5-product-form-new.png' })
  })
})
