// 机型类型过滤审计 — 目录里显示的机型类型点进去必须有结果
//
// WHY 需要这个用例 (2026-12-14 P0):
//   用户随手点公开搜索左侧目录的 "Crawler tractor 138", 右侧却是空白。
//   根因是后端参数归一化去掉空格 ("crawlertractor"), 而 SQL 列只 lower() 保留空格
//   ("crawler tractor"), 等值恒不成立 —— 450 个机型类型里 294 个含空格全部点开 0 条。
//   已有的 public-search-flow.spec.ts 7b 只 mock 了后端 (fulfill total:0) 并只覆盖单词类型
//   "Tractor", 既验证不了后端返回, 也覆盖不到带空格类型 —— 这正是用户能随手测出、测试却漏掉的盲点。
//   本用例走真实活栈, 对目录里带空格的机型类型逐一发搜索, 断言 total>0。
//
// ⚠️ 运行前置 (需要"有数据的活栈")
//   与 i18n-cjk-leak / ops-tab 等审计一致, 由 .github/workflows/frontend-audit-regression.yml
//   在自托管 perf 栈上 nightly + frontend/** push 自动执行。本地手动跑:
//     BASE_URL=https://localhost npx playwright test tests/functional/machine-type-filter-audit.spec.ts --project=chromium --reporter=line
//
// 设计约定: 抽样带空格类型控制调用量 (限流 300/min); 每条失败自带"类型名+期望+实际+诊断"。
import { test, expect, type APIRequestContext } from '@playwright/test'

const BASE = process.env.BASE_URL || 'http://localhost:5175'
const SAMPLE_LIMIT = 12

type CatalogType = { name: string; productCount?: number; modelCount?: number }
type CatalogCategory = { category: string; types?: CatalogType[] }

async function searchTotal(request: APIRequestContext, machineName: string): Promise<number> {
  const res = await request.post(`${BASE}/api/public/oem-catalog/search`, {
    data: { page: 1, pageSize: 1, machineName, machineCategory: undefined }
  })
  expect(res.status(), `机型类型 "${machineName}" 搜索应 200`).toBe(200)
  const body = await res.json()
  return Number(body.total ?? -1)
}

test('目录机型类型（含空格）点选后搜索必须返回数据', async ({ request }) => {
  // 1) 取真实目录数据
  const catalogRes = await request.get(`${BASE}/api/public/machine-brands/catalog`)
  expect(catalogRes.status(), '目录接口应 200').toBe(200)
  const catalog = (await catalogRes.json()) as { categories?: CatalogCategory[] }
  const allTypes: CatalogType[] = (catalog.categories ?? []).flatMap(c => c.types ?? [])
  expect(allTypes.length, '目录应至少有一个机型类型 (空数据不能记为通过)').toBeGreaterThan(0)

  // 2) 只取带空格的类型 —— 这正是被 bug 影响的集合
  const spaced = allTypes.filter(t => /\s/.test(t.name))
  expect(spaced.length, '生产目录应存在带空格机型类型 (若为 0 说明数据口径变了, 需人工确认)').toBeGreaterThan(0)

  // 3) 抽样验证 (按 productCount 降序优先, 覆盖最常被点的类型)
  const sample = [...spaced]
    .sort((a, b) => (b.productCount ?? 0) - (a.productCount ?? 0))
    .slice(0, SAMPLE_LIMIT)

  const failures: string[] = []
  for (const t of sample) {
    const total = await searchTotal(request, t.name)
    if (total <= 0) {
      failures.push(`"${t.name}": 期望 total>0, 实际 total=${total}`)
    }
  }
  expect(
    failures,
    `带空格机型类型点选后应返回数据。失败明细:\n${failures.join('\n')}\n` +
    `诊断: 若全部失败, 检查后端 machine_name 过滤的归一化口径 ` +
    `(列 regexp_replace(lower(col),'[^[:alnum:]]','','g') 必须与参数 NormalizeText 一致); ` +
    `若仅个别失败, 检查该类型 is_enabled / 是否有关联产品。`
  ).toEqual([])
})
