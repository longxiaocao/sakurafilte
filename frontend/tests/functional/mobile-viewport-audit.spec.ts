// 移动端 / 平板视口审计
//
// WHY: 此前所有走查都在 1440x900 桌面视口完成, CI 里只有一条
//   real-ui-theme-i18n-mobile 覆盖移动端, 且只验主题/i18n, 不验布局可用性。
//   移动端问题是典型的"桌面测不出来"类缺陷。
//
// 本用例在 2026-12-09 首次运行时抓到的真实缺陷:
//   平板 768px 下整页横向溢出 76px (documentElement.scrollWidth=844)。
//   根因: 头部固定项(logo 81 + 搜索框 240 + 两个工具按钮 140 + 用户菜单 191 + 间距)
//   合计需 844px; 而 nav 是 flex-1 min-w-0 被压到 w=0, 汉堡按钮又是 sm:hidden,
//   导致 640-843px 区间主导航既不可见也没有入口。已改为 lg 断点统一处理。
//
// 视口: 375x667 (手机下限) / 768x1024 (iPad 竖屏) / 1024x768 (笔记本下限)
//
// 判定口径:
//   1. 整页横向溢出 — 失败 (用户会左右拖动整页)
//   2. 元素越界 — 失败, 但排除"可滚/可裁剪祖先内"的元素 (宽表格横向滚动是设计允许)
//   3. 固定头部遮挡正文 — 失败
//   4. 触控目标 — 按 WCAG 2.5.8 AA (24x24 CSS px) 判失败; 24-32px 仅记录不判失败
//      (后台管理是密集桌面型 UI, 强推到 32 会引发大范围视觉改动, 收益不成立)
//   5. 导航可达性 — 失败 (宽度 <1024 时必须有汉堡按钮, 点击后抽屉内能看到导航项)
//   6. 未解析 i18n key / undefined / NaN — 失败
//
// ⚠️ 运行前置 (需要"有数据的活栈")
//   WHY 不进 e2e.yml: 需要后端 API + Postgres(含真实产品/字典数据) + admin 账号。
//   e2e.yml 只跑 tests/functional/smoke.spec.ts (空库友好), 塞进去会大面积假失败。
//   现由 .github/workflows/frontend-audit-regression.yml 在自托管 perf 栈上
//   nightly + frontend/** push 自动执行; 本地改动相关区域后仍可手动跑一次:
//     1) 起栈: 前端 dev server (默认 http://localhost:5175) + 后端 API
//     2) 前端根目录执行:
//          npx playwright test tests/functional/mobile-viewport-audit.spec.ts --project=chromium --reporter=line
//     3) 栈不在 5175 时用 BASE_URL 覆盖:
//          BASE_URL=https://localhost npx playwright test ... --project=chromium
//   失败即视为该区域回归, 不要靠"重跑一次看看"绕过。
//
// 设计约定: 每条失败信息必须自带"为什么这条结果不可信/可信"的依据,
//   宁可显式判失败也不要静默跳过 — 空页面导致的全绿是本项目踩过的坑。
import { test, expect, type Page } from '@playwright/test'
import { injectAdminAuth, loginAsAdmin, type AdminAuth } from '../e2e/helpers/auth'

const BASE = process.env.BASE_URL || 'http://localhost:5175'

const VIEWPORTS = [
  { name: 'phone-375', width: 375, height: 667 },
  { name: 'tablet-768', width: 768, height: 1024 },
  { name: 'laptop-1024', width: 1024, height: 768 }
]

/** 关键页面: 公开页 + 最高频后台页 (列表/表单/详情各取代表) */
const PAGES = [
  { path: '/', name: '首页' },
  { path: '/search', name: '搜索页' },
  { path: '/news', name: '新闻' },
  { path: '/admin/products', name: '产品列表' },
  { path: '/admin/users', name: '用户管理' },
  { path: '/admin/dict/machines', name: '字典-机型' },
  { path: '/admin/oem-catalog', name: 'OEM 对照' },
  { path: '/admin/etl', name: '数据导入' },
  { path: '/admin/site-content', name: '站点内容' },
  { path: '/admin/ops', name: '运维中心' }
]

let adminAuth: AdminAuth

test.beforeAll(async ({ request }) => {
  adminAuth = await loginAsAdmin(request)
})

interface Probe {
  scrollWidth: number
  clientWidth: number
  overflowEls: string[]
  headerCoversContent: boolean
  tinyTargets: string[]
  compactTargets: number
  rawKeys: string[]
  badText: string | null
}

async function probe(page: Page): Promise<Probe> {
  return page.evaluate(() => {
    const de = document.documentElement
    const vw = de.clientWidth

    // 祖先是否可滚/可裁剪: 这类容器内的越界元素不会撑开整页, 属设计允许 (宽表格横向滚动)
    const hasClippingAncestor = (el: Element): boolean => {
      let p = el.parentElement
      while (p && p !== document.body) {
        const s = getComputedStyle(p)
        if (['auto', 'scroll', 'hidden'].includes(s.overflowX)) return true
        p = p.parentElement
      }
      return false
    }

    const overflowEls = Array.from(document.querySelectorAll('body *'))
      .filter((el) => {
        const s = getComputedStyle(el as HTMLElement)
        if (s.display === 'none' || s.visibility === 'hidden') return false
        if (s.position === 'fixed' || s.position === 'absolute') return false
        const r = (el as HTMLElement).getBoundingClientRect()
        if (r.width === 0) return false
        // 只报明显越界 (>8px), 避免阴影/圆角造成的 1-2px 误差
        if (r.right <= vw + 8) return false
        return !hasClippingAncestor(el)
      })
      .slice(0, 3)
      .map((el) => `${el.tagName}.${String(el.className).slice(0, 40)}`)

    // 固定头部遮挡: 头部底边压到首个主内容块顶边 20px 以上
    let headerCoversContent = false
    const header = document.querySelector('header, .el-header, [class*="header"]')
    const main = document.querySelector('main, .main, [class*="container"]')
    if (header && main) {
      const hs = getComputedStyle(header as HTMLElement)
      if (hs.position === 'fixed' || hs.position === 'sticky') {
        const hb = (header as HTMLElement).getBoundingClientRect().bottom
        const mt = (main as HTMLElement).getBoundingClientRect().top
        headerCoversContent = hb > mt + 20
      }
    }

    // 触控目标: <24 判失败 (WCAG 2.5.8 AA), 24-32 仅统计
    const clickables = Array.from(document.querySelectorAll('button, a[href], [role="button"]'))
      .filter((el) => {
        const s = getComputedStyle(el as HTMLElement)
        if (s.display === 'none' || s.visibility === 'hidden') return false
        const r = (el as HTMLElement).getBoundingClientRect()
        return r.width > 0 && r.height > 0
      })
      .map((el) => (el as HTMLElement).getBoundingClientRect())

    const tiny = clickables.filter((r) => r.height < 24 || r.width < 24)
    const compact = clickables.filter(
      (r) => (r.height < 32 || r.width < 32) && !(r.height < 24 || r.width < 24)
    )

    const tinyTargets = Array.from(document.querySelectorAll('button, a[href], [role="button"]'))
      .filter((el) => {
        const s = getComputedStyle(el as HTMLElement)
        if (s.display === 'none' || s.visibility === 'hidden') return false
        const r = (el as HTMLElement).getBoundingClientRect()
        if (r.width === 0 || r.height === 0) return false
        return r.height < 24 || r.width < 24
      })
      .slice(0, 3)
      .map((el) => {
        const r = (el as HTMLElement).getBoundingClientRect()
        return `<${el.tagName.toLowerCase()}> ${(el.textContent || '').trim().slice(0, 16)} (${Math.round(r.width)}x${Math.round(r.height)})`
      })

    const text = (document.body.innerText || '').trim()
    const rawKeys = Array.from(
      new Set(text.match(/\b(?:nav|admin|common|dict|search|error|product|etl)\.[a-zA-Z0-9_]+(?:\.[a-zA-Z0-9_]+)+\b/g) ?? [])
    ).slice(0, 3)
    const bad = text.match(/\b(?:undefined|NaN|\[object Object\])\b/)

    return {
      scrollWidth: de.scrollWidth,
      clientWidth: vw,
      overflowEls,
      headerCoversContent,
      tinyTargets,
      compactTargets: compact.length,
      rawKeys,
      badText: bad ? bad[0] : null
    }
  })
}

test.describe('移动端视口审计', () => {
  for (const vp of VIEWPORTS) {
    test(`${vp.name} (${vp.width}x${vp.height}) 布局可用`, async ({ page }) => {
      test.setTimeout(300000)
      await page.setViewportSize({ width: vp.width, height: vp.height })
      await injectAdminAuth(page, adminAuth)

      const issues: string[] = []

      for (const p of PAGES) {
        await page.goto(`${BASE}${p.path}`, { waitUntil: 'domcontentloaded', timeout: 25000 })
        await page.waitForTimeout(1800)

        const r = await probe(page)
        const tag = `[${vp.name}] ${p.path}`

        if (r.scrollWidth > r.clientWidth + 8) {
          issues.push(`${tag}: 整页横向溢出 scrollWidth=${r.scrollWidth} > ${r.clientWidth}`)
        }
        if (r.overflowEls.length > 0) {
          issues.push(`${tag}: 元素越界 ${r.overflowEls.join(' | ')}`)
        }
        if (r.headerCoversContent) {
          issues.push(`${tag}: 固定头部遮挡正文`)
        }
        if (r.tinyTargets.length > 0) {
          issues.push(`${tag}: 触控目标 <24px ${r.tinyTargets.join(' | ')}`)
        }
        if (r.rawKeys.length > 0) {
          issues.push(`${tag}: 未解析 i18n key ${r.rawKeys.join(', ')}`)
        }
        if (r.badText) {
          issues.push(`${tag}: 异常文案 ${r.badText}`)
        }
        if (r.compactTargets > 0) {
          console.log(`  · ${tag} 有 ${r.compactTargets} 个 24-32px 紧凑按钮 (符合 WCAG AA, 记录不判失败)`)
        }
      }

      // 导航可达性: 宽度 <1024 (lg) 时必须有汉堡按钮且抽屉内能看到导航项
      const needHamburger = vp.width < 1024
      const hamburger = page.getByRole('button', { name: /打开导航菜单|Open navigation/i })
      if (needHamburger) {
        if (!(await hamburger.isVisible().catch(() => false))) {
          issues.push(`[${vp.name}] ${vp.width}px 下无汉堡按钮入口 — 导航不可达`)
        } else {
          await hamburger.click()
          await page.waitForTimeout(900)
          const navCount = await page.locator('.el-drawer:visible [data-testid^="nav-mobile-"], .el-drawer:visible nav button').count()
          if (navCount < 5) {
            issues.push(`[${vp.name}] 抽屉内导航项仅 ${navCount} 个 (预期 >=5)`)
          }
          await page.keyboard.press('Escape')
          await page.waitForTimeout(500)
        }
      }

      if (issues.length > 0) {
        console.log(`\n===== ${vp.name} 视口问题 (${issues.length}) =====\n${issues.map((x) => '  ' + x).join('\n')}\n`)
      }
      expect(issues, `${vp.name}: ${issues.length} 项布局问题`).toEqual([])
    })
  }
})
