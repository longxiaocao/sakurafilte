import { test, expect } from '@playwright/test'

const BASE = process.env.BASE_URL || 'http://localhost:5175'

test('OEM 目录编辑分区切换并按 OEM NO 1 上传替换删除图片', async ({ page }) => {
  let storedImage: { slot: number; imageKey: string; imageUrl: string; contentType: string; sizeBytes: number; uploadedBy: string; uploadedAt: string } | null = null
  const imageWrites: string[] = []
  await page.addInitScript(() => {
    localStorage.setItem('sakura_locale', 'zh-CN')
    localStorage.setItem('sakura_admin_auth', JSON.stringify({
      token: 'playwright-mock-token',
      refreshToken: 'playwright-mock-refresh-token',
      user: { username: 'playwright', role: 'admin' },
      expiresAt: Date.now() + 60_000
    }))
  })
  await page.route('**/api/admin/oem-catalog/**', async (route) => {
    const request = route.request()
    const path = new URL(request.url()).pathname
    if (request.method() === 'GET' && path.endsWith('/product-management')) {
      await route.fulfill({ json: { page: 1, pageSize: 50, total: 1, items: [{ id: 0, isCatalog: true, oemNoDisplay: 'SH 56212', oemBrand: 'MANN', mr1: null, type: 'hydraulic' }] } })
      return
    }
    if (request.method() === 'GET' && decodeURIComponent(path).endsWith('/products/SH 56212')) {
      await route.fulfill({ json: { oemNo1: 'SH 56212', oemNo1Display: 'SH 56212', specPayload: {}, overrideValues: {}, overrideRowVersion: '123' } })
      return
    }
    if (path.includes('/products/images/')) {
      if (request.method() === 'GET') {
        await route.fulfill({ json: storedImage ? [storedImage] : [] })
      } else if (request.method() === 'POST') {
        const slot = Number(new URL(request.url()).searchParams.get('slot'))
        imageWrites.push(request.method())
        storedImage = { slot, imageKey: 'catalog-products/SH56212/1.png', imageUrl: 'https://images.test/catalog-products/SH56212/1.png', contentType: 'image/png', sizeBytes: 8 + imageWrites.length, uploadedBy: 'tester', uploadedAt: '2026-10-21T00:00:00Z' }
        await route.fulfill({ json: storedImage })
      } else if (request.method() === 'DELETE') {
        imageWrites.push(request.method())
        storedImage = null
        await route.fulfill({ status: 204, body: '' })
      } else {
        await route.fulfill({ status: 405 })
      }
      return
    }
    await route.fulfill({ json: { page: 1, pageSize: 50, total: 0, items: [] } })
  })

  await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
  await page.getByRole('button', { name: '编辑' }).click()
  const drawer = page.getByTestId('catalog-edit-drawer')
  await expect(drawer).toBeVisible()
  await expect(drawer.getByTestId('catalog-edit-mr1-input')).toBeVisible()
  await expect(drawer.getByTestId('catalog-edit-mr1-save')).toBeVisible()
  await drawer.getByRole('tab', { name: '尺寸' }).click()
  await expect(drawer.getByLabel('D1')).toBeVisible()
  await drawer.getByRole('tab', { name: '性能' }).click()
  await expect(drawer.getByLabel('Media', { exact: true })).toBeVisible()
  await drawer.getByRole('tab', { name: '图片' }).click()

  const slotOne = drawer.locator('input[type="file"]').first()
  await slotOne.setInputFiles({ name: 'filter.png', mimeType: 'image/png', buffer: Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]) })
  await expect(drawer.locator('img')).toBeVisible()
  await expect.poll(() => imageWrites.length).toBe(1)

  await slotOne.setInputFiles({ name: 'filter-replacement.png', mimeType: 'image/png', buffer: Buffer.from([137, 80, 78, 71, 13, 10, 26, 10, 1]) })
  await expect.poll(() => imageWrites.length).toBe(2)
  await drawer.getByRole('button', { name: '删除' }).click()
  await expect(drawer.getByText('暂无图片').first()).toBeVisible()
  expect(imageWrites).toEqual(['POST', 'POST', 'DELETE'])
})

// 阶段 5: 失败路径与契约 —— 分区切换不丢输入、上传失败可重试、并发 409 可恢复、不触达 legacy products API
test('OEM 目录编辑失败路径与 MR.1 契约', async ({ page }) => {
  const legacyRequests: string[] = []
  let failNextUpload = true
  let uploaded = false
  let overrideBody: Record<string, any> | null = null

  await page.addInitScript(() => {
    localStorage.setItem('sakura_locale', 'zh-CN')
    localStorage.setItem('sakura_admin_auth', JSON.stringify({
      token: 'playwright-mock-token',
      refreshToken: 'playwright-mock-refresh-token',
      user: { username: 'playwright', role: 'admin' },
      expiresAt: Date.now() + 60_000
    }))
  })
  page.on('request', (request) => {
    const path = new URL(request.url()).pathname
    // 目录编辑只能走 /api/admin/oem-catalog/**；命中旧产品表端点即为越界调用
    if (path.startsWith('/api/admin/products')) legacyRequests.push(path)
  })

  await page.route('**/api/admin/oem-catalog/**', async (route) => {
    const request = route.request()
    const path = new URL(request.url()).pathname
    if (request.method() === 'GET' && path.endsWith('/product-management')) {
      await route.fulfill({ json: { page: 1, pageSize: 50, total: 1, items: [{ id: 0, isCatalog: true, oemNoDisplay: 'SH 56212', oemBrand: 'MANN', mr1: null, type: 'hydraulic' }] } })
      return
    }
    if (request.method() === 'GET' && decodeURIComponent(path).endsWith('/products/SH 56212')) {
      await route.fulfill({ json: { oemNo1: 'SH 56212', oemNo1Display: 'SH 56212', specPayload: {}, overrideValues: {}, overrideRowVersion: '123' } })
      return
    }
    if (path.includes('/products/images/')) {
      if (request.method() === 'GET') {
        await route.fulfill({ json: uploaded ? [{ slot: 1, imageKey: 'catalog-products/SH56212/1.png', imageUrl: 'https://images.test/catalog-products/SH56212/1.png', contentType: 'image/png', sizeBytes: 8, uploadedBy: 'tester', uploadedAt: '2026-10-21T00:00:00Z' }] : [] })
        return
      }
      if (request.method() === 'POST') {
        if (failNextUpload) {
          failNextUpload = false
          await route.fulfill({ status: 500, json: { detail: '模拟上传失败' } })
          return
        }
        uploaded = true
        await route.fulfill({ json: { slot: 1, imageKey: 'catalog-products/SH56212/1.png', imageUrl: 'https://images.test/catalog-products/SH56212/1.png', contentType: 'image/png', sizeBytes: 8, uploadedBy: 'tester', uploadedAt: '2026-10-21T00:00:00Z' } })
        return
      }
      await route.fulfill({ status: 204, body: '' })
      return
    }
    if (request.method() === 'PUT' && path.includes('/products/override/')) {
      overrideBody = request.postDataJSON()
      await route.fulfill({ status: 409, json: { code: 'CATALOG_OVERRIDE_CONFLICT', detail: '模拟并发冲突' } })
      return
    }
    await route.fulfill({ json: { page: 1, pageSize: 50, total: 0, items: [] } })
  })

  await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
  await page.getByRole('button', { name: '编辑' }).click()
  const drawer = page.getByTestId('catalog-edit-drawer')
  await expect(drawer).toBeVisible()

  // 分区切换不重置表单
  const nameInput = drawer.getByLabel('产品名 1')
  await nameInput.fill('CAT 320D FILTER')
  await drawer.getByRole('tab', { name: '尺寸' }).click()
  await expect(drawer.getByLabel('D1')).toBeVisible()
  await drawer.getByRole('tab', { name: '基础信息' }).click()
  await expect(nameInput).toHaveValue('CAT 320D FILTER')

  // 上传失败提示且可重试
  await drawer.getByRole('tab', { name: '图片' }).click()
  const slotOne = drawer.locator('input[type="file"]').first()
  const png = { name: 'filter.png', mimeType: 'image/png', buffer: Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]) }
  await slotOne.setInputFiles(png)
  await expect(page.getByText('模拟上传失败')).toBeVisible()
  await expect(slotOne).toBeEnabled()
  await slotOne.setInputFiles(png)
  await expect(drawer.locator('img')).toBeVisible()

  // 并发 409 提示且抽屉保持打开, 可重新打开恢复
  await drawer.getByRole('button', { name: '保存覆盖值' }).click()
  await expect(page.getByText('目录已被其他用户修改，请关闭后重新打开再保存')).toBeVisible()
  await expect(drawer).toBeVisible()

  // MR.1 不进入覆盖值写入
  expect(overrideBody).not.toBeNull()
  expect(overrideBody!.values).not.toHaveProperty('mr1')
  expect(legacyRequests).toEqual([])
})
