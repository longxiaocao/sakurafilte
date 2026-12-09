// 写操作链路审计 (新增 / 校验 / 编辑 / 删除 / 重复提交)
//
// WHY: 此前所有自动化只读不写 — 全路由审计只 goto, 交互审计只做"空提交校验"和
//   "开弹窗再 ESC"。真正的提交链路 (创建成功/字段校验/列表刷新/编辑回填/删除确认/
//   重复提交) 从未验证过, 而这正是最容易出静默失败的地方。
//
// 选 /admin/dict/oem-brands 作为靶子:
//   - 表单只有 1 个字段 (brand), 依赖最少
//   - 走 useDictManager 通用 CRUD 路径, 8 个字典页共享同一套逻辑
//   - 软删除 (api.delete 只置 deletedAt), 测试数据可彻底清理
//
// ⚠️ 选择器踩坑记录 (实测):
//   1. 页面有两个搜索框 — 头部全局搜索 (placeholder "搜索产品 / OEM / 机型") 和
//      本页字典搜索 (placeholder "搜索品牌")。用 input.first() 会填到全局搜索,
//      回车后整页跳转到搜索页, 表现为"新建项查不到" (假失败)。
//   2. 字典行是 div 结构 (.dict-row), innerText 只返回拖拽手柄 "≡"
//      (子元素被裁剪/未参与布局), 判定行内容必须用 textContent。
//   3. 新建记录 sortOrder=0, 在 2728 条里排到末尾, 不搜索根本不在前 500 行 —
//      所以"创建后必须用本页搜索框过滤再断言"。
//
// 数据卫生: 测试记录统一前缀 E2E_TMP_<stamp>, 用例末尾通过 API 逐个删除。
//   ⚠️ 后端 delete 只做软删 (置 deleted_at), 因此每次运行会留下 deleted_at 非空的
//      E2E_TMP_* 行。定期用下面这条精确 SQL 物理清掉 (前缀唯一, 不会误伤真实品牌):
//        DELETE FROM xref_oem_brand WHERE brand LIKE 'E2E_TMP_%';
//
// ⚠️ 运行前置 (CI 不跑本用例, 只在本地/预发跑)
//   WHY 不进 CI: 需要"有数据的活栈" — 后端 API + Postgres(含真实产品/字典数据)
//   + admin 账号。CI 的 e2e.yml 只跑 tests/functional/smoke.spec.ts (空库友好),
//   把本用例塞进去会在空库下大面积假失败, 反而掩盖真问题。
//   因此本文件是"回归闸门", 改动相关区域后手动跑一次:
//     1) 起栈: 前端 dev server (默认 http://localhost:5175) + 后端 API
//     2) 前端根目录执行:
//          npx playwright test tests/functional/write-op-audit.spec.ts --project=chromium --reporter=line
//     3) 栈不在 5175 时用 BASE_URL 覆盖:
//          BASE_URL=https://localhost npx playwright test ... --project=chromium
//   失败即视为该区域回归, 不要靠"重跑一次看看"绕过。
//
// 设计约定: 每条失败信息必须自带"为什么这条结果不可信/可信"的依据,
//   宁可显式判失败也不要静默跳过 — 空页面导致的全绿是本项目踩过的坑。
import { test, expect, type Page } from '@playwright/test'
import { injectAdminAuth, loginAsAdmin, type AdminAuth } from '../e2e/helpers/auth'

const BASE = process.env.BASE_URL || 'http://localhost:5175'
const BACKEND = process.env.BACKEND_URL || 'http://localhost:5148'
const STAMP = Date.now().toString().slice(-8)
const BRAND = `E2E_TMP_${STAMP}`
const BRAND_EDITED = `E2E_TMP_${STAMP}_ED`

const PAGE_URL = '/admin/dict/oem-brands'
const SEARCH_PH = '搜索品牌'
const CREATE_BTN = '新增品牌'

let adminAuth: AdminAuth

test.beforeAll(async ({ request }) => {
  adminAuth = await loginAsAdmin(request)
})

/** 用本页字典搜索框过滤, 返回所有行的 textContent */
async function searchRows(page: Page, kw: string): Promise<string[]> {
  // 防御: 若仍有弹窗/遮罩未关, 会拦截 pointer events 导致搜索按钮点不动 (实测踩过)
  if ((await page.locator('.el-overlay:visible').count()) > 0) {
    await page.keyboard.press('Escape').catch(() => {})
    await page.waitForTimeout(600)
  }
  const box = page.locator(`input[placeholder="${SEARCH_PH}"]`).first()
  await box.fill(kw)
  await page.locator('button').filter({ hasText: /^搜索$/ }).first().click()
  await page.waitForTimeout(1300)
  return page.locator('.dict-row').evaluateAll((els) =>
    els.map((e) => (e.textContent || '').replace(/\s+/g, ' ').trim())
  )
}

/** 命中指定名称的行数 (用 textContent, 见文件头踩坑记录 2) */
async function countByName(page: Page, kw: string, name: string): Promise<number> {
  const rows = await searchRows(page, kw)
  return rows.filter((t) => t.includes(name)).length
}

test.describe('字典写操作链路', () => {
  test('新增 → 校验 → 编辑 → 删除 → 重复提交防护', async ({ page, request }) => {
    test.setTimeout(240000)
    await injectAdminAuth(page, adminAuth)

    const issues: string[] = []
    await page.goto(`${BASE}${PAGE_URL}`, { waitUntil: 'domcontentloaded' })
    await page.waitForTimeout(2000)

    // ---------- 1. 空值提交必须被拦截 ----------
    await page.locator('button').filter({ hasText: CREATE_BTN }).first().click()
    await page.waitForTimeout(900)
    const dialog = page.locator('.el-dialog:visible').first()
    if ((await dialog.count()) === 0) {
      issues.push(`点「${CREATE_BTN}」后弹窗未出现`)
    } else {
      await dialog.locator('button').filter({ hasText: /^保存$/ }).first().click()
      await page.waitForTimeout(1100)
      const stillOpen = await dialog.isVisible().catch(() => false)
      const msgs = (await page.locator('.el-message').allInnerTexts()).map((x) => x.trim()).filter(Boolean)
      if (!stillOpen) issues.push('空值提交后弹窗被关闭 — 未校验就放行')
      if (!msgs.some((m) => /不能为空|必填|required/i.test(m))) {
        issues.push(`空值提交无明确提示 (收到: ${msgs.join('|') || '无'})`)
      }

      // ---------- 2. 正常创建 ----------
      await dialog.locator('input').first().fill(BRAND)
      await dialog.locator('button').filter({ hasText: /^保存$/ }).first().click()
      await page.waitForTimeout(2000)

      if (await dialog.isVisible().catch(() => false)) {
        issues.push('填合法值点保存后弹窗未关闭')
      }
      const okMsgs = (await page.locator('.el-message').allInnerTexts()).map((x) => x.trim())
      // 实际文案是"已新增"(admin.dictviewcommon 系列), 不是"成功" — 用宽口径匹配
      if (!okMsgs.some((m) => /成功|已新增|已保存|已创建|success/i.test(m))) {
        issues.push(`保存后无成功提示 (收到: ${okMsgs.join('|') || '无'})`)
      }
    }

    // ---------- 3. 新建记录可查 ----------
    const created = await countByName(page, BRAND, BRAND)
    if (created === 0) issues.push(`新建的 ${BRAND} 查不到 — 创建未落库或列表未刷新`)

    // ---------- 4. 编辑: 回填 + 更新 ----------
    if (created > 0) {
      const row = page.locator('.dict-row').filter({ hasText: BRAND }).first()
      await row.locator('button').filter({ hasText: /^编辑$/ }).first().click()
      await page.waitForTimeout(1100)
      const editDialog = page.locator('.el-dialog:visible').first()
      if ((await editDialog.count()) === 0) {
        issues.push('点「编辑」后弹窗未出现')
      } else {
        const input = editDialog.locator('input').first()
        const prefill = await input.inputValue()
        if (!prefill.includes(BRAND)) issues.push(`编辑弹窗未回填原值 (实际: "${prefill}")`)

        await input.fill(BRAND_EDITED)
        await editDialog.locator('button').filter({ hasText: /^保存$/ }).first().click()
        await page.waitForTimeout(2000)

        if ((await countByName(page, BRAND_EDITED, BRAND_EDITED)) === 0) {
          issues.push('编辑保存后列表找不到新名称')
        }
        // 旧名不应再存在 (BRAND 是 BRAND_EDITED 的前缀, 需排除带 _ED 的行)
        const rowsOld = await searchRows(page, BRAND)
        const exactOld = rowsOld.filter((t) => t.includes(BRAND) && !t.includes(BRAND_EDITED)).length
        if (exactOld > 0) issues.push(`编辑后旧名称仍存在 ${exactOld} 条 — 可能新建而非更新`)
      }
    }

    // ---------- 5. 删除: 二次确认 + 列表刷新 ----------
    const beforeDel = await countByName(page, BRAND_EDITED, BRAND_EDITED)
    if (beforeDel === 0) {
      issues.push('删除前找不到目标行, 无法验证删除')
    } else {
      const row = page.locator('.dict-row').filter({ hasText: BRAND_EDITED }).first()
      await row.locator('button').filter({ hasText: /^删除$/ }).first().click()
      await page.waitForTimeout(1000)
      const box = page.locator('.el-message-box:visible').first()
      if ((await box.count()) === 0) {
        issues.push('点删除后无二次确认框')
      } else {
        await box.locator('button').filter({ hasText: /确定|确认|OK/i }).first().click()
        await page.waitForTimeout(1800)

        if ((await countByName(page, BRAND_EDITED, BRAND_EDITED)) > 0) {
          issues.push('删除后列表仍能看到该行 — 软删除未生效或列表未刷新')
        }

        // 勾"显示已删除"应能看到 (证明是软删而非物理丢失)
        // ⚠️ Element Plus 的原生 input 是 el-checkbox__original (视觉隐藏), 不能直接 check,
        //    要点可见的 .el-checkbox 容器 (实测 check 报 "Element is outside of the viewport")
        const cb = page.locator('.el-checkbox').first()
        if ((await cb.count()) > 0) {
          await cb.click()
          await page.waitForTimeout(1500)
          const inDeleted = await countByName(page, BRAND_EDITED, BRAND_EDITED)
          if (inDeleted === 0) issues.push('勾选「显示已删除」后看不到被删记录 — 疑似被物理删除')
          await cb.click().catch(() => {})
          await page.waitForTimeout(800)
        }
      }
    }

    // ---------- 6. 重复提交防护 ----------
    await page.locator('button').filter({ hasText: CREATE_BTN }).first().click()
    await page.waitForTimeout(900)
    const dupDialog = page.locator('.el-dialog:visible').first()
    if ((await dupDialog.count()) > 0) {
      await dupDialog.locator('input').first().fill(BRAND_EDITED)
      await dupDialog.locator('button').filter({ hasText: /^保存$/ }).first().click()
      await page.waitForTimeout(1800)

      const stillOpen = await dupDialog.isVisible().catch(() => false)
      if (stillOpen) {
        // 保持在弹窗 = 已拦截, 这是正确行为; 只要求给出可读提示, 不能静默无反应
        const msgs = (await page.locator('.el-message').allInnerTexts()).map((x) => x.trim()).filter(Boolean)
        const inlineErr = (await page.locator('.el-form-item__error').allInnerTexts()).join('|')
        if (!msgs.length && !inlineErr.trim()) {
          issues.push('重复品牌提交后弹窗不关也无任何提示 — 用户无法判断发生了什么')
        }
        // 明确关掉弹窗, 避免遮罩挡住后续断言
        await dupDialog.locator('button').filter({ hasText: /^取消$/ }).first().click().catch(async () => {
          await page.keyboard.press('Escape').catch(() => {})
        })
        await page.waitForTimeout(700)
      } else {
        // 关闭了 = 真的写入了, 此时不能出现两条同名
        const dupCount = await countByName(page, BRAND_EDITED, BRAND_EDITED)
        if (dupCount > 1) issues.push(`同名品牌可重复创建 (查到 ${dupCount} 条) — 缺唯一约束`)
      }
    }

    // ---------- 清理 ----------
    await cleanup(request)

    if (issues.length > 0) {
      console.log(`\n===== 写操作问题 (${issues.length}) =====\n${issues.map((x) => '  ' + x).join('\n')}\n`)
    }
    expect(issues, `${issues.length} 项写操作问题`).toEqual([])
  })
})

/** 清理本次测试产生的记录 (接口为软删除, 这里逐条调 delete 使其从默认列表消失) */
async function cleanup(request: import('@playwright/test').APIRequestContext) {
  const headers = { Authorization: `Bearer ${adminAuth.token}` }
  // dictApi.oemBrands.list 的参数是 q / includeDeleted / limit
  const url = `${BACKEND}/api/admin/dict/oem-brands?includeDeleted=true&limit=500&q=E2E_TMP_${STAMP}`
  const resp = await request.get(url, { headers })
  if (!resp.ok()) {
    console.log(`  [cleanup] 查询失败 ${resp.status()}, 需用 SQL 兜底清理 E2E_TMP_${STAMP}`)
    return
  }
  const body = await resp.json().catch(() => null)
  const rows: Array<{ id: number; brand?: string }> = body?.items ?? []
  const targets = rows.filter((r) => (r.brand ?? '').startsWith(`E2E_TMP_${STAMP}`))
  for (const t of targets) {
    await request.delete(`${BACKEND}/api/admin/dict/oem-brands/${t.id}`, { headers })
  }
  console.log(`  [cleanup] 已软删 ${targets.length} 条 E2E_TMP_${STAMP} 记录`)
}
