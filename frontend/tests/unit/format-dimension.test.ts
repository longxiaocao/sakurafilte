import { describe, expect, it } from 'vitest'
import { formatDimensionMm } from '@/utils/format-dimension'

describe('尺寸显示格式', () => {
  it('无值时显示明确空状态，不能留白', () => {
    // 覆盖: AC-4 无值字段显示明确空状态
    expect(formatDimensionMm(null)).toBe('—')
    expect(formatDimensionMm(undefined)).toBe('—')
  })

  it('有值时带毫米单位', () => {
    // 覆盖: AC-4 尺寸列单位与显示格式
    expect(formatDimensionMm(432)).toBe('432 mm')
    expect(formatDimensionMm(97.5)).toBe('97.5 mm')
    // 0 是有效测量值，不能当作空值
    expect(formatDimensionMm(0)).toBe('0 mm')
  })
})
