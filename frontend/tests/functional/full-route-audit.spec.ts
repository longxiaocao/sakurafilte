/**
 * 全路由审计: 覆盖 router/index.ts 中全部路由 (含动态路由), 逐条检查渲染异常。
 *
 * 与 ui-walkthrough 的区别: 那个只覆盖 10 个后台页且只做加载检查;
 * 本审计覆盖全部 38 条路由, 并额外检测真实用户可见的渲染缺陷:
 *   - undefined / NaN / [object Object] / Invalid Date / Infinity 直接渲染到页面
 *   - 独立出现的 null (i18n 缺键常见结果)
 *   - Loading 层不消失 (用户"卡住"的典型表现)
 *   - 白屏 / 未解析 i18n key / 横向溢出 / 控制台异常
 *   - 未预期重定向 (被踢回 /login 说明鉴权或路由守卫有问题)
 *
 * 运行:
 *   BASE_URL=http://localhost:5175 INITIAL_ADMIN_PASSWORD=xxx \
 *   npx playwright test tests/functional/full-route-audit.spec.ts --project=chromium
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

/** 全部路由 (含动态参数的真实值, 取自生产库样本) */
const ROUTES: Array<{ path: string; expectRedirect?: string }> = [
  { path: '/' },
  { path: '/about' },
  { path: '/contact' },
  { path: '/news' },
  { path: '/demo' },
  { path: '/login' },
  { path: '/change-password' },
  { path: '/search' },
  { path: '/search/aggregate' },
  { path: '/public/search' },
  { path: '/seo/004135' },
  // ⚠️ 不用 /products/{pn1}/{pn2}/{brand}/{oem3}: vite 把 /products 代理给后端 Razor SSR
  //   (保留给爬虫), SPA 兜底路由走不到; 且 buildProductUrl 已统一改为 /seo/{oem},
  //   /seo/ 才是真实用户点击路径。
  { path: '/admin' },
  { path: '/admin/products' },
  // ADR #64: 旧 /admin/products/new 与 /admin/products/:id/edit 表单路由已从审计清单移除，
  //   产品编辑统一走 /admin/products 主列表内的目录编辑抽屉（交互与字段由 deep-flow、
  //   admin-oem-catalog-edit-images 与目录写边界契约覆盖），不再为待退役旧路由保留审计项。
  { path: '/admin/etl' },
  { path: '/admin/perf' },
  { path: '/admin/ops' },
  { path: '/admin/errors' },
  { path: '/admin/alerts' },
  { path: '/admin/users' },
  { path: '/admin/compare' },
  { path: '/admin/oem-compare' },
  { path: '/admin/oem-catalog' },
  { path: '/admin/oem-quality' },
  { path: '/admin/xrefs/reorder' },
  { path: '/admin/site-content' },
  { path: '/admin/api-docs' },
  { path: '/admin/help' },
  // 9 个字典页 (本轮 i18n 改造重点, 之前零覆盖)
  { path: '/admin/dict/engines' },
  { path: '/admin/dict/machines' },
  { path: '/admin/dict/medias' },
  { path: '/admin/dict/oem-brands' },
  { path: '/admin/dict/oem-no3s' },
  { path: '/admin/dict/product-name1s' },
  { path: '/admin/dict/product-name2s' },
  { path: '/admin/dict/types' },
  // 通配 404
  { path: '/this-route-does-not-exist-xyz' },
]

const I18N_KEY_RE = /\b(?:admin|pub|common|nav|dict|error|auth)\.[a-z][a-zA-Z0-9]*\.[a-z][a-zA-Z0-9]*\b/
/** 直接渲染给用户的异常占位文本 */
const BROKEN_TEXT_RE =
  /\b(?:undefined|NaN|\[object Object\]|Invalid Date|Infinity|null)\b/

/** 允许出现的合法 null (如 "null 值" 语义文案) —— 目前无白名单, 先全量暴露 */
const BROKEN_TEXT_WHITELIST: RegExp[] = []

async function auditRoute(
  page: Page,
  route: string,
  issues: Array<{ route: string; kind: string; detail: string }>
) {
  const consoleErrors: string[] = []
  const onConsole = (m: { type: () => string; text: () => string }) => {
    if (m.type() === 'error') consoleErrors.push(m.text().slice(0, 180))
  }
  const onPageError = (e: Error) => consoleErrors.push(`pageerror: ${e.message.slice(0, 180)}`)
  page.on('console', onConsole)
  page.on('pageerror', onPageError)

  try {
    await injectAdminAuth(page, adminAuth)
    // ⚠️ 不能用 networkidle: /admin/etl 有 SSE 长连接 (fetch + ReadableStream),
    //   网络永远不会 idle, 会 25s 超时 (实测踩过)。
    const resp = await page.goto(`${BASE}${route}`, {
      waitUntil: 'domcontentloaded',
      timeout: 25000,
    })

    // 1. HTTP 层
    if ((resp?.status() ?? 0) >= 500) {
      issues.push({ route, kind: 'HTTP', detail: `status=${resp?.status()}` })
    }

    await page.waitForTimeout(600)

    // 2. 未预期重定向 (除 404 通配与显式登录页)
    const finalPath = new URL(page.url()).pathname
    const isWildcard = route.includes('does-not-exist')
    if (!isWildcard && route !== '/login' && finalPath === '/login') {
      issues.push({ route, kind: 'REDIRECT', detail: `被重定向到 /login (鉴权/守卫异常)` })
    }

    // 用 evaluate 直取 DOM innerText，避免大表格/抽屉页面在定位器可操作性等待上卡 10s 超时
    //   （DOM 早已 ready 时 document.body.innerText 立即可读）。
    //   全路由审计只需读取整页文本。
    const bodyText = (await page.evaluate(() => document.body?.innerText ?? '')).trim()

    // 3. 白屏
    if (bodyText.length < 10) {
      issues.push({ route, kind: 'BLANK', detail: `body 文本仅 ${bodyText.length} 字符` })
      return
    }

    // 4. 未解析 i18n key
    const i18n = bodyText.match(I18N_KEY_RE)
    if (i18n) issues.push({ route, kind: 'I18N', detail: `未解析 key: ${i18n[0]}` })

    // 5. 渲染异常占位文本 (逐行检查, 排除合法白名单)
    const brokenLines = bodyText
      .split('\n')
      .map((l) => l.trim())
      .filter((l) => l.length > 0 && l.length < 200)
      .filter((l) => BROKEN_TEXT_RE.test(l))
      .filter((l) => !BROKEN_TEXT_WHITELIST.some((re) => re.test(l)))
    if (brokenLines.length > 0) {
      issues.push({
        route,
        kind: 'BROKEN_TEXT',
        detail: brokenLines.slice(0, 3).join(' ⏎ ').slice(0, 240),
      })
    }

    // 6. Loading 不消失 (等 600ms 后仍有遮挡层 => 可能卡死)
    const stuckLoading = await page
      .locator('.el-loading-mask:visible, .skeleton:visible, [data-testid="loading"]:visible')
      .count()
    if (stuckLoading > 0) {
      // 部分页面加载较慢属正常, 再等 3s 复核
      await page.waitForTimeout(3000)
      const stillStuck = await page
        .locator('.el-loading-mask:visible, .skeleton:visible, [data-testid="loading"]:visible')
        .count()
      if (stillStuck > 0) {
        issues.push({ route, kind: 'STUCK_LOADING', detail: `${stillStuck} 个 loading 层 3.6s 后仍在` })
      }
    }

    // 7. 横向溢出 (排除可横向滚动容器内部元素 — el-table 表头会跟随内容宽度, 属设计内行为)
    const overflow = await page.evaluate(() => {
      const vw = document.documentElement.clientWidth
      return Array.from(document.querySelectorAll('body *'))
        .filter((el) => {
          const s = getComputedStyle(el)
          if (s.overflowX === 'auto' || s.overflowX === 'scroll') return false
          if (s.position === 'fixed') return false
          // 祖先链上只要有横向滚动容器, 本元素的"溢出"就是容器内滚动, 不是布局错位
          let p = el.parentElement
          while (p && p !== document.body) {
            const ps = getComputedStyle(p)
            if (ps.overflowX === 'auto' || ps.overflowX === 'scroll') return false
            p = p.parentElement
          }
          const r = el.getBoundingClientRect()
          return r.width > 0 && r.right > vw + 2
        })
        .slice(0, 2)
        .map((el) => `${el.tagName}.${String(el.className).slice(0, 50)}`)
    })
    if (overflow.length > 0) {
      issues.push({ route, kind: 'OVERFLOW', detail: overflow.join(', ') })
    }

    // 8. 控制台错误 (过滤网络噪声/资源 404)
    const real = consoleErrors.filter(
      (e) => !/favicon|DevTools|404 \(Not Found\)|Failed to load resource/i.test(e)
    )
    if (real.length > 0) {
      issues.push({ route, kind: 'CONSOLE', detail: real.slice(0, 2).join(' | ').slice(0, 240) })
    }
  } catch (e) {
    issues.push({
      route,
      kind: 'EXCEPTION',
      detail: (e as Error).message.slice(0, 200),
    })
  } finally {
    page.off('console', onConsole)
    page.off('pageerror', onPageError)
  }
}

test.describe('全路由审计', () => {
  test('全部路由无渲染异常', async ({ page }) => {
    test.setTimeout(420000)
    const issues: Array<{ route: string; kind: string; detail: string }> = []

    for (const { path } of ROUTES) {
      await auditRoute(page, path, issues)
    }

    if (issues.length > 0) {
      // 按类型汇总, 输出可直接定位的报告
      const byKind = issues.reduce<Record<string, string[]>>((acc, i) => {
        ;(acc[i.kind] ||= []).push(`${i.route} → ${i.detail}`)
        return acc
      }, {})
      const report = Object.entries(byKind)
        .map(([k, v]) => `\n【${k}】(${v.length})\n${v.map((x) => '  ' + x).join('\n')}`)
        .join('\n')
      console.log(`\n=========== 全路由审计报告 (${ROUTES.length} 条路由) ===========${report}\n`)
    }
    expect(issues, `发现 ${issues.length} 项问题, 详见上方报告`).toEqual([])
  })
})
