// 联想 ↔ 搜索一致性审计 — 联想给出什么，按同一个值搜索就必须能搜到
//
// WHY 需要这个用例 (2026-12-14 用户走查):
//   用户在 OEM Brand 输入 `99`，联想出现 `UMWELT TECHNIK 99`，点搜索却"什么都没有"。
//   根因不是数据缺失，而是联想查 `typeahead_dict` 字典表、搜索查 `catalog.oem_cross_references`
//   明细表，两个数据源之间没有任何回归防线 —— 字典里有、明细里对不上时，客户看到的就是
//   "站点的联想是假的"。这是客户随手一点就能发现、而"total>0"式断言永远漏掉的一类缺陷。
//
// 覆盖：8 个高级字段中实际可用的 7 个（oemNo2 前端已禁用联想，故跳过）
//   每个字段取真实候选 → 用该字段搜索 → 断言 total > 0
//
// ⚠️ 需要「有真实数据的活栈」:
//   BASE_URL=https://localhost npx playwright test tests/functional/typeahead-search-consistency.spec.ts --project=chromium
import { test, expect } from '@playwright/test'

const BASE = process.env.BASE_URL || 'http://localhost:5175'

const FIELDS: Array<[typeaheadField: string, searchKey: string]> = [
  ['oem-brand', 'oemBrand'],
  ['oem-no3', 'oemNo3'],
  ['machine-brand', 'machineBrand'],
  ['machine-model', 'machineModel'],
  ['model-name', 'modelName'],
  ['engine-brand', 'engineBrand'],
  ['engine-type', 'engineType']
]

const SEEDS = ['PI', 'DA', 'fi', 'HE', 'MO', 'TR']
const PER_FIELD = 3

test('联想候选必须都能按其字段搜索到结果', async ({ request }) => {
  const misses: string[] = []
  let sampled = 0

  for (const [typeaheadField, searchKey] of FIELDS) {
    const candidates = new Set<string>()
    for (const seed of SEEDS) {
      if (candidates.size >= PER_FIELD) break
      const res = await request.get(
        `${BASE}/api/public/oem-catalog/typeahead?field=${typeaheadField}&q=${seed}&limit=20`
      )
      if (res.status() !== 200) continue
      const body = await res.json()
      for (const item of body.items ?? []) {
        if (typeof item === 'string' && item.trim().length >= 2) candidates.add(item.trim())
        if (candidates.size >= PER_FIELD) break
      }
    }

    for (const value of candidates) {
      sampled++
      const res = await request.post(`${BASE}/api/public/oem-catalog/search`, {
        data: { [searchKey]: value, page: 1, pageSize: 1 }
      })
      expect(res.status(), `${typeaheadField} 搜索 "${value}" HTTP 异常`).toBe(200)
      const body = await res.json()
      if (!body.total) {
        // 复核：该值此刻确实还在联想结果里 → 属于真实的「联想有、搜索无」
        const check = await request.get(
          `${BASE}/api/public/oem-catalog/typeahead?field=${typeaheadField}&q=${encodeURIComponent(value)}&limit=20`
        )
        const stillListed =
          check.status() === 200 && ((await check.json()).items ?? []).includes(value)
        misses.push(`${typeaheadField}="${value}"${stillListed ? ' (仍在联想结果中)' : ' (已不在联想结果，可能刚被 ETL 更新)'}`)
      }
    }
  }

  expect(sampled, '至少需要覆盖到真实候选，否则用例等于没跑').toBeGreaterThan(0)
  expect(
    misses,
    `以下联想候选按同一字段搜索返回 0 条 —— 客户会认为联想是假的：\n${misses.join('\n')}`
  ).toEqual([])
})

// 脏 engine_brand 不得出现在客户联想 (2026-12-17 上游清洗回归门禁)
//   客户源 Excel "Engine brand" 列曾混入 ISO 日期/排放标准/发动机型号错位值,
//   经 ETL 进入 typeahead_dict 后客户输入前缀就会看到假品牌。ETL 已加 SanitizeEngineBrand
//   拦截, 此断言确保历史脏值不会因重导/回填再次出现在 engine-brand 联想里。
test('engine-brand 联想不得包含已知非品牌脏值', async ({ request }) => {
  const DIRTY = ['2024-01-01', '97/68 Ec', '0Hv', '2.7T', '404J-E22T', '49 Awf', '4Jj1-Tc']
  const leaked: string[] = []
  for (const value of DIRTY) {
    const res = await request.get(
      `${BASE}/api/public/oem-catalog/typeahead?field=engine-brand&q=${encodeURIComponent(value)}&limit=50`
    )
    if (res.status() !== 200) continue
    const body = await res.json()
    const items: string[] = (body.items ?? []).filter((x: unknown) => typeof x === 'string')
    if (items.some((x) => x.toLowerCase() === value.toLowerCase())) leaked.push(value)
  }
  expect(leaked, `engine-brand 联想泄露了非品牌脏值: ${leaked.join(', ')}`).toEqual([])
})
