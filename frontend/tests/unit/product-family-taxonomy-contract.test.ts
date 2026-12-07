import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

const readSrc = (relativePath: string) =>
  fs.readFileSync(path.resolve(__dirname, '../../src', relativePath), 'utf8')
const readRepo = (relativePath: string) =>
  fs.readFileSync(path.resolve(__dirname, '../../../', relativePath), 'utf8')

// 10 个产品族的权威顺序 (迁移 057 的 sort_order 与前台快捷分类、后台下拉均按此排列)
const FAMILIES = [
  'hydraulic', 'air', 'fuel', 'oil', 'cabin',
  'separator', 'breather', 'process', 'accessory', 'others'
]

const sortedFamilies = (values: string[]) => [...values].sort().join(',')
const EXPECTED_SORTED = sortedFamilies(FAMILIES)

describe('产品族 (Type) 十类口径契约', () => {
  it('迁移 057 的映射种子只使用这 10 个产品族', () => {
    const sql = readRepo('backend/migrations/057_product_family_taxonomy.sql')
    const seedStart = sql.indexOf('INSERT INTO catalog.product_name_family')
    const seedEnd = sql.indexOf('ON CONFLICT (name) DO UPDATE')
    expect(seedStart).toBeGreaterThan(-1)
    expect(seedEnd).toBeGreaterThan(seedStart)

    const seed = sql.slice(seedStart, seedEnd)
    const families = [...seed.matchAll(/\('[^']*',\s*'([a-z]+)'\)/g)].map((m) => m[1])
    expect(families.length).toBeGreaterThan(700)
    expect(sortedFamilies([...new Set(families)])).toBe(EXPECTED_SORTED)
  })

  it('迁移 057 的派生优先级覆盖全部 10 个产品族', () => {
    const sql = readRepo('backend/migrations/057_product_family_taxonomy.sql')
    const fnStart = sql.indexOf('CREATE OR REPLACE FUNCTION catalog.refresh_product_families')
    const fnBody = sql.slice(fnStart, sql.indexOf('COMMENT ON FUNCTION catalog.refresh_product_families'))
    // 优先级 CASE 必须逐个列出，否则该族在产品同时命中多个名称时会被静默降级到 rk=10
    for (const fam of FAMILIES.filter((f) => f !== 'others')) {
      expect(fnBody).toContain(`WHEN '${fam}'`)
    }
  })

  it('后台类型字典页的固定分类与迁移一致', () => {
    const view = readSrc('views/admin/AdminTypesView.vue')
    const match = view.match(/const FIXED_TYPES = \[([^\]]+)\]/)
    expect(match).not.toBeNull()
    const values = (match as RegExpMatchArray)[1]
      .split(',')
      .map((s) => s.trim().replace(/^'|'$/g, ''))
      .filter(Boolean)
    expect(values).toEqual(FAMILIES)
  })

  it('后台产品列表的类型筛选下拉提供全部 10 个分类', () => {
    const view = readSrc('views/admin/AdminProductsView.vue')
    const start = view.indexOf("filter_by_type")
    const block = view.slice(start, view.indexOf('</el-select>', start))
    const values = [...block.matchAll(/<el-option\s+label="([a-z]+)"\s+value="([a-z]+)"/g)].map((m) => m[2])
    expect(sortedFamilies(values)).toBe(EXPECTED_SORTED)
    // label 与 value 必须同为短码，否则会把展示名当过滤值发给后端（2026-10-01 曾因此恒 0 结果）
    for (const m of block.matchAll(/<el-option\s+label="([a-z]+)"\s+value="([a-z]+)"/g)) {
      expect(m[1]).toBe(m[2])
    }
  })

  it('前台快捷分类、卡片缩写与分类标签都覆盖 10 个产品族', () => {
    const view = readSrc('views/public/AggregateSearchView.vue')

    const quickStart = view.indexOf('const quickProductTypes = [')
    const quick = view.slice(quickStart, view.indexOf('] as const', quickStart))
    const quickValues = [...quick.matchAll(/\{\s*value:\s*'([a-z]+)'/g)].map((m) => m[1])
    expect(sortedFamilies(quickValues)).toBe(EXPECTED_SORTED)

    const abbrevStart = view.indexOf('const TYPE_ABBREV')
    const abbrev = view.slice(abbrevStart, view.indexOf('}', abbrevStart))
    const labelStart = view.indexOf('const TYPE_LABEL')
    const labels = view.slice(labelStart, view.indexOf('}', labelStart))
    for (const fam of FAMILIES) {
      // 缺任一键都会让卡片退化成 "OTHR"/裸短码，属于用户可见的体验回退
      expect(abbrev).toContain(`${fam}:`)
      expect(labels).toContain(`${fam}:`)
    }
  })

  it('中英文帮助文案都列出 10 个产品族', () => {
    const expected = FAMILIES.join(' / ')
    for (const locale of ['i18n/locales/zh-CN.ts', 'i18n/locales/en-US.ts']) {
      const source = readSrc(locale)
      expect(source).toContain(expected)
      // 旧的 6 类文案不得残留
      expect(source).not.toContain('air / oil / fuel / hydraulic / cabin / others')
    }
  })
})

// ===== 059: 三级派生的兜底链路契约 =====
describe('产品族三级派生的兜底链路 (迁移 059)', () => {
  const mig059 = () => readRepo('backend/migrations/059_product_family_prefix_consensus.sql')

  it('名称表把 others 当"无结论"往下传, 不能短路前缀兜底', () => {
    const sql = mig059()
    // WHY: 057 把 "filter"/"complete filter" 显式裁决为 others。若它以 'others' 返回,
    //   会短路掉后续的前缀共识 pass —— 这正是试跑时 6 条 SH 53xxx 未被救回的原因。
    expect(sql).toMatch(/NULLIF\(\s*t\.family\s*,\s*'others'\s*\)/)
    expect(sql).toMatch(/NULLIF\(\s*catalog\.product_family_of\(d\.nm\)\s*,\s*'others'\s*\)/)
  })

  it('前缀共识只把名称/正则已建立的产品当样本, 避免判断自我强化', () => {
    expect(mig059()).toMatch(/product_family_source\s+IS\s+DISTINCT\s+FROM\s+'prefix'/)
  })

  it('前缀共识阈值锁定为 90% 一致 + 样本 30 (小样本前缀必须排除)', () => {
    const sql = mig059()
    expect(sql).toMatch(/dom_pct\s*>=\s*90/)
    expect(sql).toMatch(/sample\s*>=\s*30/)
  })

  it('分类依据写入 source 列, 四种取值都有落点', () => {
    const sql = mig059()
    for (const src of ["'name_table'", "'regex'", "'prefix'", "'unclassified'"]) {
      expect(sql).toContain(src)
    }
    expect(sql).toMatch(/ADD COLUMN IF NOT EXISTS product_family_source/)
  })

  it('后台可观测到分类依据与待裁决清单', () => {
    const endpoints = readRepo('backend/src/SakuraFilter.Api/Endpoints/DictionaryEndpoints.cs')
    expect(endpoints).toContain('/family-summary')
    expect(endpoints).toContain('/unclassified')
    // 前端面板必须留着 data-testid, 否则 e2e 无法定位
    expect(readSrc('views/admin/AdminTypesView.vue')).toContain('unclassified-table')
  })
})
