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
    // 逐行明细改走后台专用端点，不碰 Perf 门禁靶子 /api/public/search/batch-oem
    expect(admin).toContain('oemCatalogApi.batchLookup')
    expect(admin).not.toContain('searchApi.batchOem')
    expect(admin).toContain("t('pub.batchPaste')")
  })

  it('按粘贴顺序逐行平铺完整产品明细，不再分命中/未命中双表', () => {
    // 2026-12-25 客户确认范例：顺序 + 粘贴 OEM + 完整明细列 + 状态 + 操作，单一表格
    const sectionIndex = admin.indexOf('data-testid="batch-results-section"')
    const tableIndex = admin.indexOf('data-testid="batch-rows-table"')
    expect(sectionIndex).toBeGreaterThan(-1)
    expect(tableIndex).toBeGreaterThan(sectionIndex)
    expect(admin).toContain('data-testid="batch-hit-section"')
    expect(admin).not.toContain('data-testid="batch-miss-section"')
    expect(admin).toContain('firstOfOrder')
    expect(admin).toContain('batchRowKey')
    expect(admin).toContain('batchSummary')
    expect(admin).toContain('batchRemoveHint')
  })

  it('每行操作栏含添加对比、命中行编辑、未命中行快捷添加与移除；移除仅从结果列表移出，绝不删产品', () => {
    expect(admin).toContain('data-testid="batch-add-compare-btn"')
    expect(admin).toContain('addBatchRowToCompare')
    expect(admin).toContain('isBatchRowInCompare')
    // 命中行「添加」改为复用下方产品列表的「编辑」功能
    expect(admin).toContain('data-testid="batch-edit-btn"')
    expect(admin).toContain('async function openBatchRowEdit')
    expect(admin).toContain("t('common.edit')")
    expect(admin).toContain('data-testid="quick-add-btn"')
    expect(admin).toContain('data-testid="batch-remove-row-btn"')
    expect(admin).toContain('function removeBatchRow')
    const removeBlock = admin.slice(admin.indexOf('function removeBatchRow'), admin.indexOf('function restoreBatchRow'))
    // 移除只操作本地 Set，绝不调用任何删除产品接口
    expect(removeBlock).toContain('batchRemovedKeys.value.add')
    expect(removeBlock).not.toContain('adminProductApi')
    expect(removeBlock).not.toContain('discontinue')
    expect(removeBlock).not.toContain('delete')
    expect(admin).toContain("t('pub.batchRemoveHint')")
  })

  it('已移除行可按原顺序逐行或全部加回，且只改本地集合、不触发写/删请求', () => {
    expect(admin).toContain('data-testid="batch-removed-bar"')
    expect(admin).toContain('data-testid="batch-restore-row-btn"')
    expect(admin).toContain('data-testid="batch-restore-all-btn"')
    expect(admin).toContain('removedBatchRows')
    expect(admin).toContain('removedBatchPreview')
    const restoreBlock = admin.slice(admin.indexOf('function restoreBatchRow'), admin.indexOf('function isBatchRowInCompare'))
    expect(restoreBlock).toContain('batchRemovedKeys.value.delete')
    expect(restoreBlock).toContain('new Set()')
    expect(restoreBlock).not.toContain('adminProductApi')
    expect(restoreBlock).not.toContain('fetch(')
    expect(admin).toContain("t('pub.batchRemovedSummary'")
    expect(admin).toContain("t('pub.batchRestoreRow'")
    expect(admin).toContain("t('pub.batchRestoreAll')")
  })

  it('批量粘贴不去重、严格保留粘贴顺序，重复行在结果表中标红', () => {
    const searchBlock = admin.slice(admin.indexOf('async function doBatchSearch'), admin.indexOf('function clearBatch'))
    expect(searchBlock).not.toContain('new Set(')
    expect(admin).toContain('batch-duplicate-row')
    expect(admin).toContain('row.duplicate')
    expect(admin).toContain("t('pub.batchDuplicateTag')")
    expect(admin).toContain("t('pub.batchDuplicateHint')")
  })

  it('命中行「查看」以弹窗展示详情，关闭后保留批量查询前状态', () => {
    expect(admin).toContain('data-testid="batch-detail-dialog"')
    expect(admin).toContain('async function openBatchDetailDialog')
    const detailBlock = admin.slice(admin.indexOf('async function openBatchDetailDialog'), admin.indexOf('function openQuickAdd'))
    expect(detailBlock).not.toContain('batchRows.value = []')
    expect(detailBlock).not.toContain('quickSearch')
    expect(detailBlock).not.toContain('filter.oem2')
    expect(admin).toContain("t('pub.batchDetailClose')")
  })

  it('查看弹窗交叉引用支持分页且显示总数，避免超过 100 条时静默截断', () => {
    expect(admin).toContain('batchDetailXrefTotal')
    expect(admin).toContain('onBatchDetailPageChange')
    expect(admin).toContain('data-testid="batch-detail-xrefs-pager"')
    expect(admin).toContain("t('pub.batchDetailXrefsTotal'")
    expect(admin).toContain('batchDetailXrefSeq')
    expect(admin).toContain('pageSize: 100')
  })

  it('单 OEM 配对超过 30 条时提示表格仅展示前 30 条', () => {
    expect(admin).toContain('batchTruncatedOrderCount')
    expect(admin).toContain('data-testid="batch-truncated-hint"')
    expect(admin).toContain("t('pub.batchTruncatedHint'")
    expect(admin).toContain('r.totalPairs ?? 0) > 30')
  })

  it('大批量 OEM 分批并发查询，带模态进度条与取消且不误报登录过期', () => {
    expect(admin).toContain('const BATCH_CHUNK_SIZE = 80')
    expect(admin).toContain('const BATCH_CONCURRENCY = 2')
    expect(admin).toContain('data-testid="batch-progress-dialog"')
    expect(admin).toContain('data-testid="batch-progress-cancel-btn"')
    expect(admin).toContain('function cancelBatchLookup')
    expect(admin).toContain('batchCancelCtrl.value?.abort()')
    const api = read('src/api/index.ts')
    expect(api).toContain('timeout: timeoutMs ?? 60000')
    const zh = read('src/i18n/locales/zh-CN.ts')
    expect(zh).not.toContain("info_043: '登录已过期")
    expect(zh).toContain('请求超时')
  })

  it('清空按钮清理批量上下文', () => {
    // 覆盖: AC-8 清空后批量结果、统计全部清除
    const clearBlock = admin.slice(admin.indexOf('function clearBatch'), admin.indexOf('// 仅从本次结果列表移出该行'))
    expect(clearBlock).toContain('batchRows.value = []')
    expect(clearBlock).toContain('batchRemovedKeys.value = new Set()')
    expect(clearBlock).toContain('batchTotal.value = 0')
    expect(admin).toContain('data-testid="batch-clear-btn"')
  })

  it('快捷新建复用完整产品表单，MR.1 与 OEM 2 均非必填且支持交叉引用 OEM NO.3 兜底', () => {
    // 覆盖: AC-9 完整字段与图片在同一流程内；ADR #69 收口为仅嵌入模式且只写 catalog
    // 覆盖: 本次迭代取消 OEM 2 必填、放开 MR.1；catalog 非空唯一锚点由 OEM2 → MR.1 → 交叉 OEM NO.3 兜底
    const dialog = admin.slice(admin.indexOf('v-model="quickAddVisible"'))
    expect(dialog).toContain('<AdminProductFormView')
    expect(dialog).toContain(':initial-oem="quickAddSourceOem"')
    expect(dialog).not.toContain('embedded')
    expect(form).not.toContain(':disabled="true"')
    // 旧 key 名沿用但文案已去掉「(必填)」
    expect(read('src/i18n/locales/zh-CN.ts')).toContain("oem_required: 'OEM 2'")
    expect(read('src/i18n/locales/en-US.ts')).toContain("oem_required: 'OEM 2'")
    expect(form).toContain("t('admin.productformview.mr1_optional')")
    expect(form).toContain("t('admin.productformview.error.anchor_required')")
    expect(form).toContain('const anchorInput = form.oem2?.trim() || form.mr1?.trim() || String(validXrefs[0]?.oemNo3 ?? \'\').trim()')
    expect(form).toContain("t('admin.productformview.error.conflict_xref_occupied')")
    expect(form).toContain("t('admin.productformview.error.conflict_mr1_occupied')")
    // 图片槽位随完整表单一起提供（本地暂存 + 创建成功后上传 catalog），不另开页面
    expect(form).toContain('pendingPrimaryPreview')
    expect(form).toContain('pendingDetailPreviews')
    expect(form).not.toContain('imageApi')
    expect(form).not.toContain('props.embedded')
    // 基础信息即可保存：未填完的 xref 草稿行在提交前过滤，避免 DB NOT NULL 23502
    expect(form).toContain('validXrefs')
    // 快捷添加必须写入正式目录 catalog（主列表/批量查询/公开搜索同源），不能只写 legacy products
    expect(form).toContain('oemCatalogApi.create(payload')
    expect(form).toContain('oemCatalogApi.uploadImage(anchor')
    // 快捷添加锚点优先级与后端 ResolveManualCatalogAnchor 一致
    expect(form).toContain('oemNo1: anchorInput')
    expect(form).not.toContain('::placeholder')
  })

  it('产品管理页 OEM Brand / OEM NO 3 一行一个配对且尺寸为单值 ± 容差', () => {
    // 客户反馈「OEM Brand 和 OEM NO3 还是一行展示多个」：改为按 oemRefs 逐配对展开独立行
    expect(admin).toContain('const expandedItems = computed<ExpandedProductRow[]>')
    expect(admin).toContain(':data="expandedItems"')
    expect(admin).toContain('@selection-change="onExpandedSelectionChange"')
    expect(admin).not.toContain('usePairedOemRefs')
    expect(admin).toContain('{{ row.oemBrand || \'—\' }}')
    expect(admin).toContain('{{ row.oemNo3 || \'—\' }}')
    expect(admin).not.toContain('advFilter.d1Min')
    expect(admin).not.toContain('advFilter.d4Max')
    expect(admin).toContain("['d1', 'd2', 'd3', 'd4', 'h1', 'h2', 'h3', 'h4']")
    // 单产品配对超过 30 行时不再只是隐藏：提供「查看全部配对」分页弹窗
    expect(admin).toContain('data-testid="main-view-all-pairs-btn"')
    expect(admin).toContain('data-testid="main-all-pairs-dialog"')
    expect(admin).toContain('data-testid="main-all-pairs-pager"')
    expect(admin).toContain('const PAIR_DIALOG_PAGE_SIZE = 100')
    expect(admin).toContain('function openPairDialog(row: ExpandedProductRow)')
    expect(admin).toContain('_totalPairs: pairs.length')
  })

  it('正式数据缺少 OEM NO.2 时显示不可用说明且不提交筛选值', () => {
    // 正式数据没有 OEM NO.2，不能让用户提交一个必然返回零结果的条件。
    expect(view).toContain("{ key: 'oemNo2',       label: 'OEM 2 NO.'")
    expect(view).toContain('data-testid="oem-no2-disabled-input"')
    expect(view).toContain('data-testid="oem-no2-unavailable"')
    // 请求体在 doSearch 内先组装为 requestBody（用于同键去重），再交给 searchWithFallback
    const requestBlock = view.slice(view.indexOf('const requestBody = {'), view.indexOf('const requestKey = JSON.stringify(requestBody)'))
    expect(requestBlock).not.toContain('oemNo2: advancedForm.oemNo2')
  })

  it('公开高级搜索将 D4/H4 从链接状态和表单一路提交到搜索请求', () => {
    const requestBlock = view.slice(view.indexOf('const requestBody = {'), view.indexOf('const requestKey = JSON.stringify(requestBody)'))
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

  it('批量结果渲染上限、重复预览口径与操作列不换行（极端大数据保护）', () => {
    // 400 个重复高配对 OEM 后端最多返回 12000 行，必须限制渲染量并给出明确提示
    expect(admin).toContain('const BATCH_RENDER_LIMIT = resolveBatchRenderLimit()')
    expect(admin).toContain("from '@/config/runtime'")
    expect(admin).toContain('const renderedBatchRows = computed(() => visibleBatchRows.value.slice(0, BATCH_RENDER_LIMIT))')
    expect(admin).toContain(':data="windowedBatchRows"')
    expect(admin).toContain('data-testid="batch-render-hint"')
    expect(admin).toContain("t('pub.batchRenderTruncated'")
    // 预览重复数与结果表标红使用同一规范化口径（大小写/符号差异也算重复）
    expect(admin).toContain("const keys = oems.map((s) => s.replace(/[^A-Za-z0-9]/g, '').toUpperCase() || s.toUpperCase())")
    expect(admin).toContain('const unique = new Set(keys)')
    // 主列表操作列按钮不再换行截断
    expect(admin).toContain('class-name="admin-action-col"')
    expect(admin).toContain(':deep(.admin-action-col .cell)')
  })

  it('批量结果表虚拟滚动：行数超阈值只渲染视口窗口，占位行恒定 32px 不参与绘制', () => {
    // 300-500 个粘贴项展开后 600-1000 行 ≈ 8-9 万 DOM 节点，全屏切换的 PrePaint/Paint 随总行数线性放大；
    // 窗口化渲染让 DOM 恒定为视口行数，切回全屏/退出不再随数据量变卡
    expect(admin).toContain('const BATCH_VIRTUAL_THRESHOLD = 200')
    expect(admin).toContain('const BATCH_VIRTUAL_OVERSCAN = 24')
    // 窗口行数与视口无关：按 clientHeight 动态计算会让全屏↔内联切换改变窗口 → EP 表体整批重渲染（卡顿）
    expect(admin).toContain('const BATCH_WINDOW_ROWS = 80')
    expect(admin).toContain('const visible = Math.max(BATCH_WINDOW_ROWS, needed)')
    // 滚动回调同步更新（不走 rAF）：快速变向滚动时 rAF 会多滞后一帧导致视口露出占位空白
    expect(admin).toContain('// 同步更新（不走 rAF）')
    expect(admin).not.toContain('requestAnimationFrame(updateBatchWindow)')
    expect(admin).toContain('const batchVirtualEnabled = computed(() => renderedBatchRows.value.length > BATCH_VIRTUAL_THRESHOLD)')
    // 占位行用单个大行撑住缺口高度（:row-style 内联下发），DOM 恒定不随总行数增长
    expect(admin).toContain('const windowedBatchRows = computed<BatchTableRow[]>')
    expect(admin).toContain('__padHeight: start * BATCH_TABLE_ROW_HEIGHT')
    expect(admin).toContain('(rows.length - end) * BATCH_TABLE_ROW_HEIGHT')
    expect(admin).toContain('function batchRowStyle({ row }: { row: BatchTableRow })')
    expect(admin).toContain(':row-style="batchRowStyle"')
    // 占位行不渲染操作按钮组件实例（el-button 每行多个，900 行时是主要组件开销）
    expect(admin).toContain('function updateBatchWindow()')
    expect(admin).toContain('function resetBatchTableView()')
    // 占位行仅撑高度：行类名 batch-pad-row、恒定 32px、内容 visibility:hidden 不产生绘制碎片
    expect(admin).toContain("if (row.__pad) return 'batch-pad-row'")
    expect(admin).toContain('.batch-hit-section :deep(.el-table .batch-pad-row > td)')
    expect(admin).toContain('.batch-hit-section :deep(.el-table .batch-pad-row .cell)')
    expect(admin).toContain('visibility: hidden;')
    // 行高严格一致：标签默认高度会把重复行撑到 32.75px，占位估算按 32px/行会漂移
    expect(admin).toContain('.batch-hit-section :deep(.el-table .cell .el-tag)')
    expect(admin).toContain('vertical-align: top;')
    // 占位行不渲染操作按钮组件实例（el-button 每行多个，900 行时是主要组件开销）
    expect(admin).toContain('<div v-if="!row.__pad" class="flex items-center gap-0.5">')
    // 滚动/容器尺寸变化驱动窗口更新，组件卸载时解绑监听
    expect(admin).toContain("wrap.addEventListener('scroll', onBatchTableScroll, { passive: true })")
    expect(admin).toContain('batchScrollRo = new ResizeObserver(() => updateBatchWindow())')
    expect(admin).toContain('batchScrollWrap?.removeEventListener(\'scroll\', onBatchTableScroll)')
    expect(admin).toContain('batchScrollRo?.disconnect()')
    // 新查询/清空后窗口与滚动复位
    expect(admin).toContain('resetBatchTableView()')
  })

  it('批量查询完毕后原地全屏展示结果，复用现有布局并可退出', () => {
    // 覆盖: 本次迭代「查询完毕后直接全屏显示一个界面进行处理」，不另开页面增加认知负担
    const searchBlock = admin.slice(admin.indexOf('async function doBatchSearch'), admin.indexOf('function exitBatchFullscreen'))
    expect(searchBlock).toContain('setBatchFullscreen(true)')
    expect(searchBlock).toContain('batchFullscreen.value = next')
    // 全屏态用内联 style 而非切换祖先 class：class 变更在全局样式下会触发整页 ~7500 元素样式重算（卡顿）
    expect(admin).toContain(":data-batch-fullscreen=\"batchFullscreen ? '1' : undefined\"")
    expect(admin).toContain(':style="batchFullscreenStyle"')
    expect(admin).toContain('const BATCH_FULLSCREEN_STYLE')
    expect(admin).toContain('const batchFullscreenStyle = computed')
    expect(admin).toContain('class="hairline p-3 mb-3 batch-results-section"')
    expect(admin).toContain('class="overflow-x-auto batch-hit-section"')
    expect(admin).toContain('.batch-results-section {')
    expect(admin).toContain('.batch-hit-section {')
    expect(admin).not.toContain("'batch-fullscreen': batchFullscreen")
    expect(admin).not.toContain('.batch-fullscreen {')
    expect(admin).toContain('data-testid="batch-exit-fullscreen-btn"')
    expect(admin).toContain("t('pub.batchExitFullscreen')")
    // 退出全屏后内联结果可一键回到全屏（双向切换，客户退出后不再只能重新查询）
    expect(admin).toContain('function enterBatchFullscreen()')
    expect(admin).toContain('data-testid="batch-enter-fullscreen-btn"')
    expect(admin).toContain("t('pub.batchEnterFullscreen')")
    expect(admin).toContain("window.addEventListener('keydown', onBatchFullscreenKeydown)")
    expect(admin).toContain("window.removeEventListener('keydown', onBatchFullscreenKeydown)")
    // 全屏结果区占满视口高度：flex 列布局 + 表格恒定 height=100%，容器高度按模式/行数由内联 style 决定
    //   WHY 不再切 :height/:max-height prop：EP 每次 prop 变化会触发多轮整表强制重排，切换全屏卡顿
    expect(admin).toContain('height="100%"')
    expect(admin).not.toContain(":height=\"batchFullscreen")
    expect(admin).not.toContain(':max-height="batchFullscreen')
    expect(admin).toContain(':style="batchHitSectionStyle"')
    expect(admin).toContain('const batchHitSectionStyle = computed')
    expect(admin).not.toContain('.batch-fullscreen [data-testid="batch-hit-section"]')
    expect(admin).not.toContain(':deep(.batch-fullscreen')
    expect(admin).not.toContain('batchTableStyle')
    // 全屏期间用外层 flow 容器钉住进入前高度，避免结果区脱离文档流导致下方主列表重排（退出/进入卡顿主因）
    expect(admin).toContain('class="batch-results-flow"')
    expect(admin).toContain(':style="batchFlowStyle"')
    expect(admin).toContain('ref="batchSectionRef"')
    expect(admin).toContain('const batchInlineReserveHeight = ref(0)')
    expect(admin).toContain('const batchFlowStyle = computed')
    expect(admin).toContain('function setBatchFullscreen(next: boolean)')
    expect(admin).toContain('setBatchFullscreen(true)')
    expect(admin).toContain('setBatchFullscreen(false)')
    // 常驻合成层避免每次全屏切换销毁/重建层并连带主列表整页重排层化
    expect(admin).toContain('will-change: transform')
    // 全新查询：先按内联态渲染量出真实高度再切全屏，首次退出全屏同样不移动主列表
    const searchFn = admin.slice(admin.indexOf('async function doBatchSearch'), admin.indexOf('function setBatchFullscreen'))
    expect(searchFn).toContain('await nextTick()')
    expect(searchFn).toContain('setBatchFullscreen(true)')
    expect(searchFn).not.toContain('batchInlineReserveHeight.value = 0')
  })

  it('全屏 Esc 分层：弹窗/进度条/抽屉打开时不同时关闭全屏', () => {
    const keyBlock = admin.slice(admin.indexOf('function onBatchFullscreenKeydown'), admin.indexOf('function clearBatch'))
    expect(keyBlock).toContain('!catalogEditOpen.value')
    expect(keyBlock).toContain('!batchDetailOpen.value')
    expect(keyBlock).toContain('!quickAddVisible.value')
    expect(keyBlock).toContain('!batchDialogOpen.value')
    expect(keyBlock).toContain('!batchProgressOpen.value')
    expect(keyBlock).toContain('!pairDialogOpen.value')
    expect(keyBlock).toContain('!historyOpen.value')
  })

  it('新增产品/编辑保存后的批量刷新保留当前全屏与已移除集合，不误发查询', () => {
    // 覆盖: 从右上角「新增产品」建档后不再误弹「请先粘贴 OEM 号」或强行全屏；批量快捷添加/抽屉保存仍在原位刷新
    const savedBlock = admin.slice(admin.indexOf('async function onFullProductSaved'), admin.indexOf('function parseChangedFields'))
    expect(savedBlock).toContain('await refreshBatchResults()')
    expect(savedBlock).not.toContain('doBatchSearch()')
    expect(savedBlock).toContain('await load()')
    const refreshBlock = admin.slice(admin.indexOf('async function refreshBatchResults'), admin.indexOf('function onBatchFullscreenKeydown'))
    expect(refreshBlock).toContain('batchTotal.value <= 0')
    expect(refreshBlock).toContain('await runBatchLookup(oems)')
    expect(refreshBlock).toContain('batchRemovedKeys.value = removedSnapshot')
    const saveCatchBlock = admin.slice(admin.indexOf('async function saveCatalogEdit'), admin.indexOf('function viewCatalogProduct'))
    // 编辑/MR.1 保存后仅局部刷新受影响行：全量 refreshBatchResults 在粘贴项 >80 时会弹分块查询进度窗，打扰且无必要
    expect(saveCatchBlock).not.toContain('await refreshBatchResults()')
    expect(saveCatchBlock).toContain('await refreshBatchRowsForProduct(catalogEditOemNo1.value)')
    const localRefreshBlock = admin.slice(admin.indexOf('async function refreshBatchRowsForProduct'), admin.indexOf('function onBatchFullscreenKeydown'))
    expect(localRefreshBlock).toContain('oemCatalogApi.batchLookup(inputs)')
    // 局部刷新不弹进度窗、不置 batchLoading、失败静默
    expect(localRefreshBlock).not.toContain('batchProgressOpen.value = true')
    expect(localRefreshBlock).not.toContain('batchLoading.value = true')
    expect(localRefreshBlock).toContain('batchRows.value = next')
  })
})
