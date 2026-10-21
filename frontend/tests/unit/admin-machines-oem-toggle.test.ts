import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

// 覆盖: 阶段 4 — OEM 机型启停前端契约
//   1. 管理页有正式机型启停入口 (与 legacy 字典 CRUD 分离, 避免 id 空间混用)
//   2. 停用状态可见, 且可恢复
//   3. 启停调用 /admin/dict/machines/{id}/enable|disable
//   4. 搜索防抖 300ms, 与全站联想一致
describe('机型管理页 — 正式机型启停', () => {
  const view = fs.readFileSync(
    path.resolve(__dirname, '../../src/views/admin/AdminMachinesView.vue'),
    'utf8'
  )
  const api = fs.readFileSync(path.resolve(__dirname, '../../src/api/index.ts'), 'utf8')

  it('提供独立启停入口与对话框, 不混用 legacy 编辑/删除', () => {
    expect(view).toContain('data-testid="oem-machine-toggle-btn"')
    expect(view).toContain('openOemDialog')
    expect(view).toContain('catalog.oem_machine_dictionary')
    expect(view).toContain("dictApi.machines.setOemEnabled(row.id, next)")
  })

  it('展示启用/停用状态并可恢复', () => {
    expect(view).toContain("row.isEnabled === false")
    expect(view).toContain("t('admin.machinesview.oem_toggle.enable')")
    expect(view).toContain("t('admin.machinesview.oem_toggle.disable')")
  })

  it('启停 API 映射到 enable/disable 端点', () => {
    expect(api).toContain("const action = enabled ? 'enable' : 'disable'")
    expect(api).toContain('`/admin/dict/machines/${id}/${action}`')
  })

  it('管理列表默认包含停用项, 搜索防抖 300ms', () => {
    expect(api).toContain('includeDisabled = true')
    expect(api).toContain('if (!includeDisabled) params.includeDisabled = false')
    expect(view).toContain('setTimeout(() => { void loadOemMachines() }, 300)')
    expect(view).toContain('if (oemSearchTimer) clearTimeout(oemSearchTimer)')
  })
})
