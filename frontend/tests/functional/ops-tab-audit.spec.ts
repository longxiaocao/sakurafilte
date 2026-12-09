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
import { test, expect, type Page } from '@playwright/test'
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
  page.on('console', (m) => {
    if (m.type() === 'error') consoleErrors.push(m.text().slice(0, 160))
  })
  page.on('pageerror', (e) => consoleErrors.push(`pageerror: ${e.message.slice(0, 160)}`))

  const resp = await page.goto(`${BASE}${url}`, { waitUntil: 'domcontentloaded', timeout: 25000 })
  if (resp && resp.status() >= 400) issues.push(`HTTP ${resp.status()}`)

  // lazy 面板挂载 + 内部请求都要时间, 3s 是实测稳定值 (与全路由审计一致)
  await page.waitForTimeout(3000)

  const text = (await page.locator('body').innerText()).trim()

  if (text.length < 30) issues.push(`正文过短 (${text.length} 字符) — 可能空白/未挂载`)

  const rawKeys = Array.from(new Set(text.match(RAW_KEY_RE) ?? []))
  if (rawKeys.length > 0) issues.push(`未解析 i18n key: ${rawKeys.slice(0, 4).join(', ')}`)

  const bad = text.match(BAD_TEXT_RE)
  if (bad) issues.push(`异常文案: ${bad[0]}`)

  // "未找到/加载失败" 类提示判定:
  //   ⚠️ 不能裸匹配 /404|Not Found/ — API 文档 tab 会正常列出状态码
  //      ("false: 返回 410 Gone 或 404 (用于彻底废弃旧 URL)"), 实测误报过。
  //   分两档:
  //     a) 明确失败文案 (加载失败/接口不存在/数据获取失败) — 一律判问题
  //     b) 裸 404/Not Found — 仅当整页很短 (<2000 字符) 时才判, 说明它不是文档正文而是错误页
  const explicitFail = /加载失败|数据获取失败|接口不存在|请求失败/i.test(text)
  const bareNotFound = /404|Not Found/i.test(text) && text.length < 2000 && !/暂无|无数据|No data/i.test(text)
  if (explicitFail || bareNotFound) {
    const hit = explicitFail ? '明确失败文案' : `短页面含 404 (正文仅 ${text.length} 字符)`
    issues.push(`出现"未找到/加载失败"类提示 (${hit})`)
  }

  const realErrors = consoleErrors.filter(
    (e) => !/favicon|ERR_ABORTED|net::ERR_FAILED.*meili|Download the Vue Devtools/i.test(e)
  )
  if (realErrors.length > 0) issues.push(`控制台错误 ${realErrors.length} 条: ${realErrors[0]}`)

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
