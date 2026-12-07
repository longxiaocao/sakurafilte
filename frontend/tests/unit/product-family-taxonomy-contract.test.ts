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
