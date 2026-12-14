// 命中可见性审计 — 客户搜什么，结果里就必须能核对到什么
//
// WHY 需要这个用例 (2026-12-14 用户走查):
//   用户搜 PIUSI → 24 条结果，但卡片只显示产品名；点进详情，标题是 CIMTEK / LURO，
//   PIUSI 只出现在页面最底部的「替代 OEM」表格里 → 客户判定「这站没收录 PIUSI」并离开。
//   已有用例只断言 total>0，验证不了「命中项在结果里是否可见」—— 而这正是客户随手一点
//   就能发现、测试却漏掉的盲点。命中依据缺失属于真实的信任失效，不是文案问题。
//
// 覆盖两条真实操作链路:
//   1) 品牌搜索 → 卡片命中条 → 点进详情 → 横幅 + 表格里命中的那一行被标出
//   2) 高级搜索联想选中 → 自动搜索 → 卡片命中条（选中不搜索会让客户以为联想是假的）
//
// ⚠️ 需要「有真实数据的活栈」（与 machine-type-filter-audit 一致）:
//   BASE_URL=https://localhost npx playwright test tests/functional/search-match-visibility.spec.ts --project=chromium
import { test, expect } from '@playwright/test'

const BASE = process.env.BASE_URL || 'http://localhost:5175'

type Xref = { oemBrand?: string | null; oemNo3?: string | null }
type Hit = {
  oemNo1Display?: string
  oemList?: Xref[]
  crossReferenceCount?: number
  matches?: Array<{ field: string; value: string }>
}

/** 取一条真实产品，且用来搜索的品牌**不是**第一条交叉引用（生产上详情顶部取第一条）。 */
async function pickSearchSeed(request: import('@playwright/test').APIRequestContext) {
  const payloads = [
    { page: 1, pageSize: 30, machineCategory: 'construction' },
    { page: 1, pageSize: 30, machineCategory: 'agriculture' },
    { page: 1, pageSize: 30, q: 'filter' }
  ]
  for (const payload of payloads) {
    const res = await request.post(`${BASE}/api/public/oem-catalog/search`, { data: payload })
    if (res.status() !== 200) continue
    const body = await res.json()
    const target = (body.hits ?? []).find(
      (hit: Hit) => (hit.oemList?.length ?? 0) >= 2 && hit.oemList?.[1]?.oemBrand
    )
    if (!target) continue
    const first = String(target.oemList[0]?.oemBrand ?? '').toLowerCase()
    const second = String(target.oemList[1]?.oemBrand ?? '')
    if (!second || second.toLowerCase() === first) continue
    return { brand: second, product: String(target.oemNo1Display ?? '') }
  }
  return null
}

test('品牌命中的 OEM 必须在结果卡片与详情页可见', async ({ page, request }) => {
  const seed = await pickSearchSeed(request)
  expect(seed, '需要至少一条含 2 个以上交叉引用的产品（空数据不能记为通过）').toBeTruthy()
  const brand = seed!.brand

  await page.goto(`/search/aggregate?advanced=1&oemBrand=${encodeURIComponent(brand)}`)
  const cards = page.locator('[data-testid="aggregate-result-cards"] > div')
  await expect(cards.first(), `按品牌 "${brand}" 搜索应有结果`).toBeVisible({ timeout: 25000 })

  // 1) 卡片必须回填命中依据，且写的就是这个品牌（客户能逐字核对）
  const evidences = await page.locator('[data-testid="hit-match-evidence"]').allInnerTexts()
  expect(evidences.length, '每张结果卡片都必须有命中依据').toBeGreaterThan(0)
  for (const text of evidences) {
    expect(text.toLowerCase(), `卡片命中条应包含 "${brand}"，实际: ${text}`).toContain(brand.toLowerCase())
  }

  // 2) 详情页：横幅说明来路 + 表格里命中的那一行被标出
  await cards.first().click()
  const banner = page.locator('[data-testid="detail-match-banner"]')
  await expect(banner, '详情页顶部必须说明「你的查询命中了本条交叉引用」').toBeVisible({ timeout: 25000 })
  await expect(banner).toContainText(brand)
  expect(page.url(), '详情 URL 应携带查询上下文，刷新/分享后仍能复现').toContain('oemBrand=')

  const matchedRows = page.locator('[data-testid="xref-row-matched"]')
  await expect(matchedRows.first(), '替代 OEM 表格必须标出客户搜索的那一行').toBeVisible()
  // 命中的行必须置顶：客户搜什么，第一眼看到的就是那一条
  const firstRow = page.locator('[data-testid="xref-table"] tbody tr').first()
  await expect(firstRow).toContainText(brand)
})

test('联想选中候选后必须自动搜索，并标注候选来源字段', async ({ page, request }) => {
  // 找一个真实存在的前缀（typeahead 要求 ≥2 字符）
  const prefixes = ['PI', 'MA', 'BO']
  let prefix: string | null = null
  let expected: string | null = null
  for (const candidate of prefixes) {
    const res = await request.get(
      `${BASE}/api/public/oem-catalog/typeahead?field=oem-brand&q=${candidate}`
    )
    if (res.status() !== 200) continue
    const body = await res.json()
    const items: string[] = body.items ?? []
    if (items.length > 0) {
      prefix = candidate
      expected = items[0]
      break
    }
  }
  expect(prefix, '需要至少一个真实品牌前缀（空数据不能记为通过）').toBeTruthy()

  await page.goto('/search/aggregate?advanced=1')
  const input = page.locator('input[data-testid="adv-autocomplete-oemBrand"]')
  await input.click()
  await input.fill(prefix!)

  const options = page.locator('[data-testid="typeahead-option"]')
  await expect(options.first(), '输入品牌前缀后应出现联想候选').toBeVisible({ timeout: 25000 })
  // 候选必须标出它属于哪个字段，客户才知道点了会查什么
  await expect(options.first()).toContainText('OEM Brand')

  const optionText = (await options.first().innerText()).split('\n')[0].trim()
  expect(optionText.length).toBeGreaterThan(0)

  // 选中即搜：不需要再点搜索按钮（否则客户会认为联想没用）
  const searchRequest = page.waitForRequest(
    (req) =>
      req.url().includes('/api/public/oem-catalog/search') &&
      (req.postData() ?? '').includes(optionText),
    { timeout: 25000 }
  )
  await options.first().click()
  await searchRequest

  await expect(page.locator('[data-testid="hit-match-evidence"]').first()).toContainText(optionText, {
    ignoreCase: true
  })
})

// 2026-12-15 用户走查第 2 条: 「点类别进去，卡片显示 A/C Dryer In line filter，和之前显示不一样了？」
//   实际不是 bug（卡片两行 vs 详情一行拼接），但客户无法自行判断，只能怀疑站点渲染错乱。
//   把「卡片字段 = 详情字段」变成断言后，这类"看起来不一致"的改动会在门禁里直接暴露。
test('结果卡片与详情页的产品字段必须一致', async ({ page, request }) => {
  const res = await request.post(`${BASE}/api/public/oem-catalog/search`, {
    data: { q: 'filter', page: 1, pageSize: 20 }
  })
  expect(res.status()).toBe(200)
  const body = await res.json()
  const hits: Array<{ oemNo1Display?: string; productName1?: string; productName2?: string }> =
    (body.hits ?? []).filter((h: { productName1?: string }) => !!h.productName1).slice(0, 3)
  expect(hits.length, '需要至少 1 条带产品名的真实数据').toBeGreaterThan(0)

  await page.goto('/search/aggregate?q=filter')
  await expect(page.locator('[data-testid="card-oem"]').first()).toBeVisible({ timeout: 25000 })

  const norm = (v: string | null | undefined) => (v ?? '').replace(/\s+/g, ' ').trim()

  for (const hit of hits) {
    const code = norm(hit.oemNo1Display)
    if (!code) continue
    const card = page
      .locator('[role="link"]')
      .filter({ has: page.locator('[data-testid="card-oem"]', { hasText: code }) })
      .first()
    if ((await card.count()) === 0) continue // 该条不在当前页/被高亮切分，跳过而不是误判

    const cardName1 = norm(await card.locator('[data-testid="card-name1"]').innerText().catch(() => ''))
    const cardName2 = norm(await card.locator('[data-testid="card-name2"]').innerText().catch(() => ''))

    await card.click()
    await expect(page.locator('[data-testid="spec-product-name-1"]')).toBeVisible({ timeout: 25000 })
    const detailName1 = norm(await page.locator('[data-testid="spec-product-name-1"]').innerText())
    const detailName2 = norm(await page.locator('[data-testid="spec-product-name-2"]').innerText())

    expect(cardName1, `${code}: 卡片产品名 1 与详情不一致`).toBe(detailName1 === '—' ? '' : detailName1)
    expect(cardName2, `${code}: 卡片产品名 2 与详情不一致`).toBe(detailName2 === '—' ? '' : detailName2)

    await page.goBack()
    await expect(page.locator('[data-testid="card-oem"]').first()).toBeVisible({ timeout: 25000 })
  }
})
