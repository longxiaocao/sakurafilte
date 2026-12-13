// 运维中心 tab 内容审计
//
// WHY 需要这个用例:
//   /admin/ops 用 el-tab-pane 且每个 pane 都是 lazy — 页面初次加载只渲染 activeTab (perf)。
//   全路由审计只 goto 一次 /admin/ops, 因此 storage/orphans/backup/errors/api 五个面板
//   从未真正 mount 过, 其中的渲染异常、i18n key 泄漏、接口失败都不会被发现。
//   本用例借 ?tab=<name> 深链逐个激活并检查 (AdminOpsView 支持该 query)。
//
// 检查项与全路由审计一致: 未解析 i18n key / undefined / NaN / [object Object] /
//   Invalid Date / 控制台错误 / 面板空白 / 非预期 404 提示。
//
// ⚠️ 运行前置 (需要"有数据的活栈")
//   WHY 不进 e2e.yml: 需要后端 API + Postgres(含真实产品/字典数据) + admin 账号。
//   e2e.yml 只跑 tests/functional/smoke.spec.ts (空库友好), 塞进去会大面积假失败。
//   现由 .github/workflows/frontend-audit-regression.yml 在自托管 perf 栈上
//   nightly + frontend/** push 自动执行; 本地改动相关区域后仍可手动跑一次:
//     1) 起栈: 前端 dev server (默认 http://localhost:5175) + 后端 API
//     2) 前端根目录执行:
//          npx playwright test tests/functional/ops-tab-audit.spec.ts --project=chromium --reporter=line
//     3) 栈不在 5175 时用 BASE_URL 覆盖:
//          BASE_URL=https://localhost npx playwright test ... --project=chromium
//   失败即视为该区域回归, 不要靠"重跑一次看看"绕过。
//
// 设计约定: 每条失败信息必须自带"为什么这条结果不可信/可信"的依据,
//   宁可显式判失败也不要静默跳过 — 空页面导致的全绿是本项目踩过的坑。
import { test, expect, type ConsoleMessage, type Page, type Response } from '@playwright/test'
import { injectAdminAuth, loginAsAdmin, type AdminAuth } from '../e2e/helpers/auth'

const BASE = process.env.BASE_URL || 'http://localhost:5175'

const TABS = [
  { name: 'perf', label: '性能' },
  { name: 'errors', label: '错误' },
  { name: 'api', label: 'API 文档' },
  { name: 'storage', label: '存储配置' },
  { name: 'orphans', label: '孤立机型' },
  { name: 'backup', label: '数据备份' }
]

/** 未解析的 i18n key 形如 nav.opsview.tab.perf / admin.backupview.xxx.yyy */
const RAW_KEY_RE = /\b(?:nav|admin|common|dict|search|error|product|etl)\.[a-zA-Z0-9_]+(?:\.[a-zA-Z0-9_]+)+\b/g

/** 渲染异常文案 */
const BAD_TEXT_RE = /\b(?:undefined|NaN|\[object Object\]|Invalid Date|null)\b/

let adminAuth: AdminAuth

test.beforeAll(async ({ request }) => {
  adminAuth = await loginAsAdmin(request)
})

async function checkPage(page: Page, url: string): Promise<{ issues: string[]; text: string }> {
  const issues: string[] = []
  const consoleErrors: string[] = []
  // 🔧 fix(2026-12-10): 记录 API 层的 4xx/5xx。
  //   WHY: tab=perf 曾偶发报"短页面含 404", 但事后单跑完全正常 —— 只靠页面正文无法判断
  //   是哪个请求失败 (页面文案可能被截断/替换)。这里直接抓响应, 失败时能指名道姓。
  const badResponses: string[] = []
  // ⚠️ 同一个 page 要连续跑 6 个 tab, 监听器必须在本函数退出时摘掉,
  //    否则每轮都叠加一次, 第 6 个 tab 时同一响应会被记录 6 遍, 报错信息被噪声淹没。
  const onConsole = (m: ConsoleMessage) => {
    if (m.type() === 'error') consoleErrors.push(m.text().slice(0, 160))
  }
  const onPageError = (e: Error) => consoleErrors.push(`pageerror: ${e.message.slice(0, 160)}`)
  const onResponse = (r: Response) => {
    const u = r.url()
    if (!u.includes('/api/')) return
    if (r.status() >= 400) badResponses.push(`${r.status()} ${u.replace(BASE, '')}`)
  }
  page.on('console', onConsole)
  page.on('pageerror', onPageError)
  page.on('response', onResponse)

  try {
    return await auditPage(page, url, issues, consoleErrors, badResponses)
  } finally {
    page.off('console', onConsole)
    page.off('pageerror', onPageError)
    page.off('response', onResponse)
  }
}

async function auditPage(
  page: Page,
  url: string,
  issues: string[],
  consoleErrors: string[],
  badResponses: string[]
): Promise<{ issues: string[]; text: string }> {

  const resp = await page.goto(`${BASE}${url}`, { waitUntil: 'domcontentloaded', timeout: 25000 })
  if (resp && resp.status() >= 400) issues.push(`HTTP ${resp.status()}`)

  // lazy 面板挂载 + 内部请求都要时间, 3s 是实测稳定值 (与全路由审计一致)
  await page.waitForTimeout(3000)

  const text = (await page.locator('body').innerText()).trim()

  // 🔧 fix(2026-12-10): 把"瞬时通知"从"页面内容"里剥离, 再判 404/失败文案。
  //   WHY: 实测全量并发跑时 tab=perf 偶发被判"短页面含 404", 单跑 3/3 全绿。
  //   原因不是页面坏了, 而是并发下某个 API 短暂返回 4xx, axios 拦截器弹出 ElMessage toast,
  //   toast 文本被 body.innerText 收进正文, 于是裸 404 判定命中 —— 是审计口径误报, 不是应用缺陷。
  //   瞬时提示已由下面的 "API 返回 4xx/5xx" 一项准确记录, 不该再让页面级文案判定重复计一次。
  const toastTexts = (await page.locator('.el-message, .el-notification').allInnerTexts())
    .map((s) => s.trim())
    .filter(Boolean)
  let contentText = text
  for (const toast of toastTexts) contentText = contentText.split(toast).join('')

  if (text.length < 30) issues.push(`正文过短 (${text.length} 字符) — 可能空白/未挂载`)

  const rawKeys = Array.from(new Set(text.match(RAW_KEY_RE) ?? []))
  if (rawKeys.length > 0) issues.push(`未解析 i18n key: ${rawKeys.slice(0, 4).join(', ')}`)

  const bad = text.match(BAD_TEXT_RE)
  if (bad) issues.push(`异常文案: ${bad[0]}`)

  // "未找到/加载失败" 类提示判定:
  //   ⚠️ 不能裸匹配 /404|Not Found/ — API 文档 tab 会正常列出状态码
  //      ("false: 返回 410 Gone 或 404 (用于彻底废弃旧 URL)"), 实测误报过。
  //   分两档 (均基于剥离了瞬时 toast 的 contentText):
  //     a) 明确失败文案 (加载失败/接口不存在/数据获取失败) — 一律判问题
  //     b) 裸 404/Not Found — 仅当整页很短 (<2000 字符) 时才判, 说明它不是文档正文而是错误页
  const explicitFail = /加载失败|数据获取失败|接口不存在|请求失败/i.test(contentText)
  const bareNotFound = /404|Not Found/i.test(contentText) && contentText.length < 2000 && !/暂无|无数据|No data/i.test(contentText)
  if (explicitFail || bareNotFound) {
    // 🔧 fix(2026-12-10): 把命中的原文一并带出来。
    //   WHY: 上一版只报"短页面含 404 (正文 469 字符)", 无法判断是哪个区块出错 —
    //   实测该 tab 单独跑正常、全量并发跑偶发命中, 没有原文根本无法定位是哪个请求 404。
    const hitLines = contentText
      .split('\n')
      .map((l) => l.trim())
      .filter((l) => l && (/加载失败|数据获取失败|接口不存在|请求失败/i.test(l) || /404|Not Found/i.test(l)))
      .slice(0, 4)
    const hit = explicitFail ? '明确失败文案' : `短页面含 404 (正文仅 ${contentText.length} 字符)`
    issues.push(
      `出现"未找到/加载失败"类提示 (${hit})`
        + (hitLines.length ? `\n      命中行: ${hitLines.map((l) => `「${l}」`).join(' ')}` : '')
    )
  }

  const realErrors = consoleErrors.filter(
    (e) => !/favicon|ERR_ABORTED|net::ERR_FAILED.*meili|Download the Vue Devtools/i.test(e)
  )
  if (realErrors.length > 0) issues.push(`控制台错误 ${realErrors.length} 条: ${realErrors[0]}`)
  if (badResponses.length > 0) issues.push(`API 返回 4xx/5xx: ${badResponses.slice(0, 4).join(' | ')}`)

  return { issues, text }
}

test.describe('运维中心 tab 审计', () => {
  test('六个 lazy tab 均能正常挂载', async ({ page }) => {
    test.setTimeout(180000)
    await injectAdminAuth(page, adminAuth)

    const all: string[] = []

    for (const tab of TABS) {
      const { issues, text } = await checkPage(page, `/admin/ops?tab=${tab.name}`)
      if (issues.length > 0) {
        all.push(...issues.map((x) => `[tab=${tab.name}] ${x}`))
      } else {
        console.log(`  ✓ tab=${tab.name} (${tab.label}) 正常, 正文 ${text.length} 字符`)
      }
    }

    if (all.length > 0) {
      console.log(`\n===== 运维 tab 问题 (${all.length}) =====\n${all.map((x) => '  ' + x).join('\n')}\n`)
    }
    expect(all, `${all.length} 项 tab 问题`).toEqual([])
  })
})
