import { test, expect } from '@playwright/test'

const BASE = process.env.BASE_URL || 'http://localhost:5175'

test('OEM 目录图片可按 OEM NO 1 上传、替换和删除，且 MR.1 保持为空', async ({ page }) => {
  await page.addInitScript(() => {
    localStorage.setItem('sakura_locale', 'zh-CN')
    localStorage.setItem('sakura_admin_auth', JSON.stringify({
      token: 'e2e-mocked-admin-token',
      refreshToken: '',
      user: { username: 'e2e', role: 'admin' },
      expiresAt: Date.now() + 60_000
    }))
  })

  let storedImage: Record<string, unknown> | null = null
  const imageRequests: string[] = []
  await page.route('**/api/admin/oem-catalog/**', async (route) => {
    const request = route.request()
    const path = new URL(request.url()).pathname
    const url = new URL(request.url())
    if (request.method() === 'GET' && path.endsWith('/product-management')) {
      await route.fulfill({ json: { page: 1, pageSize: 50, total: 1, items: [{ id: 0, isCatalog: true, oemNoDisplay: 'SH 56212', mr1: null }] } })
    } else if (request.method() === 'GET' && path.includes('/products/images/')) {
      imageRequests.push(`GET:${decodeURIComponent(path)}`)
      await route.fulfill({ json: storedImage ? [storedImage] : [] })
    } else if (request.method() === 'POST' && path.includes('/products/images/')) {
      imageRequests.push(`POST:${decodeURIComponent(path)}?slot=${url.searchParams.get('slot')}`)
      storedImage = { slot: Number(url.searchParams.get('slot')), imageKey: 'catalog-products/SH56212/1.png', imageUrl: 'https://localhost/test-image.png', contentType: 'image/png', sizeBytes: 68, uploadedBy: 'e2e', uploadedAt: '2026-10-21T00:00:00Z' }
      await route.fulfill({ json: storedImage })
    } else if (request.method() === 'DELETE' && path.includes('/products/images/')) {
      imageRequests.push(`DELETE:${decodeURIComponent(path)}?slot=${url.searchParams.get('slot')}`)
      storedImage = null
      await route.fulfill({ status: 204, body: '' })
    } else if (request.method() === 'GET') {
      await route.fulfill({ json: { oemNo1: 'SH 56212', oemNo1Display: 'SH 56212', productNameCandidates: ['Hydraulic Filter'], specPayload: {}, overrideValues: {}, overrideRowVersion: '123' } })
    } else {
      await route.fulfill({ json: { page: 1, pageSize: 50, total: 0, items: [] } })
    }
  })

  await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded', timeout: 15000 })
  await page.getByRole('button', { name: '编辑' }).click()
  const drawer = page.getByTestId('catalog-edit-drawer')
  await expect(drawer.getByTestId('catalog-edit-mr1-input')).toBeVisible()
  await expect(drawer.getByTestId('catalog-edit-mr1-save')).toBeVisible()
  await drawer.getByRole('tab', { name: '图片' }).click()
  const fileInput = drawer.locator('input[type="file"]').first()
  const png = Buffer.from('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+/pWQAAAAASUVORK5CYII=', 'base64')

  await fileInput.setInputFiles({ name: 'filter.png', mimeType: 'image/png', buffer: png })
  await expect(drawer.locator('img[src="https://localhost/test-image.png"]')).toBeVisible()
  await fileInput.setInputFiles({ name: 'filter-replacement.png', mimeType: 'image/png', buffer: png })
  await expect(drawer.locator('img[src="https://localhost/test-image.png"]')).toBeVisible()
  await drawer.getByRole('button', { name: '删除' }).click()
  await expect(drawer.getByText('暂无图片').first()).toBeVisible()

  expect(imageRequests.filter((request) => request.startsWith('POST:'))).toHaveLength(2)
  expect(imageRequests).toContain('DELETE:/api/admin/oem-catalog/products/images/SH 56212?slot=1')
  expect(imageRequests.every((request) => request.includes('/SH 56212'))).toBe(true)
})
