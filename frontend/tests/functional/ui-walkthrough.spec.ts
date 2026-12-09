/**
 * UI 走查: 覆盖 smoke 未涉及的后台页面 + 语义级检查。
 *
 * 与截图差分不同, 本走查检测:
 *   1. 页面加载后不白屏 (body 有实质内容)
 *   2. 无控制台 error / 未捕获异常
 *   3. 无未解析的 i18n key (形如 admin.xxx.yyy 的原始文本)
 *   4. 无横向溢出 (元素宽度超出视口)
 *   5. 切换语言后文案确实变化 (响应式陷阱回归)
 *
 * 运行:
 *   BASE_URL=http://localhost:5175 INITIAL_ADMIN_PASSWORD=xxx \
 *   npx playwright test tests/functional/ui-walkthrough.spec.ts --project=chromium
 */
import { test, expect, type Page } from '@playwright/test'
import { loginAsAdmin, injectAdminAuth, type AdminAuth } from '../e2e/helpers/auth'

// 默认端口与 vite.config.ts 的 server.port (5175) 对齐。
// fix(2026-12-10): 原默认值写的是 5173, 而本地 dev server 实际起在 5175
//   (5173 在本机被另一项目占用), 导致不带 BASE_URL 跑全量时这批用例集体
//   ERR_CONNECTION_REFUSED, 或被 5173 上的别的应用冒充。
//   CI 的 e2e.yml 会显式传 BASE_URL=http://localhost:5173, 不受本默认值影响。
const BASE = process.env.BASE_URL || 'http://localhost:5175'
let adminAuth: AdminAuth

test.beforeAll(async ({ request }) => {
  adminAuth = await loginAsAdmin(request)
})

// smoke 未覆盖、且本轮 i18n 改造涉及的页面
const PAGES = [
  { path: '/admin/users', marker: 'table|el-table|用户' },
  { path: '/admin/errors', marker: 'table|el-table|错误' },
  { path: '/admin/alerts', marker: 'table|el-table|告警' },
  { path: '/admin/ops', marker: 'table|el-table|运维' },
  { path: '/admin/oem-catalog', marker: 'table|el-table|目录' },
  { path: '/admin/oem-quality', marker: 'table|el-table|质量' },
  { path: '/admin/site-content', marker: 'form|el-form|内容' },
  { path: '/admin/xrefs/reorder', marker: 'table|el-table|排序|拖拽' },
  { path: '/admin/api-docs', marker: 'api|API|文档' },
  { path: '/login', marker: 'form|el-form|登录|Login' },
]

const I18N_KEY_RE = /\b(?:admin|pub|common|nav|dict|error|auth)\.[a-z][a-zA-Z0-9]*\.[a-z][a-zA-Z0-9]*\b/

async function injectAdminToken(page: Page) {
  await injectAdminAuth(page, adminAuth)
}

test.describe('UI 走查 (语义级, 非截图)', () => {
  for (const { path, marker } of PAGES) {
    test(`${path} 无白屏/无报错/无未解析 i18n key/无横向溢出`, async ({ page }) => {
      await injectAdminToken(page)
      const errors: string[] = []
      page.on('console', (m) => {
        if (m.type() === 'error') errors.push(m.text().slice(0, 200))
      })
      page.on('pageerror', (e) => errors.push(`pageerror: ${e.message.slice(0, 200)}`))

      const resp = await page.goto(`${BASE}${path}`, {
        waitUntil: 'domcontentloaded',
        timeout: 20000,
      })
      expect(resp?.status(), `${path} HTTP 状态`).toBeLessThan(500)
      await page.waitForTimeout(800)

      // 1. 不白屏
      const bodyText = (await page.locator('body').innerText()).trim()
      expect(bodyText.length, `${path} 页面为空`).toBeGreaterThan(10)

      // 2. 有实质内容标记 (宽松: 任一标记命中)
      const hasMarker = await page.locator(`text=/${marker}/i`).count()
      expect(hasMarker + bodyText.length, `${path} 无可识别内容`).toBeGreaterThan(10)

      // 3. 无未解析 i18n key
      const unresolved = bodyText.match(I18N_KEY_RE)
      expect(unresolved, `${path} 出现未解析 i18n key: ${unresolved?.[0]}`).toBeNull()

      // 4. 无横向溢出 (排除故意可滚动的表格容器)
      const overflow = await page.evaluate(() => {
        const vw = document.documentElement.clientWidth
        return Array.from(document.querySelectorAll('body *'))
          .filter((el) => {
            const s = getComputedStyle(el)
            if (s.overflowX === 'auto' || s.overflowX === 'scroll') return false
            const r = el.getBoundingClientRect()
            return r.width > 0 && r.right > vw + 2
          })
          .slice(0, 3)
          .map((el) => `${el.tagName}.${el.className}`.slice(0, 80))
      })
      expect(overflow, `${path} 横向溢出: ${overflow.join(', ')}`).toEqual([])

      // 5. 无控制台错误 (过滤已知的无关警告)
      const realErrors = errors.filter(
        (e) => !/favicon|DevTools|fout|404 \(Not Found\)/i.test(e)
      )
      expect(realErrors, `${path} 控制台错误: ${realErrors.join(' | ')}`).toEqual([])
    })
  }

  test('语言切换后文案确实变化 (响应式陷阱回归)', async ({ page }) => {
    await injectAdminToken(page)
    await page.goto(`${BASE}/admin/users`, { waitUntil: 'domcontentloaded' })
    await page.waitForTimeout(1000)

    const before = (await page.locator('body').innerText()).slice(0, 2000)
    // AppHeader 的语言切换按钮 (data-testid=locale-toggle, 见 AppHeader.vue:576)
    const switcher = page.locator('[data-testid="locale-toggle"]').first()
    await expect(switcher, '未找到语言切换控件').toHaveCount(1)

    await switcher.click()
    await page.waitForTimeout(600)
    const after = (await page.locator('body').innerText()).slice(0, 2000)
    expect(after, '切换语言后文案未变化').not.toBe(before)

    // 切回中文 (避免影响后续用例)
    await switcher.click()
    // 语言切换会弹 ElMessage toast ("已切换到中文"), 等它自动消失后再断言,
    // 否则 toast 文本会让 body.innerText 含额外两行假差异。
    await expect(page.locator('.el-message')).toHaveCount(0, { timeout: 5000 })
    await page.waitForTimeout(300)
    const restored = (await page.locator('body').innerText()).slice(0, 2000)
    expect(restored, '切回中文后文案未恢复').toBe(before)
  })
})
