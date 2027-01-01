import { beforeEach, describe, expect, it, vi } from 'vitest'

vi.mock('element-plus', () => ({
  ElMessage: { success: vi.fn(), error: vi.fn(), warning: vi.fn(), info: vi.fn() },
  ElMessageBox: { confirm: vi.fn().mockResolvedValue(true) }
}))
vi.mock('vue-i18n', () => ({
  useI18n: () => ({ t: (k: string) => k })
}))
vi.mock('@/composables/useVisibilityRefresh', () => ({
  useVisibilityRefresh: () => ({})
}))

import { ElMessage } from 'element-plus'
import { useDictManager, type DictItem } from '@/composables/useDictManager'

interface Row extends DictItem {
  brand: string
}

describe('字典新增后默认列表立即可见（2027-01-01 客户行程实测 D3）', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  function buildManager(serverRows: Row[], created: Row) {
    const api = {
      list: vi.fn(async () => ({ items: [...serverRows], total: serverRows.length })),
      create: vi.fn(async () => created),
      update: vi.fn(async () => ({})),
      delete: vi.fn(async () => ({})),
      restore: vi.fn(async () => ({})),
      reorder: vi.fn(async () => ({ updated: 0 }))
    }
    const mgr = useDictManager<Row, { id: number; sortOrder: number }>({
      api,
      emptyForm: () => ({ brand: '', sortOrder: 0 }),
      rowToForm: (r) => ({ id: r.id, brand: r.brand, sortOrder: r.sortOrder }),
      validate: () => ({ ok: true }),
      formToCreatePayload: (f) => [f.brand, f.sortOrder],
      formToUpdatePayload: (f) => ({ brand: f.brand, sortOrder: f.sortOrder })
    })
    return { mgr, api }
  }

  it('新增项排在页尾（超出前 500 条）时置顶插入，默认列表立即可见', async () => {
    // 大字典: 服务端按 sortOrder 升序返回前 N 条, 新增项 (sortOrder 最大) 不在返回内
    const serverRows: Row[] = [
      { id: 1, brand: 'AAA', sortOrder: 10, deletedAt: null },
      { id: 2, brand: 'BBB', sortOrder: 20, deletedAt: null }
    ]
    const created: Row = { id: 99, brand: 'NEWB', sortOrder: 99999, deletedAt: null }
    const { mgr, api } = buildManager(serverRows, created)
    await mgr.load()
    expect(mgr.items.value.map((x) => x.id)).toEqual([1, 2])

    mgr.openCreate()
    mgr.dialogForm.brand = 'NEWB'
    mgr.dialogForm.sortOrder = 99999
    await mgr.saveDialog()

    expect(api.create).toHaveBeenCalledWith('NEWB', 99999)
    expect(ElMessage.success).toHaveBeenCalled()
    expect(mgr.dialogOpen.value).toBe(false)
    // 刷新后服务端列表仍不含新增项 → 置顶插入保证立即可见
    expect(mgr.items.value[0].id).toBe(99)
    expect(mgr.items.value.length).toBe(3)
  })

  it('新增项已在刷新后的列表中（小字典）时不重复插入', async () => {
    const serverRows: Row[] = [{ id: 1, brand: 'AAA', sortOrder: 10, deletedAt: null }]
    const created: Row = { id: 1, brand: 'AAA', sortOrder: 10, deletedAt: null }
    const { mgr } = buildManager(serverRows, created)
    await mgr.load()

    mgr.openCreate()
    mgr.dialogForm.brand = 'AAA'
    mgr.dialogForm.sortOrder = 10
    await mgr.saveDialog()

    expect(mgr.items.value.filter((x) => x.id === 1).length).toBe(1)
  })
})
