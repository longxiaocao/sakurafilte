// ============================================================================
// SakuraFilter 真实搜索 → 产品详情 → 加入对比 → 对比抽屉 → 持久化 E2E
// ============================================================================
//
// ADR #100 (两套路径收敛): 全站对比统一 catalog (OEM NO 1) 集合 —
//   legacy 数字 id 对比 (?compare=、/api/public/compare、sakurafilter_compare_ids) 已移除。
//
// 覆盖核心用户路径 (6 个用例, test.describe.serial 串联, 前一个失败后续跳过):
//   1. 聚合搜索真实 OEM 编号 → 结果卡片 + OEM 信息验证
//   2. 点击搜索结果 → SEO 详情页 URL 格式验证 (/seo/:oem)
//   3. 详情页"加入对比" → catalog 对比集合 (sessionStorage) → /public/search 摘要条 → 对比抽屉 1 列
//   4. 对比抽屉加载 → 刷新后顺序持久化 (sessionStorage: sakurafilter_catalog_compare_oem1)
//   5. 对比页差异高亮 (.data-cell.diff 背景色)
//   6. 对比页清空 → 空状态 + sessionStorage 清理
//
// 前置条件:
//   - 前端 dev server 运行在 http://localhost:5175 (或 BASE_URL 环境变量)
//   - 后端 API 可用: /api/public/oem-catalog/search (catalog 对比数据源)
//   - test-results/ 目录可写 (Playwright 默认 outputDir)
// ============================================================================

import { test, expect, type Page } from '@playwright/test'

// 与 useCompareStore.ts 的 CATALOG_COMPARE_STORAGE_KEY 保持一致 (字面量, 避免 e2e 环境加载 src 模块单例)
const CATALOG_KEY = 'sakurafilter_catalog_compare_oem1'

const BASE = process.env.BASE_URL || 'http://localhost:5175'

// 复用现有模式 (public-search-flow.spec.ts v30-22 修复):
//   Playwright chromium 默认 en-US, 按钮文案变 "Search" 导致 getByRole 找不到;
//   注入 zh-CN locale 强制中文文案。
async function injectZhLocale(page: Page) {
  await page.addInitScript(() => {
    localStorage.setItem('sakura_locale', 'zh-CN')
  })
}

// 预置 catalog 对比集合 (sessionStorage, store 模块加载时自动恢复)。
//   WHY 直接预置而非逐个 UI 点击: 用例 4/5/6 需要 ≥2 列对比, OEM 编号取自公开搜索端点,
//   预置后打开 /public/search 由 store 恢复 — 与用户从详情页逐个加入后的状态完全一致。
async function seedCatalogCompare(page: Page, oemNo1List: string[]) {
  await page.addInitScript((keys) => {
    sessionStorage.setItem('sakurafilter_catalog_compare_oem1', JSON.stringify(keys))
  }, oemNo1List)
}
// 通过公开 catalog 搜索端点取 N 个不同产品的 OEM NO 1 显示值
async function pickCatalogOems(page: Page, count: number): Promise<string[]> {
  const resp = await page.request.post(`${BASE}/api/public/oem-catalog/search`, {
    data: { page: 1, pageSize: 20 },
    timeout: 15000
  })
  expect(resp.ok(), '公开 catalog 搜索端点应可用').toBeTruthy()
  const body = await resp.json()
  const hits: Array<{ oemNo1Display?: string }> = body.hits || []
  const oems: string[] = []
  for (const hit of hits) {
    const oem = hit.oemNo1Display
    if (oem && !oems.includes(oem)) oems.push(oem)
    if (oems.length >= count) break
  }
  return oems
}

// 当前公开搜索页默认只显示对比浮动条，点击"查看对比"后才挂载对比表格。
async function openComparePanel(page: Page): Promise<void> {
  // 页面同时可能有摘要条和结果区两个"查看对比"按钮；明确使用摘要条入口，
  // 避免 WebKit 下按 DOM 顺序点击到结果区按钮后未打开全局抽屉。
  const summary = page.getByTestId('compare-summary-bar')
  const viewBtn = summary.getByRole('button', { name: '查看对比', exact: true })
  await viewBtn.waitFor({ state: 'visible', timeout: 10000 })
  await viewBtn.click()
  const compareDrawer = page.locator('[role="dialog"][aria-label^="OEM 目录对比"]')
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

test.describe.serial('真实搜索→详情→目录对比→持久化 E2E (catalog 统一口径)', () => {
  // 跨用例共享 (serial 串联)
  let firstOem: string | null = null
  let secondOem: string | null = null

  test('1. 聚合搜索真实 OEM 编号 → 结果卡片 + OEM 信息', async ({ page }) => {
    await injectZhLocale(page)
    // SSE 持续连接导致 networkidle 永不触发, 用 domcontentloaded (与现有 e2e 一致)
    await page.goto(`${BASE}/search`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await page.getByRole('heading', { name: '聚合搜索', exact: true }).waitFor({ timeout: 10000 })

    const searchInput = page.getByPlaceholder('输入关键词 (产品名 / OEM / 机型 / 品牌)')
    await searchInput.waitFor({ timeout: 10000 })
    await searchInput.fill(process.env.E2E_SEARCH_TERM || 'SH56212')

    // i18n 注入 zh-CN 后按钮文案是"搜索", exact 匹配避免匹配"产品搜索"导航按钮
    const searchBtn = page.getByRole('button', { name: '搜索', exact: true })
    await searchBtn.click()

    // 断言1: 结果卡片出现。无图片产品使用占位块，因此按可点击卡片定位。
    await page.locator('div[role="link"]').first().waitFor({ timeout: 15000 })
    const cardCount = await page.locator('div[role="link"]').count()
    // 断言2: 结果数量 > 0
    expect(cardCount).toBeGreaterThan(0)

    // 断言3: 元信息"共 N 条"出现 (total > 0)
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
    await page.getByPlaceholder('输入关键词 (产品名 / OEM / 机型 / 品牌)').fill(process.env.E2E_SEARCH_TERM || 'SH56212')
    await page.getByRole('button', { name: '搜索', exact: true }).click()
    await page.locator('div[role="link"]').first().waitFor({ timeout: 15000 })

    await clickFirstCardAndWaitSeo(page)

    // 断言1: URL 为 /seo/:oem 格式 (V2 Task 4.4 SEO URL — 统一 SPA 详情)
    await expect(page).toHaveURL(/\/seo\/[^/]+/)

    // 断言2: 详情页有产品信息 (h1 产品名渲染, 说明 data 加载成功; SSR/SPA 均有 h1)
    await page.locator('h1').first().waitFor({ timeout: 15000 })
    const h1Text = (await page.locator('h1').first().innerText()).trim()
    expect(h1Text.length).toBeGreaterThan(0)

    await page.screenshot({ path: 'test-results/real-search-2-detail.png', fullPage: true })
  })

  test('3. 详情页"加入对比" → catalog 对比集合 + 摘要条 + 抽屉 1 列', async ({ page }) => {
    await injectZhLocale(page)
    await page.goto(`${BASE}/search`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await page.getByPlaceholder('输入关键词 (产品名 / OEM / 机型 / 品牌)').fill(process.env.E2E_SEARCH_TERM || 'SH56212')
    await page.getByRole('button', { name: '搜索', exact: true }).click()
    await page.locator('div[role="link"]').first().waitFor({ timeout: 15000 })

    await clickFirstCardAndWaitSeo(page)
    await page.locator('h1').first().waitFor({ timeout: 15000 })

    // 详情页"加入对比"按钮 (SSR: CompareApp.compare-btn; SPA: el-button; 文案均为"加入对比")
    //   ADR #100: 点击写入 catalog 对比集合 (sessionStorage 持久化), 不再跳 /compare?ids=
    const compareBtn = page.getByRole('button', { name: '加入对比', exact: true })
    await compareBtn.waitFor({ timeout: 15000 })
    await compareBtn.click()

    // 断言1: catalog 对比集合已写入 sessionStorage (store 持久化即时生效)
    const stored = await page.evaluate((k) => sessionStorage.getItem(k), CATALOG_KEY)
    expect(stored).not.toBeNull()
    const keys: string[] = JSON.parse(stored as string)
    expect(keys.length).toBeGreaterThanOrEqual(1)
    firstOem = keys[0]

    // 断言2: 打开 /public/search, 摘要条显示 1/6, 打开抽屉见 1 列
    await page.goto(`${BASE}/public/search`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await openComparePanel(page)
    await expect(page.locator('.compare-header-cell.product-cell')).toHaveCount(1, { timeout: 15000 })

    await page.screenshot({ path: 'test-results/real-search-3-compare.png', fullPage: true })
  })

  test('4. 对比抽屉加载 → 刷新后顺序持久化', async ({ page }) => {
    const oems = await pickCatalogOems(page, 2)
    if (oems.length < 2) {
      test.skip(true, '目录中无足够产品数据 (需要至少 2 个不同产品), 跳过对比持久化测试')
    }
    ;[firstOem, secondOem] = oems
    await injectZhLocale(page)
    await seedCatalogCompare(page, oems)

    await page.goto(`${BASE}/public/search`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await openComparePanel(page)
    await expect(page.locator('.compare-header-cell.product-cell')).toHaveCount(2, { timeout: 15000 })

    const beforeSwap = await getColumnOrder(page)
    expect(beforeSwap.length).toBe(2)

    // 刷新页面，验证 sessionStorage 持久化生效。
    await page.reload({ waitUntil: 'domcontentloaded', timeout: 20000 })
    await openComparePanel(page)
    await expect(page.locator('.compare-header-cell.product-cell')).toHaveCount(2, { timeout: 15000 })

    const afterReload = await getColumnOrder(page)
    // 断言1: 刷新后列顺序与刷新前一致。
    expect(afterReload).toEqual(beforeSwap)

    // 断言2: sessionStorage 已持久化对比顺序 (key: sakurafilter_catalog_compare_oem1)
    const stored = await page.evaluate((k) => sessionStorage.getItem(k), CATALOG_KEY)
    expect(stored).not.toBeNull()
    const storedKeys: string[] = JSON.parse(stored as string)
    expect(storedKeys).toEqual(oems)

    await page.screenshot({ path: 'test-results/real-search-4-persist.png', fullPage: true })
  })

  test('5. 对比抽屉差异高亮验证', async ({ page }) => {
    if (!firstOem || !secondOem) {
      test.skip(true, '前置 serial 用例未执行 (OEM 未就绪), 跳过')
    }
    await injectZhLocale(page)
    await seedCatalogCompare(page, [firstOem!, secondOem!])

    await page.goto(`${BASE}/public/search`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await openComparePanel(page)
    await expect(page.locator('.compare-header-cell.product-cell')).toHaveCount(2, { timeout: 15000 })

    // 断言1: 差异单元格存在 (.data-cell.diff)
    //   2 个不同产品至少 oemNoDisplay 不同 → cellClass 返回 'diff'
    const diffCells = page.locator('.data-cell.diff')
    await diffCells.first().waitFor({ timeout: 15000 })
    const diffCount = await diffCells.count()
    expect(diffCount).toBeGreaterThan(0)

    // 断言2: 差异单元格应用了高亮样式 (背景色非透明/非纯白)
    const hasHighlight = await diffCells.first().evaluate((el) => {
      const bg = getComputedStyle(el).backgroundColor
      return bg !== 'rgba(0, 0, 0, 0)' && bg !== 'rgb(255, 255, 255)'
    })
    expect(hasHighlight).toBeTruthy()

    await page.screenshot({ path: 'test-results/real-search-5-diff.png', fullPage: true })
  })

  test('6. 对比抽屉清空 → 空状态 + sessionStorage 清理', async ({ page }) => {
    if (!firstOem || !secondOem) {
      test.skip(true, '前置 serial 用例未执行 (OEM 未就绪), 跳过清空测试')
    }
    await injectZhLocale(page)
    await seedCatalogCompare(page, [firstOem!, secondOem!])

    await page.goto(`${BASE}/public/search`, { waitUntil: 'domcontentloaded', timeout: 20000 })
    await openComparePanel(page)

    // 点击对比抽屉中的"清空对比"按钮 (清空列表 + sessionStorage)。
    const clearButtons = page.getByRole('button', { name: '清空对比', exact: true })
    await expect(clearButtons.last()).toBeVisible({ timeout: 10000 })
    // WHY DOM click: 清空操作会同步更新搜索列表和浮动条，避免 Playwright 等待长连接导航。
    await clearButtons.last().evaluate((element) => (element as HTMLElement).click())

    // 断言1: 对比表格为空，并显示已清空反馈。
    await expect(page.getByText('已清空对比')).toBeVisible({ timeout: 10000 })
    await expect(page.locator('.compare-grid')).toHaveCount(0)

    // 断言2: sessionStorage 中目录对比列表已清空
    const stored = await page.evaluate((k) => sessionStorage.getItem(k), CATALOG_KEY)
    expect(stored === null || stored === '[]').toBeTruthy()

    await page.screenshot({ path: 'test-results/real-search-6-clear.png', fullPage: true })
  })
})

// 获取对比页当前列顺序 (表头 .product-cell 内 a 标签文本 = oemNoDisplay)
async function getColumnOrder(page: Page): Promise<string[]> {
  return page.locator('.product-cell a').allInnerTexts()
}
