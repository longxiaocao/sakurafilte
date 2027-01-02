import { flushPromises, mount } from '@vue/test-utils'
import { describe, expect, it, vi } from 'vitest'
import AdminOemCatalogCompareView from '@/views/admin/AdminOemCatalogCompareView.vue'
import { mapCatalogCompareResults } from '@/utils/oemCatalogCompare'
import type { OemCatalogCompareItem } from '@/api/types'
import { createTestI18n } from './helpers/test-i18n'

vi.mock('vue-router', () => ({
  useRoute: () => ({ query: { oemNo1: ['SH-56212', 'SN.001', 'MISSING_1'] } }),
  useRouter: () => ({ push: vi.fn() })
}))

vi.mock('@/api', () => ({
  oemCatalogApi: {
    compare: vi.fn().mockResolvedValue({
      count: 2,
      items: [
        { oemNo1: 'SH56212', oemNo1Display: 'SH 56212' },
        { oemNo1: 'SN001', oemNo1Display: 'SN 001' }
      ]
    })
  }
}))

describe('OEM 目录批量对比结果映射', () => {
  it('忽略 OEM 编号分隔符并按用户顺序映射结果', () => {
    const selected = ['6IOA 35/6', 'AB-120']
    const returned = [
      { oemNo1: 'AB/120', oemNo1Display: 'AB/120' },
      { oemNo1: '6IOA356', oemNo1Display: '6IOA 356' }
    ] as OemCatalogCompareItem[]

    const result = mapCatalogCompareResults(selected, returned)
    expect(result.items.map((item) => item.oemNo1Display)).toEqual(['6IOA 356', 'AB/120'])
    expect(result.notFound).toEqual([])
  })

  it('显式返回未匹配编号，同时保留已匹配记录', () => {
    const selected = ['SH-56212', 'MISSING_1']
    const returned = [
      { oemNo1: 'SH56212', oemNo1Display: 'SH 56212' }
    ] as OemCatalogCompareItem[]

    expect(mapCatalogCompareResults(selected, returned)).toEqual({
      items: returned,
      notFound: ['MISSING_1']
    })
  })

  it('不会因同一 OEM 的不同分隔符重复显示对比列', () => {
    const selected = ['SH-56212', 'SH 56212']
    const returned = [
      { oemNo1: 'SH56212', oemNo1Display: 'SH 56212' }
    ] as OemCatalogCompareItem[]

    const result = mapCatalogCompareResults(selected, returned)
    expect(result.items).toEqual(returned)
    expect(result.notFound).toEqual([])
  })

  it('页面同时显示命中表格和未匹配编号', async () => {
    const wrapper = mount(AdminOemCatalogCompareView, {
      global: {
        plugins: [createTestI18n()],
        stubs: { ElButton: { template: '<button><slot /></button>' } }
      }
    })
    await flushPromises()

    expect(wrapper.get('[data-testid="oem-compare-not-found"]').text()).toContain('MISSING_1')
    expect(wrapper.text()).toContain('2 / 3 个目录记录已匹配')
    expect(wrapper.findAll('table tbody tr')[0].findAll('td')).toHaveLength(2)
  })

  it('对比表主图行：slot=1 优先、无主图回退第一张、无图显示占位', async () => {
    const { oemCatalogApi } = await import('@/api')
    vi.mocked(oemCatalogApi.compare).mockResolvedValueOnce({
      count: 2,
      items: [
        {
          oemNo1: 'SH56212', oemNo1Display: 'SH 56212',
          images: [
            { slot: 2, imageKey: 'k2', imageUrl: '/api/public/images/second.jpg', isPrimary: false },
            { slot: 1, imageKey: 'k1', imageUrl: '/api/public/images/primary.jpg', isPrimary: true }
          ]
        },
        { oemNo1: 'SN001', oemNo1Display: 'SN 001', images: [] }
      ]
    })
    const wrapper = mount(AdminOemCatalogCompareView, {
      global: {
        plugins: [createTestI18n()],
        stubs: { ElButton: { template: '<button><slot /></button>' } }
      }
    })
    await flushPromises()

    const cells = wrapper.findAll('[data-testid="oem-compare-primary-image"]')
    expect(cells).toHaveLength(2)
    expect(cells[0].find('img').attributes('src')).toBe('/api/public/images/primary.jpg')
    expect(cells[1].find('img').exists()).toBe(false)
    expect(cells[1].text()).toContain('—')
  })
})
