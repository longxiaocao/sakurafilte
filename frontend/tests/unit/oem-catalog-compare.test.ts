import { describe, expect, it } from 'vitest'
import { orderCatalogCompareItems } from '@/utils/oemCatalogCompare'
import type { OemCatalogCompareItem } from '@/api/types'

describe('OEM 目录批量对比结果映射', () => {
  it('去除空格但保留 OEM 编号中的连字符和斜线并保留用户顺序', () => {
    const selected = ['6IOA 35/6', 'AB-120']
    const returned = [
      { oemNo1: 'AB-120', oemNo1Display: 'AB-120' },
      { oemNo1: '6IOA35/6', oemNo1Display: '6IOA 35/6' }
    ] as OemCatalogCompareItem[]

    expect(orderCatalogCompareItems(selected, returned).map((item) => item.oemNo1Display))
      .toEqual(['6IOA 35/6', 'AB-120'])
  })

  it('不会把标点不同的 OEM 编号映射成同一产品', () => {
    const selected = ['AB-120']
    const returned = [
      { oemNo1: 'AB/120', oemNo1Display: 'AB/120' }
    ] as OemCatalogCompareItem[]

    expect(orderCatalogCompareItems(selected, returned)).toEqual([])
  })
})
