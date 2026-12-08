import { describe, it, expect, vi, beforeEach } from 'vitest'
import { mount } from '@vue/test-utils'
import { defineComponent, h, nextTick } from 'vue'

const { getByOem, getMachineApplicationsPage } = vi.hoisted(() => ({
  getByOem: vi.fn(),
  getMachineApplicationsPage: vi.fn()
}))

vi.mock('@/api', () => ({
  productApi: { getByOem, getMachineApplicationsPage }
}))
vi.mock('vue-router', () => ({
  useRoute: () => ({ params: { oem3: 'SH56212' } }),
  useRouter: () => ({ back: vi.fn() })
}))
// 🔧 fix(i18n): t 需查真实字典并支持 {count} 插值, 否则断言 "120 条" 只会看到 key
vi.mock('vue-i18n', async (importOriginal) => {
  const actual = await importOriginal<typeof import('vue-i18n')>()
  const zh = (await import('@/i18n/locales/zh-CN')).default as Record<string, any>
  const t = (key: string, params?: Record<string, unknown>) => {
    const value = key.split('.').reduce<any>((obj, k) => (obj ? obj[k] : undefined), zh)
    if (typeof value !== 'string') return key
    return params ? value.replace(/\{(\w+)\}/g, (_m, k) => String(params[k] ?? '')) : value
  }
  return { ...actual, useI18n: () => ({ t }) }
})
vi.mock('@/composables/useCompareStore', () => ({ useCompareStore: () => ({ add: vi.fn(), addCatalog: vi.fn() }) }))
vi.mock('element-plus', () => ({ ElMessage: { warning: vi.fn() } }))
vi.mock('@/components/SkeletonCard.vue', () => ({ default: { template: '<div />' } }))

import PublicProductView from '@/views/public/PublicProductView.vue'

function deferred<T>() {
  let resolve!: (value: T) => void
  let reject!: (reason?: unknown) => void
  const promise = new Promise<T>((res, rej) => { resolve = res; reject = rej })
  return { promise, resolve, reject }
}

const paginationStub = defineComponent({
  props: ['currentPage', 'pageSize', 'total'],
  emits: ['current-change'],
  setup(_, { emit }) {
    return () => h('button', { 'data-testid': 'next-page', onClick: () => emit('current-change', 3) }, 'next')
  }
})
const tableStub = defineComponent({
  props: ['data'],
  setup(props) { return () => h('div', { 'data-testid': 'machine-rows' }, JSON.stringify(props.data)) }
})

describe('PublicProductView 机型分页', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    getByOem.mockResolvedValue({
      id: 'product-1', oemNoDisplay: 'SH 56212', machineApplications: [{ make: '初始' }],
      machineApplicationCount: 120, crossReferences: [], images: []
    })
  })

  it('只应用最后发起的分页响应，旧请求不能覆盖新页或结束其 loading', async () => {
    const page2 = deferred<any>()
    const page3 = deferred<any>()
    getMachineApplicationsPage.mockReturnValueOnce(page2.promise).mockReturnValueOnce(page3.promise)
    const wrapper = mount(PublicProductView, {
      global: { stubs: { 'el-pagination': paginationStub, 'el-button': true, 'el-table': tableStub, 'el-table-column': true, 'el-image': true, 'el-icon': true }, directives: { loading: {} } }
    })
    await vi.waitFor(() => expect(getByOem).toHaveBeenCalledOnce())
    await vi.waitFor(() => expect(wrapper.text()).toContain('120 条'))

    const setup = wrapper.vm.$.setupState as any
    const request2 = setup.loadMachinePage(2)
    const request3 = setup.loadMachinePage(3)
    page3.resolve({ items: [{ make: '新页' }], total: 120, page: 3 })
    await request3
    expect(wrapper.text()).toContain('新页')

    page2.resolve({ items: [{ make: '旧页' }], total: 120, page: 2 })
    await request2
    expect(wrapper.text()).toContain('新页')
    expect(wrapper.text()).not.toContain('旧页')
    expect(wrapper.find('[data-testid="next-page"]').exists()).toBe(true)
    wrapper.unmount()
  })

  it('较早的请求先完成时，不能提前关闭较新请求的 loading', async () => {
    const page2 = deferred<any>()
    const page3 = deferred<any>()
    getMachineApplicationsPage.mockReturnValueOnce(page2.promise).mockReturnValueOnce(page3.promise)
    const wrapper = mount(PublicProductView, {
      global: { stubs: { 'el-pagination': paginationStub, 'el-button': true, 'el-table': tableStub, 'el-table-column': true, 'el-image': true, 'el-icon': true }, directives: { loading: {} } }
    })
    await vi.waitFor(() => expect(getByOem).toHaveBeenCalledOnce())
    await vi.waitFor(() => expect(wrapper.text()).toContain('120 条'))

    const setup = wrapper.vm.$.setupState as any
    const request2 = setup.loadMachinePage(2)
    const request3 = setup.loadMachinePage(3)
    page2.resolve({ items: [{ make: '旧页' }], total: 120, page: 2 })
    await request2

    expect(setup.machinePageLoading).toBe(true)
    expect(wrapper.text()).not.toContain('旧页')

    page3.resolve({ items: [{ make: '新页' }], total: 120, page: 3 })
    await request3
    expect(setup.machinePageLoading).toBe(false)
    expect(wrapper.text()).toContain('新页')
    wrapper.unmount()
  })
})
