/**
 * AdminEtlView 索引运维页测试（ADR #71：legacy ETL 退役后）
 *
 * 覆盖：
 *   1. 页面保留正式目录导入卡片与索引重建卡片，旧版触发/上传按钮不再渲染
 *   2. 点击「执行全量重建」弹二次确认（取消不调接口）
 *   3. 确认成功 → 调用 reindexAll + success 提示 + 拉取状态
 *   4. 409 → warning 提示「已有索引重建任务在运行」
 *   5. 500 → error 提示并展示错误信息
 *   6. 初始状态 inProgress=true → 按钮禁用并显示进度
 */
import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { mount, flushPromises } from '@vue/test-utils'
import { nextTick } from 'vue'

vi.mock('@/api', () => ({
  etlApi: {
    reindexAll: vi.fn(),
    reindexStatus: vi.fn(),
  },
}))

vi.mock('element-plus', () => ({
  ElMessage: {
    success: vi.fn(),
    warning: vi.fn(),
    error: vi.fn(),
    info: vi.fn(),
  },
  ElMessageBox: {
    confirm: vi.fn(),
  },
}))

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

const childStubs = {
  'el-button': {
    template: '<button :disabled="disabled" :data-loading="loading" @click="$emit(\'click\', $event)"><slot /></button>',
    props: ['disabled', 'loading', 'type'],
    emits: ['click'],
  },
  'el-card': { template: '<div class="el-card"><slot name="header" /><slot /></div>' },
  'el-alert': {
    template: '<div class="el-alert" :data-title="title"><slot /></div>',
    props: ['title', 'type', 'closable', 'description'],
  },
  'el-tag': { template: '<span class="el-tag"><slot /></span>', props: ['size', 'type'] },
  'el-descriptions': { template: '<div class="el-descriptions"><slot /></div>', props: ['column', 'size', 'border'] },
  'el-descriptions-item': { template: '<div class="el-descriptions-item"><slot /></div>', props: ['label'] },
  OemCatalogImportCard: { template: '<div class="stub-oem-import-card" />' },
  EtlAlertStatus: { template: '<div class="stub-etl-alert" />' },
}

import AdminEtlView from '@/views/admin/AdminEtlView.vue'
import { etlApi } from '@/api'
import { ElMessage, ElMessageBox } from 'element-plus'

const idleStatus = {
  inProgress: false,
  status: 'idle',
  stage: 'idle',
  entityType: '',
  indexed: 0,
  rowsTotal: 0,
  progressPct: null,
  elapsedSec: null,
  startedAt: null,
  finishedAt: null,
  lastError: null,
}

describe('AdminEtlView 索引运维页（ADR #71）', () => {
  let wrappers: ReturnType<typeof mount>[] = []

  const mountView = () => {
    const w = mount(AdminEtlView, { global: { stubs: childStubs } })
    wrappers.push(w)
    return w
  }

  beforeEach(() => {
    vi.clearAllMocks()
    ;(etlApi.reindexStatus as any).mockResolvedValue({ ...idleStatus })
    ;(ElMessageBox.confirm as any).mockRejectedValue(new Error('cancel'))
  })

  afterEach(() => {
    wrappers.forEach((w) => w.unmount())
    wrappers = []
  })

  it('渲染正式导入卡片与重建卡片，不渲染旧版触发/上传按钮', async () => {
    const wrapper = mountView()
    await flushPromises()
    expect(wrapper.find('.stub-oem-import-card').exists()).toBe(true)
    expect(wrapper.find('[data-testid="etl-legacy-retired-notice"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="etl-reindex-btn"]').exists()).toBe(true)
    expect(wrapper.find('[data-testid="etl-trigger-btn"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="etl-pause-btn"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="etl-cancel-btn"]').exists()).toBe(false)
    expect(wrapper.find('[data-testid="etl-resume-btn"]').exists()).toBe(false)
    expect(etlApi.reindexStatus).toHaveBeenCalledTimes(1)
  })

  it('点击重建按钮弹出危险操作确认，取消后不调用接口', async () => {
    const wrapper = mountView()
    await flushPromises()
    const btn = wrapper.get('[data-testid="etl-reindex-btn"]')
    await btn.trigger('click')
    await flushPromises()
    expect(ElMessageBox.confirm).toHaveBeenCalledTimes(1)
    const args = (ElMessageBox.confirm as any).mock.calls[0]
    expect(args[0]).toContain('全量重建')
    expect(args[1]).toContain('危险操作')
    expect(etlApi.reindexAll).not.toHaveBeenCalled()
    expect(ElMessage.success).not.toHaveBeenCalled()
  })

  it('确认成功后调用 reindexAll 并提示已触发，随后刷新状态', async () => {
    ;(ElMessageBox.confirm as any).mockResolvedValue('confirm')
    ;(etlApi.reindexAll as any).mockResolvedValue({ message: 'Meilisearch 全量重建已触发 (后台执行)' })
    const wrapper = mountView()
    await flushPromises()
    await wrapper.get('[data-testid="etl-reindex-btn"]').trigger('click')
    await flushPromises()
    expect(etlApi.reindexAll).toHaveBeenCalledTimes(1)
    expect(ElMessage.success).toHaveBeenCalledWith('Meilisearch 全量重建已触发（后台执行）')
    // 触发后至少再次拉取状态（onMounted 1 次 + 触发后 1 次）
    expect((etlApi.reindexStatus as any).mock.calls.length).toBeGreaterThanOrEqual(2)
    expect(ElMessage.error).not.toHaveBeenCalled()
  })

  it('409 冲突 → warning 提示已有重建任务在运行', async () => {
    ;(ElMessageBox.confirm as any).mockResolvedValue('confirm')
    const err409: any = new Error('conflict')
    err409.response = { status: 409, data: { error: '已有重建任务在运行' } }
    ;(etlApi.reindexAll as any).mockRejectedValue(err409)
    const wrapper = mountView()
    await flushPromises()
    await wrapper.get('[data-testid="etl-reindex-btn"]').trigger('click')
    await flushPromises()
    expect(ElMessage.warning).toHaveBeenCalledTimes(1)
    expect((ElMessage.warning as any).mock.calls[0][0]).toContain('已有索引重建任务在运行')
    expect(ElMessage.error).not.toHaveBeenCalled()
  })

  it('500 错误 → error 提示并展示错误信息', async () => {
    ;(ElMessageBox.confirm as any).mockResolvedValue('confirm')
    const err500: any = new Error('boom')
    err500.response = { status: 500, data: { error: '数据库连接失败' } }
    ;(etlApi.reindexAll as any).mockRejectedValue(err500)
    const wrapper = mountView()
    await flushPromises()
    await wrapper.get('[data-testid="etl-reindex-btn"]').trigger('click')
    await flushPromises()
    expect(ElMessage.error).toHaveBeenCalledTimes(1)
    expect((ElMessage.error as any).mock.calls[0][0]).toContain('数据库连接失败')
    const alert = wrapper.findAll('.el-alert').find((a) => String(a.attributes('data-title') || '').includes('数据库连接失败'))
    expect(alert).toBeDefined()
  })

  it('状态 inProgress=true 时禁用重建按钮并显示进度文案', async () => {
    ;(etlApi.reindexStatus as any).mockResolvedValue({
      ...idleStatus,
      inProgress: true,
      status: 'running',
      indexed: 120,
      rowsTotal: 48733,
    })
    const wrapper = mountView()
    await flushPromises()
    const btn = wrapper.get('[data-testid="etl-reindex-btn"]')
    expect(btn.attributes('disabled')).toBeDefined()
    expect(btn.attributes('data-loading')).toBe('true')
    expect(wrapper.text()).toContain('已写入索引 120 / 48,733')
  })
})
