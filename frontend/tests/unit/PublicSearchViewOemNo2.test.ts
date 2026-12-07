import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import { createMemoryHistory, createRouter } from 'vue-router'
import { createI18n } from 'vue-i18n'
import ElementPlus from 'element-plus'
import { InfoFilled } from '@element-plus/icons-vue'
import PublicSearchView from '@/views/public/PublicSearchView.vue'
import { publicSearchApi } from '@/api'
import { useCompareStore } from '@/composables/useCompareStore'

const { compareLegacy, compareCatalog } = vi.hoisted(() => ({
  compareLegacy: vi.fn(),
  compareCatalog: vi.fn()
}))

// 仅替换网络边界，保留真实表单、路由、输入组件和搜索条件计算。
vi.mock('@/api', () => ({
  publicSearchApi: {
    eightField: vi.fn(),
    featured: vi.fn(),
    typeahead: vi.fn()
  },
  publicCompareApi: { compare: compareLegacy },
  publicOemCatalogCompareApi: { compare: compareCatalog }
}))

let wrapper: VueWrapper | undefined

async function openSearch(query: Record<string, string> = {}) {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: [{ path: '/public/search', component: PublicSearchView }]
  })
  await router.push({ path: '/public/search', query })
  await router.isReady()
  wrapper = mount(PublicSearchView, {
    global: {
      plugins: [router, ElementPlus, createI18n({ legacy: false, locale: 'zh', messages: { zh: {} } })],
      components: { InfoFilled },
      stubs: { 'el-pagination': { template: '<div />' } }
    }
  })
  await flushPromises()
  return { wrapper, router }
}

beforeEach(() => {
  vi.useFakeTimers()
  vi.clearAllMocks()
  vi.mocked(publicSearchApi.featured).mockResolvedValue({ items: [] } as any)
  vi.mocked(publicSearchApi.typeahead).mockResolvedValue({ items: [] } as any)
  compareLegacy.mockReset().mockResolvedValue({ count: 0, items: [] })
  compareCatalog.mockReset().mockResolvedValue({ count: 0, items: [] })
  vi.mocked(publicSearchApi.eightField).mockResolvedValue({
    items: [], total: 0, totalPages: 0, elapsedMs: 1, countMode: 'exact'
  } as any)
})

afterEach(() => {
  wrapper?.unmount()
  wrapper = undefined
  vi.clearAllTimers()
  vi.useRealTimers()
})

describe('公开搜索页暂缺 OEM NO.2 数据时的筛选边界', () => {
  it('禁用 OEM NO.2 输入并说明正式数据未提供', async () => {
    const { wrapper } = await openSearch()
    const input = wrapper.find('[data-testid="public-search-oemNo2"] input')
    expect(input.exists()).toBe(false)
    expect(wrapper.text()).toContain('OEM NO.2：当前正式数据未提供')
  })

  it('仅带旧 OEM NO.2 参数时仍展示浏览空态且不发起筛选', async () => {
    const { wrapper } = await openSearch({ oemNo2: 'OLD-123' })
    await vi.advanceTimersByTimeAsync(600)
    await flushPromises()
    expect(publicSearchApi.eightField).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('已填 0 / 7 字段')
    expect(wrapper.text()).toContain('浏览下方最新 20 条产品')
  })

  it('旧链接中的 OEM NO.2 不污染其他有效筛选及同步后的 URL', async () => {
    const { wrapper, router } = await openSearch({ oemNo2: 'OLD-123', oemBrand: 'CAT' })
    await vi.advanceTimersByTimeAsync(600)
    await flushPromises()
    expect(publicSearchApi.eightField).toHaveBeenCalled()
    for (const [request] of vi.mocked(publicSearchApi.eightField).mock.calls) {
      expect(request.oemBrand).toBe('CAT')
      expect(request).not.toHaveProperty('oemNo2')
    }
    expect(wrapper.text()).toContain('已填 1 / 7 字段')
    expect(router.currentRoute.value.query).not.toHaveProperty('oemNo2')
  })

  it('浏览器前进到仅有旧 OEM NO.2 的链接时恢复浏览空态', async () => {
    const { wrapper, router } = await openSearch({ oemBrand: 'CAT' })
    await vi.advanceTimersByTimeAsync(600)
    vi.mocked(publicSearchApi.eightField).mockClear()
    await router.push({ path: '/public/search', query: { oemNo2: 'OLD-123' } })
    await flushPromises()
    await vi.advanceTimersByTimeAsync(600)
    expect(publicSearchApi.eightField).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain('已填 0 / 7 字段')
    expect(wrapper.text()).toContain('浏览下方最新 20 条产品')
  })
})

describe('公开目录搜索结果的比较身份', () => {
  it('没有旧产品 ID 时仍按 OEM NO.1 加入目录对比', async () => {
    const store = useCompareStore()
    store.clear()
    store.clearCatalog()
    vi.mocked(publicSearchApi.eightField).mockResolvedValue({
      items: [{ id: 0, oemNoDisplay: 'SL 5678', productName1: 'Filter', type: 'Oil' }],
      total: 1, totalPages: 1, elapsedMs: 1, countMode: 'exact'
    } as any)

    const { wrapper } = await openSearch({ oemBrand: 'CAT' })
    await vi.advanceTimersByTimeAsync(600)
    await flushPromises()

    const addButton = wrapper.findAll('button').find((button) => button.text().includes('加入对比'))
    expect(addButton, '搜索结果应提供加入比较的操作').toBeDefined()
    await addButton!.trigger('click')
    await flushPromises()

    expect(store.catalogState.oemNo1).toEqual(['SL 5678'])
    expect(store.state.ids).toEqual([])
    expect(compareCatalog).toHaveBeenCalledWith(['SL 5678'], expect.anything())
    expect(compareLegacy).not.toHaveBeenCalled()
  })
})
