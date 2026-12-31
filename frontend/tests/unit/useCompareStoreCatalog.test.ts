import { beforeEach, describe, expect, it, vi } from 'vitest'

const { compareLegacy, compareCatalog } = vi.hoisted(() => ({
  compareLegacy: vi.fn(),
  compareCatalog: vi.fn()
}))

vi.mock('@/api', () => ({
  publicCompareApi: { compare: compareLegacy },
  publicOemCatalogCompareApi: { compare: compareCatalog }
}))

vi.mock('element-plus', () => ({
  ElMessage: { error: vi.fn(), info: vi.fn(), success: vi.fn(), warning: vi.fn() }
}))

import { useCompareStore } from '@/composables/useCompareStore'

describe('useCompareStore 新旧目录比较身份隔离', () => {
  beforeEach(() => {
    const store = useCompareStore()
    store.clear()
    store.clearCatalog()
    sessionStorage.clear()
    compareLegacy.mockReset()
    compareCatalog.mockReset()
    compareLegacy.mockResolvedValue({ count: 0, items: [] })
    compareCatalog.mockResolvedValue({
      count: 1,
      items: [{
        catalogId: 8,
        oemNo1: 'SL5678',
        oemNo1Display: 'SL 5678',
        productName1: 'Catalog filter',
        type: 'Spin-on',
        crossReferences: [],
        machineApplications: []
      }]
    })
  })

  it('新旧目录各用各自身份和请求接口，彼此列表独立', async () => {
    const store = useCompareStore()

    store.add(8)
    store.addCatalog('SL 5678')
    expect(store.catalogState.oemNo1).toEqual(['SL 5678'])
    await vi.waitFor(() => expect(compareCatalog).toHaveBeenCalled())
    await vi.waitFor(() => expect(store.catalogState.products).toHaveLength(1))

    expect(compareCatalog).toHaveBeenCalledWith(['SL 5678'], expect.anything())
    expect(compareLegacy).toHaveBeenCalledWith([8], expect.anything())
    expect(store.state.ids).toEqual([8])
    expect(store.catalogState.oemNo1).toEqual(['SL 5678'])
    expect(store.catalogState.products[0]).toMatchObject({ id: 8, oemNoDisplay: 'SL 5678' })
  })

  it('被取消的旧请求结束时不提前关闭新目录请求的 loading', async () => {
    let rejectFirst!: (reason: unknown) => void
    let resolveSecond!: (value: unknown) => void
    compareCatalog
      .mockImplementationOnce(() => new Promise((_resolve, reject) => { rejectFirst = reject }))
      .mockImplementationOnce(() => new Promise((resolve) => { resolveSecond = resolve }))

    const store = useCompareStore()
    store.addCatalog('FIRST-1')
    store.addCatalog('SECOND-2')
    expect(store.catalogState.loading).toBe(true)

    rejectFirst(Object.assign(new Error('cancelled'), { code: 'ERR_CANCELED' }))
    await new Promise((resolve) => setTimeout(resolve, 0))
    expect(store.catalogState.loading).toBe(true)

    resolveSecond({ count: 2, items: [
      { catalogId: 1, oemNo1: 'FIRST1', oemNo1Display: 'FIRST-1', crossReferences: [], machineApplications: [], images: [] },
      { catalogId: 2, oemNo1: 'SECOND2', oemNo1Display: 'SECOND-2', crossReferences: [], machineApplications: [], images: [] }
    ] })
    await vi.waitFor(() => expect(store.catalogState.products).toHaveLength(2))
    expect(store.catalogState.loading).toBe(false)
  })

  it('旧目录请求晚到时不得把已移除产品写回比较列表', async () => {
    let resolveFirst!: (value: unknown) => void
    let resolveSecond!: (value: unknown) => void
    let resolveThird!: (value: unknown) => void
    compareCatalog
      .mockImplementationOnce(() => new Promise((resolve) => { resolveFirst = resolve }))
      .mockImplementationOnce(() => new Promise((resolve) => { resolveSecond = resolve }))
      .mockImplementationOnce(() => new Promise((resolve) => { resolveThird = resolve }))

    const product = (catalogId: number, oemNo1: string) => ({
      catalogId, oemNo1, oemNo1Display: oemNo1,
      crossReferences: [], machineApplications: [], images: []
    })
    const store = useCompareStore()
    store.addCatalog('FIRST-1')
    store.addCatalog('SECOND-2')

    resolveSecond({ count: 2, items: [product(1, 'FIRST-1'), product(2, 'SECOND-2')] })
    await vi.waitFor(() => expect(store.catalogState.products).toHaveLength(2))

    store.removeCatalog('FIRST-1')
    resolveThird({ count: 1, items: [product(2, 'SECOND-2')] })
    await vi.waitFor(() => expect(store.catalogState.products.map((item) => item.oemNoDisplay)).toEqual(['SECOND-2']))

    resolveFirst({ count: 1, items: [product(1, 'FIRST-1')] })
    await new Promise((resolve) => setTimeout(resolve, 0))
    expect(store.catalogState.products.map((item) => item.oemNoDisplay)).toEqual(['SECOND-2'])
  })

  it('目录对比映射接口返回的 OEM 2 与旁通/耐压/温度/包装字段（避免浮层显示「—」）', async () => {
    compareCatalog.mockResolvedValueOnce({
      count: 1,
      items: [{
        catalogId: 9,
        oemNo1: 'SL5678',
        oemNo1Display: 'SL 5678',
        productName1: 'Catalog filter',
        productName2: 'Second name',
        type: 'Spin-on',
        mr1: 'M123',
        oem2: 'ALT 5678',
        remark: 'compare remark',
        noCheckValves: 1,
        noBypassValves: 2,
        bypassValveLr: 1.5,
        bypassValveHr: 2.5,
        bypassPressure: 3,
        collapsePressureBar: 10,
        tempRange: '-30 - +100°C',
        qtyPerCarton: 10,
        weightKgs: 1.2,
        cartonLengthMm: 120,
        cartonWidthMm: 80,
        cartonHeightMm: 60,
        volumePerCartonM3: 0.576,
        d1Mm: 99,
        h1Mm: 423,
        crossReferences: [],
        machineApplications: []
      }]
    })

    const store = useCompareStore()
    store.addCatalog('SL 5678')
    await vi.waitFor(() => expect(store.catalogState.products).toHaveLength(1))

    expect(store.catalogState.products[0]).toMatchObject({
      oem2: 'ALT 5678',
      productName2: 'Second name',
      remark: 'compare remark',
      noCheckValves: 1,
      noBypassValves: 2,
      bypassValveLr: 1.5,
      bypassValveHr: 2.5,
      bypassPressure: 3,
      collapsePressureBar: 10,
      tempRange: '-30 - +100°C',
      qtyPerCarton: 10,
      weightKgs: 1.2,
      cartonLengthMm: 120,
      cartonWidthMm: 80,
      cartonHeightMm: 60,
      volumePerCartonM3: 0.576,
      d1Mm: 99,
      h1Mm: 423
    })
  })
})
