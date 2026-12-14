import { describe, expect, it } from 'vitest'
import { buildHeroSubtitle } from '@/utils/product-hero-subtitle'

describe('详情页副标题拼装', () => {
  it('有产品名时只拼 OEM 2 与 OEM 编号', () => {
    expect(
      buildHeroSubtitle({ productName1: 'Pump', productName2: 'accessory', oem2: 'ALGI', oemNoDisplay: '000312000' })
    ).toBe('ALGI · 000312000')
  })

  it('OEM 2 为空时不能留前置破折号（12-14 生产实测缺陷）', () => {
    expect(buildHeroSubtitle({ productName1: 'Pump', oem2: null, oemNoDisplay: '000312000' })).toBe('000312000')
    expect(buildHeroSubtitle({ productName1: 'Pump', oem2: '  ', oemNoDisplay: '000312000' })).toBe('000312000')
  })

  it('无产品名时用 OEM 2 / 类型 / 编号依次补齐', () => {
    expect(buildHeroSubtitle({ productName1: '', oem2: 'ALGI', type: 'accessory', oemNoDisplay: 'X1' })).toBe(
      'ALGI · accessory · X1'
    )
  })

  it('相邻重复段去重（编号同时出现在 oem2 与 oemNoDisplay 时不重复展示）', () => {
    expect(buildHeroSubtitle({ productName1: 'Pump', oem2: 'X1', oemNoDisplay: 'X1' })).toBe('X1')
  })

  it('全部为空返回单一占位符，而不是拼接出的空串或破折号串', () => {
    expect(buildHeroSubtitle({ productName1: 'Pump', oem2: null, oemNoDisplay: null })).toBe('—')
    expect(buildHeroSubtitle(null)).toBe('—')
    expect(buildHeroSubtitle({})).toBe('—')
  })

  it('值内多余空白折叠，避免同一含义显示成两种样子', () => {
    expect(buildHeroSubtitle({ productName1: 'Pump', oem2: '  ALGI  FILTERS ', oemNoDisplay: '000312000' })).toBe(
      'ALGI FILTERS · 000312000'
    )
  })
})
