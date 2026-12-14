import { describe, expect, it } from 'vitest'
import {
  collectLocalMatches,
  describeQueryContext,
  hasQueryContext,
  matchCrossReference,
  matchMachineApplication,
  normalizeLoose,
  normalizeQueryContext,
  toQueryParams
} from '@/utils/search-match'

// 2026-12-14 用户体验回归: 客户搜 PIUSI，结果与详情里必须能看到 PIUSI。
// 这一层的口径必须与后端 PublicOemCatalogEndpoints.NormalizeLoose 完全一致，
// 否则会出现「联想有、搜索无」这类前后端口径错位。

describe('normalizeLoose', () => {
  it('去空格/连字符/点号并小写，与后端同口径', () => {
    expect(normalizeLoose('Crawler tractor')).toBe('crawlertractor')
    expect(normalizeLoose('CRAWLER-TRACTOR')).toBe('crawlertractor')
    expect(normalizeLoose('UMWELT TECHNIK 99')).toBe('umwelttechnik99')
    expect(normalizeLoose('SL 81322/1')).toBe('sl813221')
  })

  it('保留 Unicode 字母数字（中文品牌名不能被吃掉）', () => {
    expect(normalizeLoose('油滤 100')).toBe('油滤100')
  })

  it('空值返回空串', () => {
    expect(normalizeLoose(undefined)).toBe('')
    expect(normalizeLoose(null)).toBe('')
    expect(normalizeLoose('  ')).toBe('')
  })
})

describe('normalizeQueryContext', () => {
  it('只保留非空字段，忽略无关参数', () => {
    const context = normalizeQueryContext({
      q: ' PIUSI ',
      oemBrand: '',
      oemNo3: '011698000',
      machineBrand: '   ',
      page: '2',
      foo: 'bar'
    })
    expect(context).toEqual({ q: 'PIUSI', oemNo3: '011698000' })
  })

  it('兼容 vue-router 的同名多值数组', () => {
    expect(normalizeQueryContext({ q: ['', 'CAT 320D'] }).q).toBe('CAT 320D')
  })

  it('空上下文不触发任何命中提示', () => {
    expect(hasQueryContext(normalizeQueryContext({}))).toBe(false)
    expect(hasQueryContext(normalizeQueryContext({ page: '2' }))).toBe(false)
    expect(hasQueryContext(normalizeQueryContext({ q: 'PIUSI' }))).toBe(true)
  })
})

describe('matchCrossReference', () => {
  const refs = [
    { oemBrand: 'CIMTEK', oemNo3: '011698000' },
    { oemBrand: 'PIUSI', oemNo3: 'PIUSI-7788' }
  ]

  it('按 OEM Brand 字段命中非首条引用（生产真实场景）', () => {
    const match = matchCrossReference({ oemBrand: 'PIUSI' }, refs[1])
    expect(match).toEqual({ field: 'oemBrand', label: 'OEM Brand', value: 'PIUSI', query: 'PIUSI' })
  })

  it('关键词命中也回填，大小写与空格不敏感', () => {
    const match = matchCrossReference({ q: 'piusi-7788' }, refs[1])
    expect(match?.field).toBe('oemNo3')
    expect(match?.value).toBe('PIUSI-7788')
  })

  it('不命中时返回 null（不允许编造命中依据）', () => {
    expect(matchCrossReference({ oemBrand: 'BOSCH' }, refs[0])).toBeNull()
    expect(matchCrossReference({}, refs[0])).toBeNull()
    expect(matchCrossReference(null, refs[0])).toBeNull()
  })

  it('字段筛选优先于关键词', () => {
    const match = matchCrossReference({ oemBrand: 'CIMTEK', q: '011698000' }, refs[0])
    expect(match?.field).toBe('oemBrand')
  })
})

describe('matchMachineApplication', () => {
  const app = {
    machineBrand: 'Caterpillar',
    machineModel: '320D',
    modelName: 'Excavator',
    engineBrand: 'CAT',
    engineType: 'C7.1'
  }

  it('机型字段命中', () => {
    expect(matchMachineApplication({ machineBrand: 'caterpillar' }, app)?.value).toBe('Caterpillar')
    expect(matchMachineApplication({ engineType: 'C7.1' }, app)?.field).toBe('engineType')
  })

  it('关键词命中机型字段', () => {
    expect(matchMachineApplication({ q: '320d' }, app)?.label).toBe('Machine Model')
  })

  it('无命中返回 null', () => {
    expect(matchMachineApplication({ machineBrand: 'JCB' }, app)).toBeNull()
  })
})

describe('collectLocalMatches', () => {
  const hit = {
    oemNo1Display: 'N 06000400 SA',
    productName1: 'Air Filter',
    oemList: [
      { oemBrand: 'UMWELT TECHNIK 99', oemNo3: 'AIR SEPARATEUR' },
      { oemBrand: 'PIUSI', oemNo3: '011698000' }
    ],
    machineList: [{ machineBrand: 'Caterpillar', machineModel: '320D' }]
  }

  it('旧 API 降级时本地兜底仍能给出命中品牌', () => {
    const matches = collectLocalMatches({ oemBrand: 'PIUSI' }, hit)
    expect(matches).toHaveLength(1)
    expect(matches[0]).toMatchObject({ field: 'oemBrand', value: 'PIUSI' })
  })

  it('关键词命中多个字段时按后端同序返回且不重复', () => {
    const matches = collectLocalMatches({ q: '99' }, hit)
    const fields = matches.map((item) => item.field)
    expect(fields).toContain('oemBrand')
    expect(new Set(matches.map((item) => `${item.field}:${item.value}`)).size).toBe(matches.length)
    expect(matches.length).toBeLessThanOrEqual(3)
  })

  it('无上下文时不产出任何命中（避免凭空出现标签）', () => {
    expect(collectLocalMatches({}, hit)).toEqual([])
    expect(collectLocalMatches(null, hit)).toEqual([])
  })
})

describe('describeQueryContext / toQueryParams', () => {
  it('优先展示全局关键词', () => {
    expect(describeQueryContext({ q: 'PIUSI', oemBrand: 'PIUSI' })).toBe('PIUSI')
  })

  it('无关键词时列出字段筛选', () => {
    expect(describeQueryContext({ oemBrand: 'PIUSI', oemNo3: '011698000' }))
      .toBe('OEM Brand: PIUSI · OEM 3: 011698000')
  })

  it('跳详情只携带非空上下文，URL 不产生噪音', () => {
    expect(toQueryParams({ q: 'PIUSI', oemBrand: '', machineBrand: undefined })).toEqual({ q: 'PIUSI' })
    expect(toQueryParams(null)).toEqual({})
  })
})
