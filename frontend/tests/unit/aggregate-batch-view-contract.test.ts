import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

const read = (relative: string) => fs.readFileSync(path.resolve(__dirname, '../..', relative), 'utf8')

describe('批量粘贴结果与快捷新建（已迁移至后台产品管理页）', () => {
  const view = read('src/views/public/AggregateSearchView.vue')
  const admin = read('src/views/admin/AdminProductsView.vue')
  const form = read('src/views/admin/AdminProductFormView.vue')

  it('批量粘贴已从公开 Product 页移除，并迁移到后台产品管理页', () => {
    expect(view).not.toContain('openBatchSearch')
    expect(view).not.toContain('data-testid="batch-results-section"')
    expect(view).not.toContain("t('pub.batchPaste')")
    expect(admin).toContain('data-testid="admin-batch-paste-btn"')
    expect(admin).toContain('searchApi.batchOem')
    expect(admin).toContain("t('pub.batchPaste')")
  })

  it('命中区在未匹配区之上，且共用同一结果容器', () => {
    // 覆盖: AC-8 命中在上、未匹配在下
    const sectionIndex = admin.indexOf('data-testid="batch-results-section"')
    const hitIndex = admin.indexOf('data-testid="batch-hit-section"')
    const missIndex = admin.indexOf('data-testid="batch-miss-section"')
    expect(sectionIndex).toBeGreaterThan(-1)
    expect(hitIndex).toBeGreaterThan(sectionIndex)
    expect(missIndex).toBeGreaterThan(hitIndex)
  })

  it('未匹配表格列与统计摘要稳定', () => {
    // 覆盖: AC-8 表格列稳定、摘要紧凑
    const missBlock = admin.slice(admin.indexOf('data-testid="batch-miss-section"'))
    // 🔧 fix(i18n): 列文案改走 t(), 断言 key 而非硬编码中文
    expect(missBlock).toContain('prop="oem"')
    expect(missBlock).toContain("t('pub.oemNo')")
    expect(missBlock).toContain("t('pub.status')")
    expect(missBlock).toContain('data-testid="quick-add-btn"')
    expect(admin).toContain("t('pub.batchSummary'")
  })

  it('清空按钮清理批量上下文', () => {
    // 覆盖: AC-8 清空后批量结果、统计全部清除
    const clearBlock = admin.slice(admin.indexOf('function clearBatch'), admin.indexOf('function locateBatchHit'))
    expect(clearBlock).toContain('batchResults.value = []')
    expect(clearBlock).toContain('batchTotal.value = 0')
    expect(admin).toContain('data-testid="batch-clear-btn"')
  })

  it('快捷新建复用完整产品表单并保持 MR.1 为空且不可编辑', () => {
    // 覆盖: AC-9 完整字段与图片在同一流程内
    const dialog = admin.slice(admin.indexOf('v-model="quickAddVisible"'))
    expect(dialog).toContain('<AdminProductFormView')
    expect(dialog).toContain('embedded')
    expect(dialog).toContain(':initial-oem="quickAddSourceOem"')
    expect(form).toContain(':disabled="embedded && !isEdit"')
    expect(form).toContain("t('admin.productformview.mr1_pending')")
    // 图片槽位随完整表单一起提供，不允许另开页面
    expect(form).toContain('imageApi')
    expect(form).toContain('images.value[1]')
  })

  it('产品管理页 OEM Brand / OEM NO 3 按配对结果展示且尺寸为单值 ± 容差', () => {
    expect(admin).toContain('usePairedOemRefs(row)')
    expect(admin).toContain('ref.oemBrand')
    expect(admin).toContain('ref.oemNo3')
    expect(admin).not.toContain('advFilter.d1Min')
    expect(admin).not.toContain('advFilter.d4Max')
    expect(admin).toContain("['d1', 'd2', 'd3', 'd4', 'h1', 'h2', 'h3', 'h4']")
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

  it('高级搜索条件区使用统一紧凑网格，不保留 OEM Brand 独占行和 6+2 尺寸分栏', () => {
    // 覆盖: 本次前端调整 — 条件对齐与信息密度
    const panel = view.slice(view.indexOf('data-testid="advanced-search-panel"'))
    expect(panel).toContain('v-for="field in EIGHT_FIELDS"')
    expect(panel).toContain('grid grid-cols-2 lg:grid-cols-4')
    expect(panel).not.toContain('lg:grid-cols-6')
    expect(panel).not.toContain('style="max-width: 320px"')
    // OEM NO.2 的不可用提示压在标签行, 避免撑高单个网格单元造成错位。
    expect(panel).toContain('data-testid="oem-no2-unavailable"')
    expect(panel).toContain("t('pub.noDataParen')")
  })

  it('顶栏只保留单一 Product 入口，高级搜索由页面内醒目开关控制且可通过 URL 还原', () => {
    // 覆盖: 两个入口指向同一路由的重复导航已移除; Product 同页点击必有反馈。
    const header = read('src/components/AppHeader.vue')
    expect(header).toContain("query: { advanced: '0' }")
    expect(header).not.toContain("key: 'adv-search'")
    expect(header).toContain('document.querySelector<HTMLInputElement>(\'[data-testid="aggregate-search-input"]\')')
    expect(header).toContain("route.path === '/search/aggregate'")
    expect(view).toContain('type="primary" plain size="small" data-testid="advanced-search-toggle"')
    expect(view).toContain("route.query.advanced === '1'")
    expect(view).toContain("if (showAdvanced.value) query.advanced = '1'")
    expect(view).toContain('data-testid="aggregate-search-input"')
  })
})
