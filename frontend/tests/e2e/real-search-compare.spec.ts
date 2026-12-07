// ============================================================================
// SakuraFilter 真实搜索 → 产品详情 → 加入对比 → 对比页 → 列序持久化 E2E
// ============================================================================
//
// 覆盖核心用户路径 (6 个用例, test.describe.serial 串联, 前一个失败后续跳过):
//   1. 聚合搜索真实 OEM 编号 → 结果卡片 + OEM 信息验证
//   2. 点击搜索结果 → SEO 详情页 URL 格式验证 (/products/:pn1/:pn2/:brand/:oem3)
//   3. 详情页"加入对比" → 跳转 /compare → 对比表格列存在
//   4. 对比页加载 → 刷新后顺序持久化 (URL query.ids + sessionStorage)
//   5. 对比页差异高亮 (.data-cell.diff 背景色)
//   6. 对比页清空 → 空状态 + sessionStorage 清理
//
// 前置条件:
//   - 前端 dev server 运行在 http://localhost:5173 (或 BASE_URL 环境变量)
//   - 后端 API 可用: /api/public/search/aggregate, /api/public/compare, /api/public/products/:oem
//   - 数据库有 E2E_SEARCH_TERM 对应产品 (默认 SH56212), 保证真实搜索有结果
//   - test-results/ 目录可写 (Playwright 默认 outputDir)
//
// 实现说明 (与原始 spec 的差异, 均基于真实 DOM 校正, 确保脚本真实可执行):
//   - 对比表格: 公开搜索页先显示浮动条，点击"查看对比"后挂载对比表格。
//   - 持久化存储: 实际用 sessionStorage (key: sakurafilter_compare_ids, safeStorage 封装,
//     见 utils/safeStorage.ts), 非 localStorage; URL query.ids 同步更新, 作为刷新后主恢复源。
//     (用户 spec 提"localStorage", 此处按真实实现测 sessionStorage, 否则断言必失败)
//   - "加入对比"按钮: SSR 详情页走 CompareApp.vue (button.compare-btn.primary),
//     SPA 兜底走 PublicProductView.vue (el-button), 两者文案均为"加入对比",
//     用 getByRole('button', { name: '加入对比' }) 统一定位。
//   - 详情页 URL: 搜索结果 viewDetail 用 window.location.href 整页跳转 SEO URL;
//     测试环境若为纯前端 dev (5173), Vite history fallback 走 SPA 兜底路由 PublicProductView.vue。
// ============================================================================

import { test, expect, type Page, type APIRequestContext } from '@playwright/test'
import { requireIsolatedMutationEnv } from './helpers/isolated-env'

const BASE = process.env.BASE_URL || 'http://localhost:5175'
// 后端 API 基址: CI 为 http://localhost:5148; 本地可用 BACKEND_URL=https://localhost 指向生产栈
const BACKEND = process.env.BACKEND_URL || 'http://localhost:5148'
// 使用恢复数据中已确认存在的 OEM 编号；不同数据集可通过 E2E_SEARCH_TERM 覆盖。
const SEARCH_TERM = process.env.E2E_SEARCH_TERM || 'SH56212'

// ===== 通过公开对比 API 获取可见且与 excludeId 不同的产品 ID =====
//   WHY 不依赖 UI 点击第 2 个搜索结果: 聚合搜索按 MR.1 聚合, 同一产品的不同 OEM
//   在详情页按 oem 查询时会命中同一 Product.Id, 导致 secondProductId === firstProductId,
//   列调序无意义 (moveRight 在单列时 disabled)。此外管理员列表也含未发布产品，不能
//   仅凭 ID 不同就假定公开对比会返回它；逐个用公开对比端点确认后再选。
async function pickDistinctProductId(request: APIRequestContext, excludeId: string | null): Promise<string | null> {
  const isPubliclyComparable = async (candidateId: string): Promise<boolean> => {
    if (!excludeId || candidateId === excludeId) return false
    const compare = await request.get(`${BACKEND}/api/public/compare?ids=${excludeId},${candidateId}`, { timeout: 15000 })
    if (!compare.ok()) return false
    const body = await compare.json()
    const visibleIds = new Set((body.items || []).map((product: { id: number | string }) => String(product.id)))
    return visibleIds.has(excludeId) && visibleIds.has(candidateId)
  }

  // 1. by-type (有 type 分组数据时优先)
  const resp = await request.get(`${BACKEND}/api/public/by-type`, { timeout: 15000 })
  if (resp.ok()) {
    const data = await resp.json()
    const groups: any[] = data.groups || []
    for (const g of groups) {
      const products: any[] = g.products || []
      for (const p of products) {
        const idStr = String(p.id)
        if (await isPubliclyComparable(idStr)) return idStr
      }
    }
  }
  // 2. fallback — 演示数据 products.type 常为空 → by-type 无分组。
  //   使用测试 admin JWT 读取产品列表；X-Admin-Token 仅适用于旧开发模式，
  //   临时/生产 API 的鉴权链路要求 Bearer JWT。
  const login = await request.post(`${BACKEND}/api/auth/login`, {
    data: {
      username: process.env.ADMIN_USER || 'admin',
      password: process.env.ADMIN_PWD || process.env.INITIAL_ADMIN_PASSWORD || 'Admin@2026'
    },
    headers: { 'Content-Type': 'application/json' },
    timeout: 15000
  })
  if (!login.ok()) return null
  const loginBody = await login.json()
  const a = await request.get(`${BACKEND}/api/admin/products?pageSize=10`, {
    headers: { Authorization: `Bearer ${loginBody.accessToken}` },
    timeout: 15000
  })
  if (a.ok()) {
    const data = await a.json()
    const items: any[] = data.items || []
    for (const it of items) {
      const idStr = String(it.id ?? '')
      if (idStr && await isPubliclyComparable(idStr)) return idStr
    }
  }
  return null
}

// 复用现有模式 (public-search-flow.spec.ts v30-22 修复):
//   Playwright chromium 默认 en-US, 按钮文案变 "Search" 导致 getByRole 找不到;
//   注入 zh-CN locale 强制中文文案。
async function injectZhLocale(page: Page) {
  await page.addInitScript(() => {
    localStorage.setItem('sakura_locale', 'zh-CN')
  })
}

// 跨用例共享的产品 ID (serial 串联, 前置用例从 /compare?ids=X 的 URL 解析后供后续用例使用)
let firstProductId: string | null = null
let secondProductId: string | null = null

// 获取对比页当前列顺序 (表头 .product-cell 内 a 标签文本 = oemNoDisplay)
async function getColumnOrder(page: Page): Promise<string[]> {
  return page.locator('.product-cell a').allInnerTexts()
}

// 当前公开搜索页默认只显示对比浮动条，点击“查看对比”后才挂载对比表格。
async function openComparePanel(page: Page): Promise<void> {
  // 页面同时可能有摘要条和结果区两个“查看对比”按钮；明确使用摘要条入口，
  // 避免 WebKit 下按 DOM 顺序点击到结果区按钮后未打开全局抽屉。
  const summary = page.getByTestId('compare-summary-bar')
  const viewBtn = summary.getByRole('button', { name: '查看对比', exact: true })
  await viewBtn.waitFor({ state: 'visible', timeout: 10000 })
  await viewBtn.click()
  const compareDrawer = page.locator('[role="dialog"][aria-label^="产品对比"]')
  await compareDrawer.waitFor({ state: 'visible', timeout: 15000 })
  await compareDrawer.locator('.compare-grid').waitFor({ state: 'visible', timeout: 15000 })
}

// 🔧 fix(2026-09-13 生产测试): 点击第一个结果卡片并等待跳转 /seo/。
//   WHY 重试: 整轮并行测试高负载下, Vue 对 1000 条结果的大列表频繁 re-render (懒加载图/高亮),
//     点击事件可能派发到刚被替换的旧 DOM 节点, @click 不触发 (偶发, 单跑 3 次全过、整轮跑失败率 ~50%)。
//     先等"共 N 条"元信息出现 (渲染稳定信号) 再点击; 点击后轮询 URL, 未跳转则重试 (最多 3 次)。
async function clickFirstCardAndWaitSeo(page: Page): Promise<void> {
  // 渲染稳定信号: 顶部元信息"共 N 条"出现后才点击 (大列表 DOM 已完成首轮渲染)
  await expect(page.getByText(/共\s*\d+\s*条/).first()).toBeVisible({ timeout: 10000 }).catch(() => {})
  for (let attempt = 1; attempt <= 3; attempt++) {
    await page.locator('div[role="link"]').first().click()
    try {
      await page.waitForURL(/\/seo\//, { timeout: 10000 })
      return
    } catch {
      if (attempt === 3) throw new Error(`点击结果卡片 ${attempt} 次后仍未跳转 /seo/ 详情页`)
    }
  }
}

test.describe.serial('真实搜索→详情→对比→列序持久化 E2E (用户视角)', () => {
  test.beforeAll(() => {
    requireIsolatedMutationEnv('real-search-compare')
  })

  test('1. 聚合搜索真实 OEM 编号 → 结果卡片 + OEM 信息', async ({ page }) => {
    await injectZhLocale(page)
    // SSE 持续连接导致 networkidle 永不触发, 用 domcontentloaded (与现有 e2e 一致)
    await page.goto(`${BASE}/search`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await page.getByRole('heading', { name: '聚合搜索', exact: true }).waitFor({ timeout: 10000 })

    const searchInput = page.getByPlaceholder('输入关键词 (产品名 / OEM / 机型 / 品牌)')
    await searchInput.waitFor({ timeout: 10000 })
    await searchInput.fill(SEARCH_TERM)

    // i18n 注入 zh-CN 后按钮文案是"搜索", exact 匹配避免匹配"产品搜索"导航按钮
    const searchBtn = page.getByRole('button', { name: '搜索', exact: true })
    await searchBtn.click()

    // 断言1: 结果卡片出现。无图片产品使用占位块，因此按可点击卡片定位。
    await page.locator('div[role="link"]').first().waitFor({ timeout: 15000 })
    const cardCount = await page.locator('div[role="link"]').count()
    // 断言2: 结果数量 > 0
    expect(cardCount).toBeGreaterThan(0)

    // 断言3: 元信息"共 N 条"出现 (total > 0, AggregateSearchView 第 378 行)
    //   WHY getByText: Playwright text=/regex/ 选择器对中文+数字混合有兼容问题;
    //     实际渲染为 <span>共 49896 条</span>, 用 getByText + regex 更稳健
    //   WHY 两个元素都包含"共 N 条": 顶部元信息 span + 底部分页 el-pagination
    //     两者都可见, 用 .first() 取顶部那个 (位置 317,317)
    await expect(page.getByText(/共\s*\d+\s*条/).first()).toBeVisible({ timeout: 10000 })

    // 断言4: 第一个卡片有 OEM 信息 (span.font-mono 渲染 getPublicOemLabel, 至少为 "OEM -")
    const firstCard = page.locator('div[role="link"]').first()
    const oemLabel = firstCard.locator('span.font-mono').first()
    await expect(oemLabel).toBeVisible({ timeout: 10000 })
    const oemText = (await oemLabel.innerText()).trim()
    expect(oemText.length).toBeGreaterThan(0)

    await page.screenshot({ path: 'test-results/real-search-1-results.png', fullPage: true })
  })

  test('2. 点击产品卡片 → SEO 详情页 URL 验证', async ({ page }) => {
    await injectZhLocale(page)
    await page.goto(`${BASE}/search`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await page.getByPlaceholder('输入关键词 (产品名 / OEM / 机型 / 品牌)').fill(SEARCH_TERM)
    await page.getByRole('button', { name: '搜索', exact: true }).click()
    await page.locator('div[role="link"]').first().waitFor({ timeout: 15000 })

    // 🔧 fix(2026-09-13 生产测试): 统一走 clickFirstCardAndWaitSeo (渲染稳定 + 重试, 见 helper 注释)
    await clickFirstCardAndWaitSeo(page)

    // 断言1: URL 为 /seo/:oem 格式 (V2 Task 4.4 SEO URL — 统一 SPA 详情)
    await expect(page).toHaveURL(/\/seo\/[^/]+/)

    // 断言2: 详情页有产品信息 (h1 产品名渲染, 说明 data 加载成功; SSR/SPA 均有 h1)
    await page.locator('h1').first().waitFor({ timeout: 15000 })
    const h1Text = (await page.locator('h1').first().innerText()).trim()
    expect(h1Text.length).toBeGreaterThan(0)

    await page.screenshot({ path: 'test-results/real-search-2-detail.png', fullPage: true })
  })

  test('3. 详情页"加入对比" → 对比状态 + 列存在', async ({ request, page }) => {
    await injectZhLocale(page)
    await page.goto(`${BASE}/search`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await page.getByPlaceholder('输入关键词 (产品名 / OEM / 机型 / 品牌)').fill(SEARCH_TERM)
    await page.getByRole('button', { name: '搜索', exact: true }).click()
    await page.locator('div[role="link"]').first().waitFor({ timeout: 15000 })

    // 🔧 fix(2026-09-13 生产测试): 与用例 2 同根因 (Vue 大列表 re-render 竞态), 统一走 helper
    await clickFirstCardAndWaitSeo(page)
    await page.locator('h1').first().waitFor({ timeout: 15000 })

    // 详情页"加入对比"按钮 (SSR: CompareApp.vue button.compare-btn; SPA: el-button; 文案均为"加入对比")
    //   SSR 详情页 CompareApp 为异步动态 import 挂载 (product-detail-client.ts), 需等待按钮出现
    const compareBtn = page.getByRole('button', { name: '加入对比', exact: true })
    await compareBtn.waitFor({ timeout: 15000 })

    // SPA 详情页会导航到对比页；Razor SEO 详情页则打开对比抽屉。
    await compareBtn.click()
    const navigated = await page.waitForURL(/compare=/, { timeout: 3000 }).then(() => true).catch(() => false)
    if (navigated) {
      const u = new URL(page.url())
      const idsParam = u.searchParams.get('compare') || u.searchParams.get('ids') || ''
      firstProductId = idsParam.split(',')[0] || null
    } else {
      await expect(page.getByText(/已加入对比/)).toBeVisible({ timeout: 5000 })
      const oem = decodeURIComponent(new URL(page.url()).pathname.split('/').pop() || '')
      const productResp = await request.get(`${BACKEND}/api/public/product/${encodeURIComponent(oem)}`)
      expect(productResp.ok()).toBeTruthy()
      firstProductId = String((await productResp.json()).id)
      await page.goto(`${BASE}/public/search?compare=${firstProductId}`, {
        waitUntil: 'domcontentloaded',
        timeout: 20000
      })
    }
    expect(firstProductId).not.toBeNull()

    // 断言1: 打开浮动条后的对比表格容器存在。
    await openComparePanel(page)
    // 断言2: 对比表格至少 1 列产品 (.compare-header-cell.product-cell 表头)
    await expect(page.locator('.compare-header-cell.product-cell')).toHaveCount(1, { timeout: 15000 })

    await page.screenshot({ path: 'test-results/real-search-3-compare.png', fullPage: true })
  })

  test('4. 对比页加载 → 刷新后顺序持久化', async ({ request, page }) => {
    expect(firstProductId).not.toBeNull()
    await injectZhLocale(page)

    // 🔧 fix: 通过 API 直接获取与 firstProductId 不同的产品 ID
    //   WHY 不再走 UI 点击第 2 个搜索结果: 聚合搜索按 MR.1 聚合, 第 1/2 个卡片的
    //   primary oem 可能关联同一 Product.Id, 导致 secondProductId === firstProductId,
    //   列调序无意义。改用 /api/public/by-type 拿已上架产品列表, 确保拿到不同 Id。
    secondProductId = await pickDistinctProductId(request, firstProductId)
    if (!secondProductId) {
      test.skip(true, '数据库中无足够产品数据 (需要至少 2 个不同产品), 跳过对比持久化测试')
    }
    // 确保 2 个不同产品，才能验证多列对比状态。
    expect(secondProductId).not.toBe(firstProductId)

    // 访问带 2 个 id 的对比页，验证列顺序和对比状态持久化。
    await page.goto(`${BASE}/public/search?compare=${firstProductId},${secondProductId}`, {
      waitUntil: 'domcontentloaded',
      timeout: 20000
    })
    await openComparePanel(page)
    // 确保 2 列加载完成
    await expect(page.locator('.compare-header-cell.product-cell')).toHaveCount(2, { timeout: 15000 })

    const beforeSwap = await getColumnOrder(page)
    expect(beforeSwap.length).toBe(2)

    // 刷新页面，验证 URL query.ids + sessionStorage 持久化生效。
    await page.reload({ waitUntil: 'domcontentloaded', timeout: 20000 })
    await openComparePanel(page)
    await expect(page.locator('.compare-header-cell.product-cell')).toHaveCount(2, { timeout: 15000 })

    const afterReload = await getColumnOrder(page)
    // 断言1: 刷新后列顺序与刷新前一致。
    expect(afterReload).toEqual(beforeSwap)

    // 断言2: sessionStorage 已持久化对比顺序 (key: sakurafilter_compare_ids, safeStorage 封装)
    const stored = await page.evaluate(() => sessionStorage.getItem('sakurafilter_compare_ids'))
    expect(stored).not.toBeNull()
    const storedIds: number[] = JSON.parse(stored as string)
    const urlIds = (new URL(page.url()).searchParams.get('compare') || new URL(page.url()).searchParams.get('ids') || '').split(',')
    // sessionStorage 持久化的 ID 顺序应与 URL query.ids 顺序一致
    expect(storedIds.map(String)).toEqual(urlIds)

    await page.screenshot({ path: 'test-results/real-search-4-persist.png', fullPage: true })
  })

  test('5. 对比页差异高亮验证', async ({ page, request }) => {
    // 自包含: 独立获取 secondProductId (serial 前置用例未执行时 fallback)
    //   WHY: test 5 作为独立运行时 firstProductId/secondProductId 可能为 null (前置 serial 用例未跑)
    if (!firstProductId) {
      test.skip(true, '前置 serial 用例未执行 (firstProductId 为 null), 跳过')
    }
    if (!secondProductId) {
      secondProductId = await pickDistinctProductId(request, firstProductId)
      if (!secondProductId) {
        test.skip(true, '数据库中无足够产品数据 (需要至少 2 个不同产品), 跳过差异高亮测试')
      }
    }
    await injectZhLocale(page)

    await page.goto(`${BASE}/public/search?compare=${firstProductId},${secondProductId}`, {
      waitUntil: 'domcontentloaded',
      timeout: 20000
    })
    await openComparePanel(page)
    await expect(page.locator('.compare-header-cell.product-cell')).toHaveCount(2, { timeout: 15000 })

    // 断言1: 差异单元格存在 (.data-cell.diff)
    //   2 个不同产品至少 oemNoDisplay 不同 → cellClass 返回 'diff' (PublicCompareView 第 288 行)
    const diffCells = page.locator('.data-cell.diff')
    await diffCells.first().waitFor({ timeout: 15000 })
    const diffCount = await diffCells.count()
    expect(diffCount).toBeGreaterThan(0)

    // 断言2: 差异单元格应用了高亮样式 (背景色非透明/非纯白)
    //   CSS: .data-cell.diff { background: var(--color-bg-diff); } 打印态为 #fffbe6 (黄底)
    const hasHighlight = await diffCells.first().evaluate((el) => {
      const bg = getComputedStyle(el).backgroundColor
      return bg !== 'rgba(0, 0, 0, 0)' && bg !== 'rgb(255, 255, 255)'
    })
    expect(hasHighlight).toBeTruthy()

    await page.screenshot({ path: 'test-results/real-search-5-diff.png', fullPage: true })
  })

  test('6. 对比页清空 → 空状态 + sessionStorage 清理', async ({ page }) => {
    expect(firstProductId).not.toBeNull()
    if (!secondProductId) {
      test.skip(true, '数据库中无足够产品数据 (需要至少 2 个不同产品), 跳过清空测试')
    }
    await injectZhLocale(page)

    await page.goto(`${BASE}/public/search?compare=${firstProductId},${secondProductId}`, {
      waitUntil: 'domcontentloaded',
      timeout: 20000
    })
    await openComparePanel(page)

    // 点击对比抽屉中的"清空对比"按钮 (清空列表 + sessionStorage + URL 参数)。
    const clearButtons = page.getByRole('button', { name: '清空对比', exact: true })
    await expect(clearButtons.last()).toBeVisible({ timeout: 10000 })
    // WHY DOM click: 清空操作会同步更新搜索列表和浮动条，避免 Playwright 等待长连接导航。
    await clearButtons.last().evaluate((element) => (element as HTMLElement).click())

    // 断言1: 对比表格为空，并显示已清空反馈。
    await expect(page.getByText('已清空对比')).toBeVisible({ timeout: 10000 })
    await expect(page.locator('.compare-grid')).toHaveCount(0)

    // 断言2: sessionStorage 中对比列表已清空 (safeRemoveItem 已移除 key)
    const stored = await page.evaluate(() => sessionStorage.getItem('sakurafilter_compare_ids'))
    expect(stored === null || stored === '[]').toBeTruthy()

    await page.screenshot({ path: 'test-results/real-search-6-clear.png', fullPage: true })
  })
})
