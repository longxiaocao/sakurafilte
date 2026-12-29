/**
 * 交互深度审计: 验证真实操作链路, 而非"页面能打开"。
 *
 * 覆盖用户实际会踩的坑:
 *   A. 表格搜索/分页/排序 是否有响应 (点了没反应 = 卡住)
 *   B. 表单空提交 是否给出可读校验 (静默失败 = 逻辑错误)
 *   C. 弹窗 ESC 关闭后 遮罩是否残留 (残留 = 页面卡死, 点哪都没用)
 *   D. 浏览器后退 是否正常恢复列表 (白屏 = 路由逻辑错误)
 *   E. 文案泄漏: i18n key / 未替换占位符 / undefined / NaN / [object Object]
 *   F. loading 是否必然消失 (永久 loading = 卡住)
 *
 * ⚠️ 页面结构差异 (走查中实测):
 *   - el-table 页: /admin/products /admin/oem-catalog /admin/errors /admin/alerts /admin/oem-quality
 *   - 自定义 div 表格: /admin/users (.user-row)
 *   - DictManagerLayout 字典页: 8 个 /admin/dict/* (空状态用 .dict-empty, 不走 el-table 的 empty-text)
 *   因此数据容器必须多形态探测, 不能假设只有 el-table。
 *
 * 安全约束: 绝不点"删除"类按钮; 表单只做空提交触发校验, 不产生真实记录。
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

/** 数据行选择器 (覆盖 el-table / 自定义 div 表格) */
const ROW_SELECTORS = ['.el-table__body tr', '.user-row', '.dict-row']

async function countRows(page: Page): Promise<number> {
  for (const sel of ROW_SELECTORS) {
    const n = await page.locator(sel).count()
    if (n > 0) return n
  }
  return 0
}

/** 等待 loading 消失, 返回是否卡住 */
async function waitLoadingGone(page: Page, maxMs = 8000): Promise<boolean> {
  const mask = page.locator('.el-loading-mask:visible')
  const start = Date.now()
  while (Date.now() - start < maxMs) {
    if ((await mask.count()) === 0) return true
    await page.waitForTimeout(250)
  }
  return false
}

/** 是否显示了"没有数据"类提示 (多语言 + 字典页 + 搜索页 + 错误日志页文案) */
async function hasEmptyHint(page: Page): Promise<boolean> {
  const t = await page.locator('body').innerText()
  // ⚠️ 用宽泛的 "暂无" 而非 "暂无数据": 各页空状态措辞不同
  //   (如 /admin/errors 用 "暂无错误日志", 只匹配 "暂无数据" 会误判为无提示)
  return /暂无|无数据|没有数据|未找到|没有找到|无匹配|No data|No results|empty/i.test(t)
}

/**
 * 定位"页面内"搜索框。
 *
 * ⚠️ 必须排除 AppHeader 的全局搜索框 (placeholder "搜索产品 / OEM / 机型"):
 *   它回车后会跳转到 /search 页面, 会让"表格行数变 0"看起来像搜索生效,
 *   实际是整页被替换, 导致误判 (2026-12-09 走查实测踩过)。
 *   很多后台页 (如 /admin/users) 本身并没有页面内搜索框, 此时应跳过而非报错。
 */
async function findInPageSearch(page: Page) {
  const candidates = page.locator(
    '[data-testid*="search"], input[data-testid*="search"], ' +
      'input[placeholder*="搜索"], input[placeholder*="Search" i], ' +
      'input[placeholder*="筛选"], input[placeholder*="Search"]'
  )
  const n = await candidates.count()
  for (let i = 0; i < n; i++) {
    const el = candidates.nth(i)
    if (!(await el.isVisible())) continue
    const ph = (await el.getAttribute('placeholder')) || ''
    // 排除全局搜索框
    if (ph.includes('搜索产品') || /OEM\s*\/\s*机型/.test(ph)) continue
    return el
  }
  return null
}

/** 文案泄漏检测 */
const LEAK_PATTERNS: Array<{ name: string; re: RegExp }> = [
  { name: 'i18n key 未解析', re: /\b(?:admin|pub|common|nav|dict|error|auth)\.[a-z][a-zA-Z0-9]*\.[a-z][a-zA-Z0-9]*\b/ },
  { name: '未替换占位符', re: /\{[a-zA-Z_][a-zA-Z0-9_]*(?:,\s*\w+)?\}/ },
  { name: 'undefined', re: /\bundefined\b/ },
  { name: 'NaN', re: /\bNaN\b/ },
  { name: '[object Object]', re: /\[object Object\]/ },
  { name: 'Invalid Date', re: /Invalid Date/ },
  { name: '调试残留', re: /\b(?:TODO|FIXME|XXX|console\.log)\b/ },
]

async function collectLeaks(page: Page): Promise<string[]> {
  const lines: string[] = await page.evaluate(() => {
    const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT)
    const out: string[] = []
    let n: Node | null
    while ((n = walker.nextNode())) {
      const parent = n.parentElement
      if (!parent) continue
      const tag = parent.tagName
      if (tag === 'SCRIPT' || tag === 'STYLE' || tag === 'NOSCRIPT') continue
      const s = getComputedStyle(parent)
      if (s.display === 'none' || s.visibility === 'hidden') continue
      const t = (n.textContent || '').trim()
      if (t) out.push(t)
    }
    return out
  })
  const leaks: string[] = []
  for (const line of lines) {
    if (line.length > 300) continue
    for (const p of LEAK_PATTERNS) {
      if (p.re.test(line)) leaks.push(`${p.name}: "${line.slice(0, 70)}"`)
    }
  }
  return Array.from(new Set(leaks)).slice(0, 4)
}

const TABLE_PAGES = [
  '/admin/products',
  '/admin/users',
  '/admin/errors',
  '/admin/alerts',
  '/admin/oem-catalog',
  '/admin/oem-quality',
  '/admin/dict/engines',
  '/admin/dict/machines',
  '/admin/dict/medias',
  '/admin/dict/oem-brands',
  '/admin/dict/oem-no3s',
  '/admin/dict/product-name1s',
  '/admin/dict/product-name2s',
  '/admin/dict/types',
]

test.describe('交互深度审计', () => {
  test('表格搜索/分页/排序 均有响应且不卡住', async ({ page }) => {
    test.setTimeout(360000)
    const issues: string[] = []

    for (const path of TABLE_PAGES) {
      await injectAdminAuth(page, adminAuth)
      await page.goto(`${BASE}${path}`, { waitUntil: 'domcontentloaded', timeout: 25000 })

      // 等首屏 loading 结束 (而非死等固定时间)
      if (!(await waitLoadingGone(page))) {
        issues.push(`${path}: 首屏 loading 8s 未消失 (卡住)`)
        continue
      }
      await page.waitForTimeout(400)

      // --- 搜索: 仅对"有页面内搜索框"的页面测试 ---
      const search = await findInPageSearch(page)

      if (search) {
        try {
          await search.fill('zzz-no-match-zzz')
          await page.waitForTimeout(500) // el-autocomplete debounce
          await page.keyboard.press('Enter')
          await page.waitForTimeout(700)

          const stuck = !(await waitLoadingGone(page))
          if (stuck) issues.push(`${path}: 搜索后 loading 8s 未消失 (卡住)`)

          await page.waitForTimeout(700)
          const rowsAfter = await countRows(page)
          const emptyHint = await hasEmptyHint(page)

          // 结果为空时必须有空状态提示, 否则用户无法区分"没数据"与"卡住"
          if (rowsAfter === 0 && !emptyHint) {
            issues.push(`${path}: 搜索无结果时无任何空状态提示 (用户无法区分"没数据"与"卡住")`)
          }

          // 清空恢复
          await search.fill('')
          await page.waitForTimeout(400)
          await page.keyboard.press('Enter')
          await waitLoadingGone(page, 5000)
        } catch (e) {
          issues.push(`${path}: 搜索交互异常 ${(e as Error).message.slice(0, 70)}`)
        }
      }

      // --- 分页 ---
      // ⚠️ 必须判可见: 最后一页的 btn-next 仍带 aria-disabled="false" 但不可见 (is-last),
      //   只判 :not([disabled]) 会选中它并 click 超时 (实测踩过)。
      const nextBtn = page.locator('.el-pagination button.btn-next:not([disabled])').first()
      if ((await nextBtn.count()) > 0 && (await nextBtn.isVisible().catch(() => false))) {
        const before = (await page.locator(ROW_SELECTORS.join(',')).first().innerText().catch(() => '')).slice(0, 150)
        await nextBtn.click()
        await page.waitForTimeout(500)
        const stuck = !(await waitLoadingGone(page))
        if (stuck) issues.push(`${path}: 分页后 loading 8s 未消失 (卡住)`)
        await page.waitForTimeout(400)
        const after = (await page.locator(ROW_SELECTORS.join(',')).first().innerText().catch(() => '')).slice(0, 150)
        if (before.length > 0 && before === after) {
          issues.push(`${path}: 点下一页但首行内容未变化 (分页无效)`)
        }
        const prev = page.locator('.el-pagination button.btn-prev:not([disabled])').first()
        if ((await prev.count()) > 0 && (await prev.isVisible().catch(() => false))) {
          await prev.click()
          await waitLoadingGone(page, 5000)
        }
      }

      // --- 排序 ---
      const sortable = page.locator('.el-table__header th.is-sortable').first()
      if ((await sortable.count()) > 0) {
        try {
          await sortable.click()
          await page.waitForTimeout(400)
          if (!(await waitLoadingGone(page))) issues.push(`${path}: 排序后 loading 8s 未消失 (卡住)`)
        } catch (e) {
          issues.push(`${path}: 排序交互异常 ${(e as Error).message.slice(0, 70)}`)
        }
      }

      // --- 文案泄漏 ---
      const leaks = await collectLeaks(page)
      if (leaks.length > 0) issues.push(`${path}: 文案泄漏 ${leaks.join(' | ')}`)
    }

    if (issues.length > 0) {
      console.log(`\n===== 表格交互问题 (${issues.length}) =====\n${issues.map((x) => '  ' + x).join('\n')}\n`)
    }
    expect(issues, `${issues.length} 项表格交互问题`).toEqual([])
  })

  test('表单空提交给出可读校验, 不静默失败', async ({ page }) => {
    test.setTimeout(240000)
    const issues: string[] = []
    // ADR #64: 产品编辑改为 /admin/products 主列表内的目录编辑抽屉（非独立路由表单），
    //   空提交校验路径由 /admin/site-content 与 /login 覆盖
    const FORM_PAGES = ['/admin/site-content', '/login']

    for (const path of FORM_PAGES) {
      await injectAdminAuth(page, adminAuth)
      await page.goto(`${BASE}${path}`, { waitUntil: 'domcontentloaded', timeout: 25000 })
      await page.waitForTimeout(1500)

      const form = page.locator('form, .el-form').first()
      if ((await form.count()) === 0) {
        // 部分页面 (如 /admin/site-content) 用非 form 结构编辑, 无 form 不代表缺陷
        continue
      }

      const submit = page
        .locator('button')
        .filter({ hasText: /^(保存|提交|登录|登录系统|Save|Submit|Login)$/ })
        .first()
      if ((await submit.count()) === 0) continue

      const textBefore = await page.locator('body').innerText()
      try {
        await submit.click({ timeout: 5000 })
      } catch {
        issues.push(`${path}: 提交按钮不可点击 (被遮挡或禁用)`)
        continue
      }
      await page.waitForTimeout(1800)
      const textAfter = await page.locator('body').innerText()

      const errCount = await page
        .locator('.el-form-item__error:visible, .el-message--error:visible, .el-message--warning:visible')
        .count()

      if (errCount === 0 && textAfter === textBefore) {
        issues.push(`${path}: 空提交后无任何校验提示 (静默失败)`)
      }
      if (errCount > 0) {
        const errText = await page
          .locator('.el-form-item__error:visible, .el-message--error:visible')
          .first()
          .innerText()
        if (LEAK_PATTERNS[0].re.test(errText) || /undefined|NaN/.test(errText)) {
          issues.push(`${path}: 校验提示文案异常 "${errText.slice(0, 60)}"`)
        }
      }
      const leaks = await collectLeaks(page)
      if (leaks.length > 0) issues.push(`${path}: 文案泄漏 ${leaks.join(' | ')}`)
    }

    if (issues.length > 0) {
      console.log(`\n===== 表单问题 (${issues.length}) =====\n${issues.map((x) => '  ' + x).join('\n')}\n`)
    }
    expect(issues, `${issues.length} 项表单问题`).toEqual([])
  })

  test('弹窗 ESC 关闭后无残留遮罩 (不卡死)', async ({ page }) => {
    test.setTimeout(240000)
    const issues: string[] = []
    // /admin/oem-catalog 是查询对照页 (只有刷新/搜索), 本就没有新增按钮, 不列入
    const DIALOG_PAGES = ['/admin/users', '/admin/dict/engines', '/admin/dict/types']

    for (const path of DIALOG_PAGES) {
      await injectAdminAuth(page, adminAuth)
      await page.goto(`${BASE}${path}`, { waitUntil: 'domcontentloaded', timeout: 25000 })
      await page.waitForTimeout(1500)

      // ⚠️ 必须锚定开头并去掉 New/Create:
      //   /New/i 会命中导航栏的 "News" 按钮, 点击后跳到 /news, 弹窗自然不出现 (实测踩过)。
      const openBtn = page
        .locator('button')
        .filter({ hasText: /^(?:新增|添加|新建|创建|Add\b)/ })
        .first()
      if ((await openBtn.count()) === 0) {
        // 纯查询页无新增按钮属正常设计, 跳过而非判缺陷
        continue
      }

      try {
        await openBtn.click()
        // 弹窗有入场动画 + 打开时可能触发数据请求, 900ms 不够 (实测 1500ms 才稳定)
        await page.waitForTimeout(2200)

        const dialog = page.locator('.el-dialog:visible, .el-drawer:visible').first()
        if ((await dialog.count()) === 0) {
          issues.push(`${path}: 点新增后弹窗未出现`)
          continue
        }

        await page.keyboard.press('Escape')
        await page.waitForTimeout(1000)

        if ((await page.locator('.el-dialog:visible, .el-drawer:visible').count()) > 0) {
          issues.push(`${path}: ESC 无法关闭弹窗`)
        }
        const overlay = await page.locator('.el-overlay:visible').count()
        if (overlay > 0) {
          issues.push(`${path}: ESC 关闭后遮罩残留 (页面会点不动)`)
        }
      } catch (e) {
        issues.push(`${path}: 弹窗交互异常 ${(e as Error).message.slice(0, 70)}`)
      }
    }

    if (issues.length > 0) {
      console.log(`\n===== 弹窗问题 (${issues.length}) =====\n${issues.map((x) => '  ' + x).join('\n')}\n`)
    }
    expect(issues, `${issues.length} 项弹窗问题`).toEqual([])
  })

  test('浏览器后退能恢复列表, 不白屏', async ({ page }) => {
    test.setTimeout(120000)
    const issues: string[] = []

    await injectAdminAuth(page, adminAuth)
    await page.goto(`${BASE}/admin/products`, { waitUntil: 'domcontentloaded' })
    await page.waitForTimeout(2000)
    const listRows = await countRows(page)
    if (listRows === 0) {
      test.skip(true, '/admin/products 无数据, 无法验证后退恢复')
      return
    }

    // ⚠️ 列表里的"编辑"打开的是 el-drawer (URL 不变, 不产生历史记录),
    //   用它做 goBack 会把整个应用退出 → 白屏。必须用真正的路由跳转。
    // ADR #64: 旧 /admin/products/:id/edit 表单路由待退役，改用真实路由 /admin/oem-catalog 验证后退恢复。
    await page.goto(`${BASE}/admin/oem-catalog`, { waitUntil: 'domcontentloaded' })
    await page.waitForTimeout(1800)
    const detailUrl = page.url()

    await page.goBack({ waitUntil: 'domcontentloaded' })
    await page.waitForTimeout(1800)

    const bodyText = (await page.locator('body').innerText()).trim()
    if (bodyText.length < 10) {
      issues.push(`后退后白屏 (从 ${detailUrl} 返回列表)`)
    }
    if (new URL(page.url()).pathname !== '/admin/products') {
      issues.push(`后退后未回到列表页, 当前 ${new URL(page.url()).pathname}`)
    }
    if ((await countRows(page)) === 0) {
      issues.push('后退后列表数据未恢复')
    }

    if (issues.length > 0) {
      console.log(`\n===== 路由后退问题 (${issues.length}) =====\n${issues.map((x) => '  ' + x).join('\n')}\n`)
    }
    expect(issues, `${issues.length} 项路由问题`).toEqual([])
  })
})
