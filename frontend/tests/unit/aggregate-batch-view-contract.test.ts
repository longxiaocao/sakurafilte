import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

const read = (relative: string) => fs.readFileSync(path.resolve(__dirname, '../..', relative), 'utf8')

describe('批量粘贴结果与快捷新建', () => {
  const view = read('src/views/public/AggregateSearchView.vue')
  const form = read('src/views/admin/AdminProductFormView.vue')

  it('命中区在未匹配区之上，且共用同一结果容器', () => {
    // 覆盖: AC-8 命中在上、未匹配在下
    const sectionIndex = view.indexOf('data-testid="batch-results-section"')
    const hitIndex = view.indexOf('data-testid="batch-hit-section"')
    const missIndex = view.indexOf('data-testid="batch-miss-section"')
    expect(sectionIndex).toBeGreaterThan(-1)
    expect(hitIndex).toBeGreaterThan(sectionIndex)
    expect(missIndex).toBeGreaterThan(hitIndex)
  })

  it('未匹配表格列与统计摘要稳定', () => {
    // 覆盖: AC-8 表格列稳定、摘要紧凑
    const missBlock = view.slice(view.indexOf('data-testid="batch-miss-section"'))
    expect(missBlock).toContain('prop="oem" label="OEM 编号"')
    expect(missBlock).toContain('label="状态"')
    expect(missBlock).toContain('data-testid="quick-add-btn"')
    expect(view).toContain('共 {{ batchTotal }} 个 OEM，命中 {{ batchHits }} / 未命中 {{ batchMiss }}，耗时 {{ batchElapsedMs }} ms')
  })

  it('清空按钮清理批量上下文并移除持久化快照', () => {
    // 覆盖: AC-8 清空后批量结果、统计与返回上下文全部清除
    const clearBlock = view.slice(view.indexOf('function clearBatch'), view.indexOf('function persistBatchState'))
    expect(clearBlock).toContain('batchResults.value = []')
    expect(clearBlock).toContain('batchTotal.value = 0')
    expect(clearBlock).toContain('sessionStorage.removeItem(batchStateKey)')
    expect(view).toContain('data-testid="batch-clear-btn"')
  })

  it('快捷新建复用完整产品表单并保持 MR.1 为空且不可编辑', () => {
    // 覆盖: AC-9 完整字段与图片在同一流程内
    const dialog = view.slice(view.indexOf('v-model="quickAddVisible"'))
    expect(dialog).toContain('<AdminProductFormView')
    expect(dialog).toContain('embedded')
    expect(dialog).toContain(':initial-oem="quickAddSourceOem"')
    expect(form).toContain(':disabled="embedded && !isEdit"')
    expect(form).toContain("待客户定义，当前流程不填写")
    // 图片槽位随完整表单一起提供，不允许另开页面
    expect(form).toContain('imageApi')
    expect(form).toContain('images.value[1]')
  })

  it('正式数据缺少 OEM NO.2 时显示不可用说明且不提交筛选值', () => {
    // 正式数据没有 OEM NO.2，不能让用户提交一个必然返回零结果的条件。
    expect(view).toContain("{ key: 'oemNo2',       label: 'OEM 2 NO.'")
    expect(view).toContain('data-testid="oem-no2-disabled-input"')
    expect(view).toContain('data-testid="oem-no2-unavailable"')
    const requestBlock = view.slice(view.indexOf('searchWithFallback('), view.indexOf('abortCtrl.signal'))
    expect(requestBlock).not.toContain('oemNo2: advancedForm.oemNo2')
  })

  it('公开高级搜索将 D4/H4 从链接状态和表单一路提交到搜索请求', () => {
    const requestBlock = view.slice(view.indexOf('searchWithFallback('), view.indexOf('abortCtrl.signal'))
    const aggregateRequest = read('src/api/types.ts').slice(
      read('src/api/types.ts').indexOf('export interface AggregateSearchRequest'),
      read('src/api/types.ts').indexOf('\n}', read('src/api/types.ts').indexOf('export interface AggregateSearchRequest'))
    )

    expect(view).toContain("d4: queryNum('d4')")
    expect(view).toContain("h4: queryNum('h4')")
    expect(view).toContain("{ key: 'd4', label: 'D4 (mm)' }")
    expect(view).toContain("{ key: 'h4', label: 'H4 (mm)' }")
    expect(requestBlock).toContain('d4: advancedForm.d4 ?? undefined')
    expect(requestBlock).toContain('h4: advancedForm.h4 ?? undefined')
    expect(aggregateRequest).toContain('d4?: number')
    expect(aggregateRequest).toContain('h4?: number')
  })
})
