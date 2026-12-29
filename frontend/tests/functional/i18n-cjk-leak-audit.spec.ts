// en-US 模式中文残留审计
//
// WHY: 既有 i18n 测试只校验"没有未解析的 i18n key" (如 admin.xxx.yyy 原样输出),
//   但**硬编码中文字符串**不产生 key 泄漏 — 英文用户看到的是中文句子, 测试照样绿。
//   这类问题集中在 .ts 而非 .vue 模板:
//     router/index.ts (路由 meta.title → 浏览器标签页标题)
//     data/field-help.ts (后台表单字段帮助, 84 条)
//     utils/http.ts (错误提示兜底, 49 条)
//     composables/useCompareStore.ts 等 (ElMessage 文案)
//     main.ts (Element Plus 无障碍 aria-label)
//   本用例切到 en-US 后逐路由扫正文与标题, 把中文残留暴露出来。
//
// 判定: 正文/标题出现 CJK 字符即记录。产品数据本身可能含中文 (真实品牌名),
//   因此对动态数据区不做豁免 — 若命中, 人工确认是数据还是文案, 再决定修哪边。
//
// ⚠️ 运行前置 (需要"有数据的活栈")
//   WHY 不进 e2e.yml: 需要后端 API + Postgres(含真实产品/字典数据) + admin 账号。
//   e2e.yml 只跑 tests/functional/smoke.spec.ts (空库友好), 塞进去会大面积假失败。
//   现由 .github/workflows/frontend-audit-regression.yml 在自托管 perf 栈上
//   nightly + frontend/** push 自动执行; 本地改动相关区域后仍可手动跑一次:
//     1) 起栈: 前端 dev server (默认 http://localhost:5175) + 后端 API
//     2) 前端根目录执行:
//          npx playwright test tests/functional/i18n-cjk-leak-audit.spec.ts --project=chromium --reporter=line
//     3) 栈不在 5175 时用 BASE_URL 覆盖:
//          BASE_URL=https://localhost npx playwright test ... --project=chromium
//   失败即视为该区域回归, 不要靠"重跑一次看看"绕过。
//
// 设计约定: 每条失败信息必须自带"为什么这条结果不可信/可信"的依据,
//   宁可显式判失败也不要静默跳过 — 空页面导致的全绿是本项目踩过的坑。
import { test, expect, type Page } from '@playwright/test'
import { injectAdminAuth, loginAsAdmin, type AdminAuth } from '../e2e/helpers/auth'

const BASE = process.env.BASE_URL || 'http://localhost:5175'

/** 与全路由审计对齐的页面集 (后台为主, 公开页少量代表) */
const PAGES = [
  '/',
  '/about',
  '/news',
  '/contact',
  '/login',
  '/admin/products',
  // ADR #64: 产品编辑已收敛到主列表内的目录编辑抽屉，旧 /admin/products/new 路由不再纳入审计
  '/admin/users',
  '/admin/etl',
  '/admin/ops',
  '/admin/help',
  '/admin/compare',
  '/admin/alerts',
  '/admin/site-content',
  '/admin/oem-catalog',
  '/admin/oem-quality',
  '/admin/xrefs/reorder',
  '/admin/dict/engines',
  '/admin/dict/types',
  '/admin/dict/oem-brands',
  '/admin/dict/product-name1s',
  '/admin/dict/product-name2s',
  '/admin/dict/machines',
  '/admin/dict/oem-no3s',
  '/admin/dict/medias'
]

const CJK = /[\u4e00-\u9fa5]/

let adminAuth: AdminAuth

test.beforeAll(async ({ request }) => {
  adminAuth = await loginAsAdmin(request)
})

/** 切到 en-US: locale 存在 localStorage 'sakura_locale' */
async function injectEnglish(page: Page, auth: AdminAuth) {
  await page.addInitScript((a) => {
    localStorage.setItem('sakura_locale', 'en-US')
    localStorage.setItem('sakura_admin_auth', JSON.stringify(a))
  }, auth)
}

/** 提取含中文的文本片段 (按行切, 便于定位) */
function cjkLines(text: string): string[] {
  return text
    .split('\n')
    .map((l) => l.trim())
    .filter((l) => l.length > 0 && CJK.test(l))
    .slice(0, 6)
}

test.describe('en-US 中文残留审计', () => {
  test('英文模式下不应出现中文文案', async ({ page }) => {
    test.setTimeout(300000)
    await injectEnglish(page, adminAuth)

    const issues: string[] = []

    for (const path of PAGES) {
      await page.goto(`${BASE}${path}`, { waitUntil: 'domcontentloaded', timeout: 25000 })
      await page.waitForTimeout(2200)

      const title = await page.title()
      const body = (await page.locator('body').innerText()).trim()

      // ⚠️ 渲染有效性守卫 (血泪教训):
      //   曾经有一次 en-US.ts 被改坏导致 Vite 500, 整个应用没挂载, 正文为空 —
      //   此时"扫不到中文"会假通过。所以必须先证明页面真的渲染了。
      //   判定用 #app 子节点数 + 正文长度双低门槛: /about 这类信息页渲染正常也只有 ~160 字符,
      //   不能用 200 这种大阈值, 否则误报。真正的失败签名是 app 子节点为 0 且正文为空。
      const appNodes = await page.evaluate(() => (document.getElementById('app')?.childElementCount ?? 0))
      if (appNodes === 0 || body.length < 50) {
        issues.push(`${path}: 页面未正常渲染 (正文 ${body.length} 字符, #app 子节点 ${appNodes}) — 本条结果不可信`)
        continue
      }

      // html lang 必须跟随语言 (a11y/SEO); 之前编译失败时它也停在 zh-CN
      const lang = await page.evaluate(() => document.documentElement.lang)
      if (!lang.toLowerCase().startsWith('en')) {
        issues.push(`${path}: html lang="${lang}" 未跟随 en-US`)
      }

      if (CJK.test(title)) {
        issues.push(`${path}: 标签页标题含中文 "${title.slice(0, 50)}"`)
      }
      const lines = cjkLines(body)
      if (lines.length > 0) {
        issues.push(`${path}: 正文含中文 ${lines.length}+ 行 → "${lines.slice(0, 3).join(' / ').slice(0, 160)}"`)
      }

      // Element Plus 无障碍 aria-label 也可能硬编码中文 (main.ts 里的 el-config-provider)
      const ariaCn = await page.evaluate(() =>
        Array.from(document.querySelectorAll('[aria-label]'))
          .map((e) => e.getAttribute('aria-label') || '')
          .filter((v) => /[\u4e00-\u9fa5]/.test(v))
          .slice(0, 3)
      )
      if (ariaCn.length > 0) {
        issues.push(`${path}: aria-label 含中文 "${ariaCn.join(' | ').slice(0, 120)}"`)
      }
    }

    if (issues.length > 0) {
      console.log(`\n===== en-US 中文残留 (${issues.length}) =====\n${issues.map((x) => '  ' + x).join('\n')}\n`)
    }
    expect(issues, `${issues.length} 项中文残留`).toEqual([])
  })
})
