// 管理员模块串行回归：一次登录，复用同一 JWT，避免生产限流造成误报。
// 仅执行页面加载和只读交互，不创建、修改或删除生产数据。
import { test, expect, type Page } from '@playwright/test'

const BASE = process.env.BASE_URL || 'http://localhost:5175'
const BACKEND = process.env.BACKEND_URL || 'http://localhost:5148'
const ADMIN_PWD = process.env.ADMIN_PWD || process.env.INITIAL_ADMIN_PASSWORD || 'Admin@2026'

type Auth = { accessToken: string; refreshToken: string; user: unknown; expiresIn?: number }

let auth: Auth

async function loginOnce(request: Parameters<Parameters<typeof test.beforeAll>[0]>[0]['request']): Promise<Auth> {
  const response = await request.post(`${BACKEND}/api/auth/login`, {
    data: { username: 'admin', password: ADMIN_PWD },
    headers: { 'Content-Type': 'application/json' },
    timeout: 15000
  })
  expect(response.ok(), `管理员单次登录失败: ${response.status()}`).toBeTruthy()
  return await response.json() as Auth
}

async function openAsAdmin(page: Page, path: string): Promise<{ body: string; errors: string[]; badResponses: string[]; elapsed: number }> {
  await page.addInitScript((a: Auth) => {
    localStorage.setItem('sakura_locale', 'zh-CN')
    localStorage.setItem('sakura_admin_auth', JSON.stringify({
      token: a.accessToken,
      refreshToken: a.refreshToken,
      user: a.user,
      expiresAt: Date.now() + (a.expiresIn ?? 3600) * 1000
    }))
  }, auth)
  const errors: string[] = []
  const badResponses: string[] = []
  const onError = (error: Error) => errors.push(error.message)
  const onResponse = (response: import('@playwright/test').Response) => {
    if (response.status() >= 400 && !response.url().includes('/favicon')) badResponses.push(`${response.status()} ${response.url()}`)
  }
  page.on('pageerror', onError)
  page.on('response', onResponse)
  const started = Date.now()
  let response
  try {
    response = await page.goto(`${BASE}${path}`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await page.locator('body').waitFor({ state: 'visible', timeout: 10000 })
    await page.waitForTimeout(700)
    const body = await page.locator('body').innerText()
    expect(response?.status()).toBe(200)
    expect(body.trim().length).toBeGreaterThan(20)
    expect(body).not.toContain('应用程序错误')
    expect(body).not.toContain('Application error')
    return { body, errors, badResponses, elapsed: Date.now() - started }
  } finally {
    page.off('pageerror', onError)
    page.off('response', onResponse)
  }
}

test.describe.serial('管理员模块串行回归（单次 JWT）', () => {
  test.beforeAll(async ({ request }) => {
    auth = await loginOnce(request)
  })

  test('核心产品、搜索、目录模块', async ({ page }) => {
    // ADR #64: 产品编辑收敛到目录编辑抽屉，旧 /admin/products/new 路由不再纳入回归
    for (const path of ['/admin/products', '/admin/oem-catalog', '/admin/oem-compare', '/admin/compare']) {
      const result = await openAsAdmin(page, path)
      expect(result.errors, `${path} 页面异常`).toEqual([])
      expect(result.badResponses, `${path} 接口异常`).toEqual([])
      expect(result.elapsed, `${path} 加载超过 5 秒`).toBeLessThan(5000)
    }
  })

  test('八个字典与 OEM 排序模块', async ({ page }) => {
    for (const path of ['/admin/dict/oem-brands', '/admin/dict/product-name1s', '/admin/dict/product-name2s', '/admin/dict/types', '/admin/dict/oem-no3s', '/admin/dict/medias', '/admin/dict/machines', '/admin/dict/engines', '/admin/xrefs/reorder']) {
      const result = await openAsAdmin(page, path)
      expect(result.errors, `${path} 页面异常`).toEqual([])
      expect(result.badResponses, `${path} 接口异常`).toEqual([])
      expect(result.elapsed, `${path} 加载超过 5 秒`).toBeLessThan(5000)
    }
  })

  test('运维、ETL、监控、告警、用户与帮助模块', async ({ page }) => {
    for (const path of ['/admin/etl', '/admin/perf', '/admin/alerts', '/admin/users', '/admin/ops', '/admin/errors', '/admin/api-docs', '/admin/help', '/admin/site-content']) {
      const result = await openAsAdmin(page, path)
      expect(result.errors, `${path} 页面异常`).toEqual([])
      expect(result.badResponses, `${path} 接口异常`).toEqual([])
      expect(result.elapsed, `${path} 加载超过 5 秒`).toBeLessThan(5000)
    }
  })

  test('产品管理高级筛选面板可展开、应用后保持、清空可恢复', async ({ page }) => {
    await openAsAdmin(page, '/admin/products')
    const advanced = page.getByRole('button', { name: '高级筛选', exact: true })
    await expect(advanced).toBeVisible()
    await advanced.click()
    await expect(page.getByRole('button', { name: '应用', exact: true })).toBeVisible()
    await page.getByRole('button', { name: '应用', exact: true }).click()
    await expect(page.getByTestId('admin-filter-clear')).toBeVisible()
    await page.getByTestId('admin-filter-clear').click()
    await expect(page.getByRole('button', { name: '高级筛选', exact: true })).toBeVisible()
  })

  test('OEM 目录数据加载完成且 MR.1 当前为空', async ({ page }) => {
    const result = await openAsAdmin(page, '/admin/oem-catalog')
    // 总量随隔离库种子数据变化；验证页面展示真实计数，而不是绑定生产数据规模。
    expect(result.body).toMatch(/共\s*[\d,]+\s*条/)
    expect(result.body).toContain('MR.1 尚未定义')
  })
})
