<script setup lang="ts">
// Day 9: 后台产品管理列表
//   - 高级搜索 (17 字段 + 尺寸范围 + 批量 OEM)
//   - 关键字段筛选 + 分页
//   - 行操作: 编辑 / 软删 / 恢复 / 查看历史
//   - 批量对比
import { ref, reactive, computed, onMounted, onBeforeUnmount, watch } from 'vue'
import { useRouter } from 'vue-router'
import { useI18n } from 'vue-i18n'
import { ElMessage } from 'element-plus'
import { adminProductApi, oemCatalogApi } from '@/api'
import type { AdminSearchRequest, ProductListItem, ProductHistoryItem, BatchLookupRow } from '@/api/types'
import { formatDimensionMm } from '@/utils/format-dimension'
import { useCompareStore } from '@/composables/useCompareStore'
import { consumeAdminProductListState, saveAdminProductListState, clearAdminProductListState } from '@/utils/admin-product-list-state'
import { createCatalogSuggester } from '@/utils/catalog-suggest'
import AdminProductFormView from '@/views/admin/AdminProductFormView.vue'

const { t } = useI18n()
const router = useRouter()
const compareStore = useCompareStore()


const loading = ref(false)
// V24-F101 (P2-2, 规则 8): 加 loadError, 列表加载失败时显示重试 UI
const loadError = ref<string | null>(null)
const items = ref<ProductListItem[]>([])
const total = ref(0)
const page = ref(1)
const pageSize = ref(50)
const hasMore = ref(false)
const countModeUsed = ref('exact')

// 列设置：尺寸、介质和 OEM 关联字段是产品管理的核心信息，始终显示；仅把低频包装字段收进“全部列”。
const showAllColumns = ref(false)

// 筛选条件 (精简版, 完整 17 字段版在抽屉)
const filter = reactive<AdminSearchRequest>({
  page: 1,
  pageSize: 50,
  countMode: 'exact',
  pagingMode: 'offset',
  sizeTolerance: 5,
  sortBy: 'updated_at',
  sortDesc: true
})

// 抽屉筛选 (高级)
const drawerOpen = ref(false)
const advFilter = reactive<AdminSearchRequest>({})
const catalogOemNo3 = ref('')
const advTextKeys = ['productName1', 'productName2', 'oemBrand', 'machineBrand', 'machineModel', 'modelName', 'engineBrand', 'engineType', 'mediaName', 'mediaModel', 'sealingMaterial', 'efficiency1', 'd7Thread', 'd8Thread'] as const
let advTextTimer: ReturnType<typeof setTimeout> | null = null
let suppressAdvTextWatch = false
let lastAdvTextSnapshot = ''

const catalogEditOpen = ref(false)
const catalogEditLoading = ref(false)
const catalogEditSaving = ref(false)
const catalogEditOemNo1 = ref('')
const catalogEditRowVersion = ref<string | null>(null)
const catalogEditReason = ref('')
const catalogEditForm = reactive<Record<string, string>>({
  productName1: '', oemBrand: '', oemNo3: '', oem2: '', type: '', d1: '', d2: '', d3: '', d4: '', h1: '', h2: '', h3: '', h4: '',
  d7: '', d8: '', media: '', mediaModel: '', sealingMaterial: '', efficiency1: '', efficiency2: '', remark: ''
})
const catalogEditImages = ref<import('@/api/types').OemCatalogImage[]>([])
const catalogEditImageLoading = ref(false)
const catalogEditImageSaving = ref(false)
const catalogEditTab = ref('basic')

// 从产品列表打开详情后返回时恢复筛选与分页；一次性消费，避免之后直接进入列表意外套用旧条件。
const returnState = consumeAdminProductListState()
if (returnState) {
  Object.assign(filter, returnState.filter)
  page.value = returnState.page
  pageSize.value = returnState.pageSize
  drawerOpen.value = returnState.drawerOpen
  catalogOemNo3.value = returnState.catalogOemNo3
}
const restoredReturnState = Boolean(returnState)

// 历史抽屉
const historyOpen = ref(false)
const historyItems = ref<ProductHistoryItem[]>([])
// Day 9.4: cursor 累积 + 加载更多
const historyNextCursor = ref<string | null>(null)
const historyHasMore = ref(false)
// Day 9.3: 历史分页响应 (含 total, 反映筛选后真实条数)
const historyTotal = ref(0)
// Day 9.3: 筛选条件变化时存 localStorage (放在 historyFilter 定义之后)
// Day 9.2: 历史抽屉筛选 (changeType / since / until / limit)
const historyFilter = reactive<{
  changeType: string
  since: string
  until: string
  limit: number
}>({ changeType: '', since: '', until: '', limit: 50 })
const historyLoading = ref(false)
// Day 9.3: history 筛选条件 localStorage 持久化 (跨产品查看时保留)
const HISTORY_FILTER_KEY = 'sakura_admin_history_filter'
const resetHistoryFilter = () => {
  historyFilter.changeType = ''
  historyFilter.since = ''
  historyFilter.until = ''
  historyFilter.limit = 50
  saveHistoryFilter()
}
function saveHistoryFilter() {
  // WHY: 隐私模式/存储满时 localStorage 可能抛异常, 静默忽略 (筛选偏好写入失败不影响功能)
  try {
    localStorage.setItem(HISTORY_FILTER_KEY, JSON.stringify({...historyFilter}))
  } catch { /* 静默忽略 localStorage 写入异常 */ }
}
function loadHistoryFilter() {
  try {
    const raw = localStorage.getItem(HISTORY_FILTER_KEY)
    if (!raw) return
    const saved = JSON.parse(raw)
    if (typeof saved.changeType === 'string') historyFilter.changeType = saved.changeType
    if (typeof saved.since === 'string') historyFilter.since = saved.since
    if (typeof saved.until === 'string') historyFilter.until = saved.until
    if (typeof saved.limit === 'number') historyFilter.limit = saved.limit
  } catch {
    // WHY: localStorage 数据可能被篡改/损坏导致 JSON.parse 抛错, 静默降级为默认筛选
  }
}
loadHistoryFilter()
// Day 9.3: 筛选条件变化时存 localStorage
watch(historyFilter, () => saveHistoryFilter(), { deep: true })
// (上面这行是第 2 个 watch,删除后保留 1 个)

// 批量选择
const selected = ref<ProductListItem[]>([])

// P2.7: 产品状态变更 (停售/恢复) 统一 loading, 防止重复点击

// P2-8.1: 列表请求取消控制器
//   快速翻页/筛选切换时取消上一次未完成请求, 避免并发竞争导致旧结果覆盖新结果
let loadAbort: AbortController | null = null
let requestSequence = 0

async function load() {
  // P2-8.1: 取消上一次未完成的列表请求
  loadAbort?.abort()
  const requestId = ++requestSequence
  const myAbort = new AbortController()
  loadAbort = myAbort
  loading.value = true
  // V24-F101 (P2-2, 规则 8): 清除上次的 loadError (重试场景)
  loadError.value = null
  try {
    const req = {
      q: filter.oem2 || undefined,
      productName1: filter.productName1 || undefined,
      productName2: filter.productName2,
      oemBrand: filter.oemBrand,
      oemNo3: filter.oem3Batch,
      machineBrand: filter.machineBrand,
      machineModel: filter.machineModel,
      modelName: filter.modelName,
      engineBrand: filter.engineBrand,
      engineType: filter.engineType,
      media: filter.mediaName,
      mediaModel: filter.mediaModel,
      sealingMaterial: filter.sealingMaterial,
      efficiency1: filter.efficiency1,
      d7Thread: filter.d7Thread,
      d8Thread: filter.d8Thread,
      type: filter.type,
      sizeTolerance: filter.sizeTolerance,
      ...Object.fromEntries(['d1', 'd2', 'd3', 'd4', 'h1', 'h2', 'h3', 'h4'].map((key) => [
        key, filter[key as keyof AdminSearchRequest]
      ])),
      page: page.value,
      pageSize: pageSize.value
    }
    const data = await oemCatalogApi.productManagement(req, myAbort.signal)
    if (requestId !== requestSequence) return
    items.value = data.items as unknown as ProductListItem[]
    total.value = Math.max(0, data.total ?? 0)
    hasMore.value = page.value * pageSize.value < total.value
    countModeUsed.value = 'exact'
  } catch (e: any) {
    // P2-8.1: 请求被取消时静默返回 (用户主动翻页/筛选切换/卸载组件触发)
    if (e?.code === 'ERR_CANCELED' || e?.name === 'CanceledError') return
    if (requestId !== requestSequence) return
    // V24-F101 (P2-2, 规则 8): 显式记录 loadError, 让表格上方显示重试 UI
    loadError.value = e?.response?.data?.detail || e?.response?.data?.message || e?.message || t('admin.productsview.string.load_failed')
  } finally {
    // P2-8.1: 仅当前请求未被新请求取代时才重置 loading, 避免旧请求 finally 覆盖新请求的 loading 状态
    if (loadAbort === myAbort) loading.value = false
  }
}

function quickSearch(triggerRowLookup = true) {
  page.value = 1
  load()
  // 客户第 3 图诉求：顶部 OEM 搜索也改用「逐一列出」的逐行明细结果区（场景二）。
  // 无 OEM 关键词时清空逐行结果区，避免残留上一次批量/搜索结果。
  const oem = filter.oem2?.trim()
  if (triggerRowLookup && oem) {
    void runBatchLookup([oem])
  } else {
    batchTotal.value = 0
    batchRows.value = []
    batchRemovedKeys.value = new Set()
  }
}

// 客户在 OEM 搜索框输入单个号时，后端把 oemRefs 收敛为与搜索词命中的「品牌↔号码」配对；
// 仅当配对数量可控（≤5）时按对分行展示，避免无搜索词的全量浏览撑爆表格。
function usePairedOemRefs(row: ProductListItem): boolean {
  return Boolean(
    filter.oem2?.trim() &&
    Array.isArray(row.oemRefs) &&
    row.oemRefs.length > 0 &&
    row.oemRefs.length <= 5
  )
}

type CatalogTypeaheadField = Parameters<typeof oemCatalogApi.productManagementTypeahead>[0]

// 联想失败只提示一次，避免快速输入时连续弹窗；输入框仍可继续手动提交筛选。
let lastSuggestErrorAt = 0
function notifySuggestError() {
  const now = Date.now()
  if (now - lastSuggestErrorAt < 10_000) return
  lastSuggestErrorAt = now
  ElMessage.warning(t('admin.productsview.string.typeahead_failed'))
}

const suggestCatalogField = createCatalogSuggester(
  (field, query, signal) => oemCatalogApi.productManagementTypeahead(field as CatalogTypeaheadField, query, signal).then((result) => result.items),
  { onError: notifySuggestError }
)

// 模板内按字段取缓存函数，保证 el-autocomplete 拿到的回调引用稳定。
const suggestCache = new Map<CatalogTypeaheadField, ReturnType<typeof suggestCatalogField>>()
function catalogSuggest(field: CatalogTypeaheadField) {
  const cached = suggestCache.get(field)
  if (cached) return cached
  const suggest = suggestCatalogField(field)
  suggestCache.set(field, suggest)
  return suggest
}

const suggestOemNo1 = catalogSuggest('oemNo1')

function openAdv() {
  Object.assign(advFilter, filter)
  advFilter.oemBrand = filter.oemBrand
  catalogOemNo3.value = filter.oem3Batch || ''
  drawerOpen.value = true
}

function applyAdv() {
  suppressAdvTextWatch = true
  Object.assign(filter, advFilter)
  filter.oem3Batch = catalogOemNo3.value
  page.value = 1
  lastAdvTextSnapshot = JSON.stringify(advTextKeys.map((key) => advFilter[key] || ''))
  // 应用筛选后保留面板展开，便于连续调整条件并观察结果。
  load()
  queueMicrotask(() => { suppressAdvTextWatch = false })
}

// 文字条件即时搜索；尺寸和车型范围等复杂条件仍由“应用”统一提交，避免输入数字时连续请求。
watch(advFilter, () => {
  if (!drawerOpen.value || suppressAdvTextWatch) return
  const snapshot = JSON.stringify(advTextKeys.map((key) => advFilter[key] || ''))
  if (snapshot === lastAdvTextSnapshot) return
  lastAdvTextSnapshot = snapshot
  if (advTextTimer) clearTimeout(advTextTimer)
  advTextTimer = setTimeout(() => {
    for (const key of advTextKeys) filter[key] = advFilter[key]
    filter.oem3Batch = catalogOemNo3.value
    page.value = 1
    load()
  }, 300)
}, { deep: true })

// 清空 = 恢复默认条件并立即刷新，同时丢弃可能残留的详情返回上下文。
function clearFilters() {
  if (advTextTimer) clearTimeout(advTextTimer)
  for (const key of Object.keys(filter)) delete (filter as Record<string, unknown>)[key]
  Object.assign(filter, {
    page: 1,
    pageSize: pageSize.value,
    countMode: 'exact',
    pagingMode: 'offset',
    sizeTolerance: 5,
    sortBy: 'updated_at',
    sortDesc: true
  })
  for (const key of Object.keys(advFilter)) delete (advFilter as Record<string, unknown>)[key]
  catalogOemNo3.value = ''
  page.value = 1
  clearAdminProductListState()
  load()
}

function newProduct() {
  ElMessage.info(t('admin.productsview.string.oem_dir_notice'))
}

function resetCatalogEditForm() {
  for (const key of Object.keys(catalogEditForm)) catalogEditForm[key] = ''
  catalogEditReason.value = ''
  catalogEditRowVersion.value = null
  catalogEditImages.value = []
  catalogEditTab.value = 'basic'
}

async function loadCatalogImages() {
  if (!catalogEditOemNo1.value) return
  catalogEditImageLoading.value = true
  try { catalogEditImages.value = await oemCatalogApi.listImages(catalogEditOemNo1.value) }
  catch (error: any) { ElMessage.error(error?.response?.data?.detail || error?.message || t('admin.productsview.string.cat_img_load_failed')) }
  finally { catalogEditImageLoading.value = false }
}

async function uploadCatalogImage(slot: number, event: Event) {
  const file = (event.target as HTMLInputElement).files?.[0]
  if (!file || !catalogEditOemNo1.value) return
  catalogEditImageSaving.value = true
  try {
    await oemCatalogApi.uploadImage(catalogEditOemNo1.value, slot, file)
    await loadCatalogImages()
    ElMessage.success(t('admin.productsview.string.cat_img_saved'))
  } catch (error: any) { ElMessage.error(error?.response?.data?.detail || error?.message || t('admin.productsview.string.cat_img_save_failed')) }
  finally { catalogEditImageSaving.value = false; (event.target as HTMLInputElement).value = '' }
}

async function removeCatalogImage(slot: number) {
  if (!catalogEditOemNo1.value) return
  catalogEditImageSaving.value = true
  try { await oemCatalogApi.removeImage(catalogEditOemNo1.value, slot); await loadCatalogImages(); ElMessage.success(t('admin.productsview.string.cat_img_deleted')) }
  catch (error: any) { ElMessage.error(error?.response?.data?.detail || error?.message || t('admin.productsview.string.cat_img_delete_failed')) }
  finally { catalogEditImageSaving.value = false }
}

async function editProduct(row: ProductListItem) {
  if (!row.isCatalog) {
    if (row.id) void router.push(`/admin/products/${row.id}/edit`)
    return
  }
  if (!row.oemNoDisplay) return
  catalogEditOpen.value = true
  catalogEditLoading.value = true
  resetCatalogEditForm()
  try {
    const detail = await oemCatalogApi.detail(row.oemNoDisplay)
    catalogEditOemNo1.value = detail.oemNo1Display
    catalogEditRowVersion.value = detail.overrideRowVersion
    const spec = detail.specPayload ?? {}
    const override = detail.overrideValues ?? {}
    const read = (key: string, specKey = key) => {
      const value = override[key] ?? spec[specKey]
      return value === null || value === undefined ? '' : String(value)
    }
    catalogEditForm.productName1 = read('productName1', '') || String((detail.productNameCandidates as string[] | undefined)?.[0] ?? '')
    catalogEditForm.type = read('type', '')
    for (const key of ['d1', 'd2', 'd3', 'd4', 'h1', 'h2', 'h3', 'h4', 'd7', 'd8', 'media']) catalogEditForm[key] = read(key)
    catalogEditForm.mediaModel = read('mediaModel', 'media_model')
    catalogEditForm.sealingMaterial = read('sealingMaterial', 'seal_material')
    catalogEditForm.efficiency1 = read('efficiency1', 'efficiency_1')
    catalogEditForm.efficiency2 = read('efficiency2', 'efficiency_2')
    catalogEditForm.remark = read('remark')
    await loadCatalogImages()
  } catch (error: any) {
    catalogEditOpen.value = false
    ElMessage.error(error?.response?.data?.detail || error?.message || t('admin.productsview.string.cat_edit_load_failed'))
  } finally {
    catalogEditLoading.value = false
  }
}

async function saveCatalogEdit() {
  if (!catalogEditOemNo1.value) return
  catalogEditSaving.value = true
  try {
    const values = Object.fromEntries(Object.entries(catalogEditForm).map(([key, value]) => [key, value.trim() || null]))
    await oemCatalogApi.updateOverride(catalogEditOemNo1.value, {
      values,
      rowVersion: catalogEditRowVersion.value,
      changeReason: catalogEditReason.value.trim() || null
    })
    catalogEditOpen.value = false
    ElMessage.success(t('admin.productsview.string.cat_override_saved'))
    await load()
  } catch (error: any) {
    if (error?.response?.status === 409 || error?.response?.data?.code === 'CATALOG_OVERRIDE_CONFLICT') {
      ElMessage.error(t('admin.productsview.string.cat_override_conflict'))
    } else {
      ElMessage.error(error?.response?.data?.detail || error?.message || t('admin.productsview.string.cat_override_save_failed'))
    }
  } finally {
    catalogEditSaving.value = false
  }
}

function viewCatalogProduct(row: ProductListItem) {
  saveAdminProductListState({
    filter: { ...filter },
    page: page.value,
    pageSize: pageSize.value,
    drawerOpen: drawerOpen.value,
    catalogOemNo3: catalogOemNo3.value
  })
  void router.push({ path: '/admin/oem-catalog', query: { oemNo1: row.oemNoDisplay } })
}

// 当前查看历史的产品 id (用于筛选条件变化时 reload)
const currentHistoryProductId = ref<number | null>(null)

async function viewHistory(row: ProductListItem) {
  // Day 9.2: 用 historyFilter 调 API (支持 changeType/since/until/limit)
  //   打开抽屉前先 load, 避免空闪烁
  //   Day 9.4: 切换产品时重置 cursor, 不然下一页的 cursor 是上个产品的
  if (row.isCatalog) return
  currentHistoryProductId.value = row.id
  historyNextCursor.value = null
  historyHasMore.value = false
  historyOpen.value = true
  await loadHistory(row.id)
}

async function reloadCurrentHistory() {
  // Day 9.2: 筛选项 change 时自动 reload
  if (currentHistoryProductId.value !== null) {
    await loadHistory(currentHistoryProductId.value)
  }
}

async function loadHistory(productId: number, append = false) {
  historyLoading.value = true
  try {
    const params: any = { limit: historyFilter.limit }
    if (historyFilter.changeType) params.changeType = historyFilter.changeType
    if (historyFilter.since) params.since = new Date(historyFilter.since).toISOString()
    if (historyFilter.until) params.until = new Date(historyFilter.until).toISOString()
    if (append && historyNextCursor.value) params.cursor = historyNextCursor.value
    const result = await adminProductApi.history(productId, params)
    if (append) {
      historyItems.value = historyItems.value.concat(result.items)
    } else {
      historyItems.value = result.items
    }
    historyTotal.value = result.total
    // Day 9.4: 翻页 cursor
    historyNextCursor.value = result.nextCursor ?? null
    historyHasMore.value = !!result.nextCursor
  } catch (e: any) {
    // V24-F101 (P2-2, 规则 8): 历史加载失败时显式提示, 不再静默吞
    ElMessage.error(e?.response?.data?.message || e?.message || t('admin.productsview.string.history_load_failed'))
  } finally {
    historyLoading.value = false
  }
}

async function loadMoreHistory() {
  if (!historyHasMore.value || historyLoading.value) return
  if (currentHistoryProductId.value == null) return
  await loadHistory(currentHistoryProductId.value, true)
}

function batchCompare() {
  const oemNo1 = selected.value.filter((row) => row.isCatalog).map((row) => row.oemNoDisplay).filter(Boolean)
  if (oemNo1.length < 2) {
    ElMessage.warning(t('admin.productsview.string.compare_min'))
    return
  }
  if (oemNo1.length > 6) {
    ElMessage.warning(t('admin.productsview.string.compare_max'))
    return
  }
  void router.push({ path: '/admin/oem-compare', query: { oemNo1 } })
}

// ===== 批量粘贴 OEM 查询（从公开 Product 页迁移到后台产品管理页）=====
//   WHY: 客户在后台管理产品时批量核对 OEM 是否存在，命中可直接定位到列表，未命中可快捷补录。
const batchDialogOpen = ref(false)
const batchInput = ref('')
const batchLoading = ref(false)
const batchError = ref('')
// 逐行明细结果（按粘贴顺序，每个 OEM 命中多条「品牌↔号码」配对时全部展开）
const batchRows = ref<BatchLookupRow[]>([])
const batchTotal = ref(0)
const batchHits = ref(0)
const batchMiss = ref(0)
const batchElapsedMs = ref(0)
// 「移除」仅从本次结果列表移出该行（方便筛选/对比），绝不删除目录产品
const batchRemovedKeys = ref<Set<string>>(new Set())
const quickAddVisible = ref(false)
const quickAddSourceOem = ref('')
const batchParsedPreview = computed(() => {
  const oems = batchInput.value.split(/[\t\n,;]+/).map((s) => s.trim()).filter(Boolean)
  const unique = [...new Set(oems)]
  return { raw: oems.length, unique: unique.length, duplicates: oems.length - unique.length }
})
function batchRowKey(row: BatchLookupRow): string {
  return `${row.order}|${row.oemNo3 ?? ''}|${row.oemNo1 ?? ''}|${row.oemBrand ?? ''}`
}
function batchRowClassName({ row }: { row: BatchLookupRow }): string {
  return row.hit ? '' : 'batch-miss-row'
}
const visibleBatchRows = computed(() => batchRows.value.filter((r) => !batchRemovedKeys.value.has(batchRowKey(r))))
const batchHitRows = computed(() => visibleBatchRows.value.filter((r) => r.hit))
const batchMissRows = computed(() => visibleBatchRows.value.filter((r) => !r.hit))
// WHY: 「移除」只从本次结果列表移出，客户移错时必须能按原顺序加回；仅操作本地 Set，不重新查询、不写库
const removedBatchRows = computed(() => batchRows.value.filter((r) => batchRemovedKeys.value.has(batchRowKey(r))))
// 大量移除时只渲染前 20 个逐行加回按钮，其余用「全部加回」，避免一次性创建上万个 DOM 节点
const removedBatchPreview = computed(() => removedBatchRows.value.slice(0, 20))

function openBatchPaste() {
  batchDialogOpen.value = true
}

async function runBatchLookup(oems: string[]) {
  batchError.value = ''
  if (oems.length === 0) return
  if (oems.length > 500) { ElMessage.error(t('pub.batchTooMany', { count: oems.length })); return }
  batchLoading.value = true
  const t0 = performance.now()
  try {
    // 后台专用逐行明细端点；不动 /api/public/search/batch-oem（Perf 门禁压测靶子）
    const resp = await oemCatalogApi.batchLookup(oems)
    batchRows.value = resp.rows
    batchRemovedKeys.value = new Set()
    batchTotal.value = resp.total
    batchHits.value = resp.hits
    batchMiss.value = resp.miss
    batchElapsedMs.value = Math.round(performance.now() - t0)
  } catch (e: any) {
    batchError.value = e?.message || t('pub.batchQueryFailed')
    batchRows.value = []
    batchTotal.value = 0; batchHits.value = 0; batchMiss.value = 0
  } finally {
    batchLoading.value = false
  }
}

async function doBatchSearch() {
  const oems = [...new Set(batchInput.value.split(/[\t\n,;]+/).map((s) => s.trim()).filter(Boolean))]
  if (oems.length === 0) { ElMessage.warning(t('pub.batchPasteRequired')); return }
  await runBatchLookup(oems)
  if (!batchError.value) batchDialogOpen.value = false
}

function clearBatch() {
  batchInput.value = ''
  batchRows.value = []
  batchRemovedKeys.value = new Set()
  batchError.value = ''
  batchTotal.value = 0; batchHits.value = 0; batchMiss.value = 0; batchElapsedMs.value = 0
}

// 仅从本次结果列表移出该行，方便客户筛选/对比；不调用任何删除产品接口
function removeBatchRow(row: BatchLookupRow) {
  batchRemovedKeys.value.add(batchRowKey(row))
  ElMessage.info(t('pub.batchRowRemoved'))
}

// 仅把该行加回本次结果列表（恢复原粘贴顺序），不触发查询或任何写/删接口
function restoreBatchRow(row: BatchLookupRow) {
  batchRemovedKeys.value.delete(batchRowKey(row))
}

function restoreAllBatchRows() {
  batchRemovedKeys.value = new Set()
}

function isBatchRowInCompare(row: BatchLookupRow): boolean {
  return Boolean(row.oemNo1) && compareStore.catalogState.oemNo1.some(
    (v) => v.trim().toLowerCase() === row.oemNo1!.trim().toLowerCase()
  )
}

function addBatchRowToCompare(row: BatchLookupRow) {
  if (!row.oemNo1) return
  compareStore.addCatalog(row.oemNo1)
}

function locateBatchHit(row: BatchLookupRow) {
  filter.oem2 = row.inputOem
  batchTotal.value = 0
  batchRows.value = []
  quickSearch(false)
}

function openQuickAdd(row: BatchLookupRow) {
  quickAddSourceOem.value = row.inputOem
  quickAddVisible.value = true
}

async function onFullProductSaved() {
  quickAddVisible.value = false
  await doBatchSearch()
  await load()
}

function parseChangedFields(raw?: string): { key: string; oldVal: any; newVal: any }[] {
  if (!raw) return []
  try {
    const obj = JSON.parse(raw)
    if (obj && typeof obj === 'object' && !Array.isArray(obj)) {
      return Object.entries(obj).map(([k, v]) => {
        // 🔧 fix(审查): 兼容两种格式 — 新格式 {Old,New} (Track 双值) / 旧格式平铺新值 (历史数据)
        if (v && typeof v === 'object' && !Array.isArray(v) && 'New' in v) {
          return { key: k, oldVal: (v as any).Old, newVal: (v as any).New }
        }
        return { key: k, oldVal: undefined, newVal: v }
      })
    }
    return []
  } catch {
    return []
  }
}

function fmtDate(iso?: string) {
  if (!iso) return ''
  // 🔧 fix(审查): 后端存 UTC (timestamp without time zone), 补 'Z' 按 UTC 解析再转本地时区 — 此前直接截断, 时区偏移 8h
  try {
    const d = new Date(iso.includes('T') ? iso + 'Z' : iso.replace(' ', 'T') + 'Z')
    if (Number.isNaN(d.getTime())) return iso.substring(0, 16).replace('T', ' ')
    return d.toLocaleString('zh-CN', { hour12: false, year: 'numeric', month: '2-digit', day: '2-digit', hour: '2-digit', minute: '2-digit' })
  } catch {
    return iso.substring(0, 16).replace('T', ' ')
  }
}

function onPageChange(p: number) {
  page.value = p
  load()
}

function onSizeChange(s: number) {
  pageSize.value = s
  page.value = 1
  load()
}

onMounted(() => {
  if (restoredReturnState) {
    // 同步恢复输入框与请求条件后，先恢复原列表；接着重建前进历史，使详情页的“返回”仍可用。
    void router.replace('/admin/products').then(load)
    return
  }
  void load()
})

// P2-8.1: 组件卸载时取消未完成的列表请求, 防止内存泄漏与卸载后状态写入
onBeforeUnmount(() => {
  loadAbort?.abort()
})
</script>

<template>
  <!-- P-Admin-UX: 改 max-w-screen-2xl mx-auto → w-full, 让 el-table 撑满容器
       WHY: 原 1536px 限制下 13 列表格 (宽 800+px) 只占左侧 ~50%, 右侧大量留白 -->
  <div class="p-3 w-full" data-testid="admin-products-page">
    <!-- A11y axe: h1 标题 (page-has-heading-one) -->
    <h1 class="text-lg font-medium mb-3">{{ t('dict.pageTitles.products.page_title') }}</h1>
    <!-- 顶部工具条 -->
    <!-- P1-4 修复: 工具条移动端折叠 - 次要控件 (countMode 标签, t('common.field.all')列 switch) 在 sm 以下隐藏 -->
    <div class="flex items-center gap-2 mb-3 flex-wrap">
      <el-autocomplete v-model="filter.oem2" :fetch-suggestions="suggestOemNo1" :debounce="300" placeholder="OEM NO 1 / OEM NO 3" clearable size="small" style="width: 180px" :aria-label="t('admin.productsview.aria.oem_search')" data-testid="admin-search-oem2" @keyup.enter="quickSearch" @select="quickSearch" />
      <el-input model-value="" :placeholder="t('admin.productsview.string.placeholder_mr1')" disabled size="small" style="width: 150px" :aria-label="t('admin.productsview.aria.mr_search')" />
      <el-input v-model="filter.productName1" :placeholder="t('common.field.product_name')" clearable size="small" style="width: 160px" :aria-label="t('admin.productsview.aria.product_name_search')" @keyup.enter="quickSearch" />
      <el-select v-model="filter.type" :placeholder="t('common.action.type')" clearable size="small" style="width: 100px" :aria-label="t('admin.productsview.aria.filter_by_type')">
        <el-option label="hydraulic" value="hydraulic" />
        <el-option label="air" value="air" />
        <el-option label="fuel" value="fuel" />
        <el-option label="oil" value="oil" />
        <el-option label="cabin" value="cabin" />
        <el-option label="separator" value="separator" />
        <el-option label="breather" value="breather" />
        <el-option label="process" value="process" />
        <el-option label="accessory" value="accessory" />
        <el-option label="others" value="others" />
      </el-select>
      <el-button type="primary" size="small" @click="quickSearch">{{ t('common.search') }}</el-button>
      <el-button size="small" @click="openAdv" class="hidden sm:inline-flex">{{ t('admin.productsview.title.filter') }}</el-button>
      <span class="text-xs text-muted hidden sm:inline">count: {{ countModeUsed }}</span>
      <div class="flex-1" />
      <!-- E2E UI.1 修复: 列设置开关 — 默认隐藏次要列, 点击显示全部 24 列 -->
      <el-switch v-model="showAllColumns" size="small" :active-text="t('admin.productsview.string.all_columns')" :inactive-text="t('admin.productsview.string.columns')" inline-prompt class="hidden sm:inline-flex" />
      <el-tooltip :disabled="selected.length >= 2" :content="t('admin.productsview.string.compare_min')" placement="top">
        <span class="inline-flex">
          <el-button size="small" :disabled="selected.length < 2" @click="batchCompare">{{ t('dict.pageTitles.products.batch_compare') }}</el-button>
        </span>
      </el-tooltip>
      <el-button size="small" data-testid="admin-batch-paste-btn" @click="openBatchPaste">{{ t('pub.batchPaste') }}</el-button>
      <el-button type="primary" size="small" @click="newProduct">{{ t('dict.pageTitles.products.new_product') }}</el-button>
    </div>

    <!-- 批量粘贴 / 搜索逐行明细（客户确认范例样式）：按粘贴顺序逐行平铺完整产品明细 + 每行独立操作 -->
    <section v-if="batchTotal > 0 || batchLoading || batchError" class="hairline p-3 mb-3" data-testid="batch-results-section">
      <div class="flex items-center justify-between mb-2">
        <div>
          <h2 class="text-sm font-medium leading-tight">{{ t('pub.batchTitle') }}</h2>
          <span v-if="batchTotal > 0" class="text-xs leading-tight text-muted">{{ t('pub.batchSummary', { total: batchTotal, hit: batchHits, miss: batchMiss, ms: batchElapsedMs }) }}</span>
        </div>
        <div class="flex items-center gap-2">
          <el-button size="small" data-testid="batch-clear-btn" @click="clearBatch">{{ t('pub.clearBatch') }}</el-button>
          <el-button size="small" @click="openBatchPaste">{{ t('pub.batchRetry') }}</el-button>
        </div>
      </div>
      <!-- 语义说明：移除 ≠ 删除产品（客户特别确认） -->
      <div class="batch-remove-hint mb-2">{{ t('pub.batchRemoveHint') }}</div>
      <!-- 已移出行可加回：避免移错后无法找回结果行；仅改本地集合，保持原粘贴顺序 -->
      <div v-if="removedBatchRows.length > 0" class="batch-restore-bar mb-2" data-testid="batch-removed-bar">
        <span class="text-xs font-medium">{{ t('pub.batchRemovedSummary', { count: removedBatchRows.length }) }}</span>
        <div class="flex items-center gap-1 flex-wrap">
          <el-button size="small" link type="primary" data-testid="batch-restore-all-btn" @click="restoreAllBatchRows">
            {{ t('pub.batchRestoreAll') }}
          </el-button>
          <el-button v-for="row in removedBatchPreview" :key="batchRowKey(row)" size="small" plain
            data-testid="batch-restore-row-btn" @click="restoreBatchRow(row)">
            {{ t('pub.batchRestoreRow', { oem: row.inputOem }) }}
          </el-button>
          <span v-if="removedBatchRows.length > removedBatchPreview.length" class="text-xs text-muted">
            {{ t('pub.batchRestoreMore', { count: removedBatchRows.length - removedBatchPreview.length }) }}
          </span>
        </div>
      </div>
      <div v-if="batchError" class="text-red-600 text-sm mb-2">{{ batchError }}</div>
      <div v-if="batchLoading && visibleBatchRows.length === 0" class="py-8 text-center text-muted">
        <p>{{ t('pub.querying') }}</p>
      </div>

      <div v-if="batchTotal > 0" class="overflow-x-auto" data-testid="batch-hit-section">
        <el-table :data="visibleBatchRows" size="small" border data-testid="batch-rows-table" max-height="480"
          :row-class-name="batchRowClassName">
          <!-- 列宽按客户确认范例收紧，使 MEDIA / MEDIA MODEL / 状态 / 操作在 1440px+ 宽屏完整可见 -->
          <el-table-column :label="t('pub.batchOrder')" width="44" align="center">
            <template #default="{ row }"><span v-if="row.firstOfOrder" class="font-semibold text-blue-600">{{ row.order }}</span><span v-else class="text-muted">↳</span></template>
          </el-table-column>
          <el-table-column :label="t('pub.batchInputOem')" min-width="96" show-overflow-tooltip>
            <template #default="{ row }"><span v-if="row.firstOfOrder" class="font-semibold">{{ row.inputOem }}</span><span v-else class="text-muted">↳ {{ t('pub.batchSameAbove') }}</span></template>
          </el-table-column>
          <el-table-column prop="oemNo1" label="OEM NO.1" min-width="88" show-overflow-tooltip />
          <el-table-column prop="oemBrand" label="OEM BRAND" min-width="82" show-overflow-tooltip />
          <el-table-column prop="mr1" label="MR.1" min-width="52" show-overflow-tooltip>
            <template #default="{ row }">{{ row.mr1 || '—' }}</template>
          </el-table-column>
          <el-table-column label="OEM NO.3" min-width="90" show-overflow-tooltip>
            <template #default="{ row }">
              <span>{{ row.oemNo3 || '—' }}</span>
              <el-tag v-if="row.fuzzy" size="small" type="warning" effect="plain" class="ml-1">{{ t('pub.batchFuzzy') }}</el-tag>
            </template>
          </el-table-column>
          <el-table-column prop="type" :label="t('common.action.type')" min-width="62" show-overflow-tooltip>
            <template #default="{ row }">{{ row.type || '—' }}</template>
          </el-table-column>
          <el-table-column v-for="dim in ['h1Mm','h2Mm','h3Mm','h4Mm','d1Mm','d2Mm','d3Mm','d4Mm']" :key="dim"
            :label="dim.slice(0,2).toUpperCase()" min-width="50" align="right">
            <template #default="{ row }">{{ row[dim] ?? '—' }}</template>
          </el-table-column>
          <el-table-column label="D7" min-width="72" show-overflow-tooltip><template #default="{ row }">{{ row.d7Thread || '—' }}</template></el-table-column>
          <el-table-column label="D8" min-width="46" show-overflow-tooltip><template #default="{ row }">{{ row.d8Thread || '—' }}</template></el-table-column>
          <el-table-column prop="media" label="MEDIA" min-width="64" show-overflow-tooltip>
            <template #default="{ row }">{{ row.media || '—' }}</template>
          </el-table-column>
          <el-table-column prop="mediaModel" label="MEDIA MODEL" min-width="72" show-overflow-tooltip>
            <template #default="{ row }">{{ row.mediaModel || '—' }}</template>
          </el-table-column>
          <el-table-column :label="t('pub.status')" width="60" align="center">
            <template #default="{ row }">
              <span v-if="row.hit" class="text-green-600 font-semibold">{{ t('pub.batchHitStatus') }}</span>
              <span v-else class="text-red-500 font-semibold">{{ t('pub.batchMissStatus') }}</span>
            </template>
          </el-table-column>
          <el-table-column :label="t('pub.action')" width="224" fixed="right">
            <template #default="{ row }">
              <div class="flex items-center gap-0.5">
                <template v-if="row.hit">
                  <el-button size="small" link type="primary" data-testid="batch-locate-btn" @click.stop="locateBatchHit(row)">{{ t('common.search') }}</el-button>
                  <el-button size="small" link :type="isBatchRowInCompare(row) ? 'success' : 'primary'" data-testid="batch-add-compare-btn" @click.stop="addBatchRowToCompare(row)">
                    {{ isBatchRowInCompare(row) ? t('pub.batchAddedCompare') : t('pub.batchAddCompare') }}
                  </el-button>
                  <el-button size="small" link type="primary" @click.stop="openQuickAdd(row)">{{ t('pub.batchAdd') }}</el-button>
                </template>
                <el-button v-else class="quick-add-btn" type="primary" size="small" data-testid="quick-add-btn" @click.stop="openQuickAdd(row)">{{ t('pub.quickAdd') }}</el-button>
                <el-button size="small" link type="danger" data-testid="batch-remove-row-btn" @click.stop="removeBatchRow(row)">{{ t('pub.batchRemove') }}</el-button>
              </div>
            </template>
          </el-table-column>
        </el-table>
        <div v-if="visibleBatchRows.length === 0" class="text-xs text-muted py-2">{{ t('pub.allRemoved') }}</div>
      </div>
    </section>

    <!-- 🔧 fix(审查): 高级筛选页内展开区块 (原 el-drawer 侧边栏; 用户反馈: 筛选应在列表界面直接展示) -->
    <!-- V24-F105: 紧凑布局优化 - 减少留白, 更合理利用页面空间 -->
    <div v-show="drawerOpen" class="hairline p-2 mb-2 admin-products-advanced-filter-compact" data-testid="admin-products-advanced-filter-compact">
      <div class="text-sm font-medium mb-1">{{ t('admin.productsview.title.filter') }}</div>
      <div class="space-y-2">
        <div class="text-sm font-medium">{{ t('admin.productsview.string.text_fields') }}</div>
        <div class="grid grid-cols-2 md:grid-cols-3 lg:grid-cols-5 gap-1">
          <el-autocomplete v-model="advFilter.productName1" :fetch-suggestions="catalogSuggest('productName1')" :debounce="300" :placeholder="t('common.action.product_name_1')" size="small" clearable data-testid="admin-filter-productName1" />
          <el-autocomplete v-model="advFilter.productName2" :fetch-suggestions="catalogSuggest('productName2')" :debounce="300" :placeholder="t('common.action.product_name_2')" size="small" clearable />
          <el-input model-value="" :placeholder="t('admin.productsview.string.placeholder_mr1')" size="small" disabled />
          <el-autocomplete v-model="catalogOemNo3" :fetch-suggestions="catalogSuggest('oemNo3')" :debounce="300" placeholder="OEM NO 3" size="small" clearable />
          <el-autocomplete v-model="advFilter.oemBrand" :fetch-suggestions="catalogSuggest('oemBrand')" :debounce="300" :placeholder="t('common.field.oem_brand')" size="small" clearable />
          <el-autocomplete v-model="advFilter.mediaName" :fetch-suggestions="catalogSuggest('media')" :debounce="300" placeholder="Media" size="small" clearable />
          <el-autocomplete v-model="advFilter.mediaModel" :fetch-suggestions="catalogSuggest('mediaModel')" :debounce="300" placeholder="MediaModel" size="small" clearable />
          <el-autocomplete v-model="advFilter.sealingMaterial" :fetch-suggestions="catalogSuggest('sealingMaterial')" :debounce="300" :placeholder="t('common.action.seal_material')" size="small" clearable />
          <el-autocomplete v-model="advFilter.efficiency1" :fetch-suggestions="catalogSuggest('efficiency1')" :debounce="300" :placeholder="t('admin.productsview.placeholder.efficiency')" size="small" clearable />
          <el-autocomplete v-model="advFilter.d7Thread" :fetch-suggestions="catalogSuggest('d7Thread')" :debounce="300" placeholder="D7" size="small" clearable />
          <el-autocomplete v-model="advFilter.d8Thread" :fetch-suggestions="catalogSuggest('d8Thread')" :debounce="300" placeholder="D8" size="small" clearable />
        </div>

        <div class="text-sm font-medium">{{ t('admin.productsview.string.size_range') }}</div>
        <!-- 客户统一为单值 ± 容差，与公开页一致；不再区分 MIN/MAX -->
        <div class="grid grid-cols-2 md:grid-cols-4 gap-1">
          <el-input-number v-for="key in ['d1', 'd2', 'd3', 'd4', 'h1', 'h2', 'h3', 'h4']" :key="key"
            v-model="advFilter[key as 'd1' | 'd2' | 'd3' | 'd4' | 'h1' | 'h2' | 'h3' | 'h4']"
            :placeholder="key.toUpperCase()" size="small" :min="0" :data-testid="`admin-size-${key}`" />
        </div>
        <div class="flex items-center gap-1">
          <span class="text-xs text-muted">{{ t('admin.productsview.string.tolerance_mm') }}</span>
          <el-radio-group v-model="advFilter.sizeTolerance" size="small">
            <el-radio :value="1">±1</el-radio>
            <el-radio :value="5">±5</el-radio>
            <el-radio :value="10">±10</el-radio>
          </el-radio-group>
        </div>

        <div class="text-sm font-medium">{{ t('admin.productsview.string.machine_app') }}</div>
        <div class="grid grid-cols-2 md:grid-cols-3 lg:grid-cols-5 gap-1">
          <el-autocomplete v-model="advFilter.machineBrand" :fetch-suggestions="catalogSuggest('machineBrand')" :debounce="300" :placeholder="t('common.action.brand')" size="small" clearable />
          <el-autocomplete v-model="advFilter.machineModel" :fetch-suggestions="catalogSuggest('machineModel')" :debounce="300" :placeholder="t('common.action.model')" size="small" clearable />
          <el-autocomplete v-model="advFilter.modelName" :fetch-suggestions="catalogSuggest('modelName')" :debounce="300" :placeholder="t('common.action.name')" size="small" clearable />
          <el-autocomplete v-model="advFilter.engineBrand" :fetch-suggestions="catalogSuggest('engineBrand')" :debounce="300" :placeholder="t('common.field.engine_brand')" size="small" clearable />
          <el-autocomplete v-model="advFilter.engineType" :fetch-suggestions="catalogSuggest('engineType')" :debounce="300" placeholder="Engine Type" size="small" clearable />
        </div>

        <div class="flex justify-end gap-1 pt-2">
          <el-button size="small" data-testid="admin-filter-clear" @click="clearFilters">{{ t('admin.productsview.string.clear') }}</el-button>
          <el-button size="small" @click="drawerOpen = false">{{ t('common.cancel') }}</el-button>
          <el-button type="primary" size="small" data-testid="admin-filter-apply" @click="applyAdv">{{ t('admin.productsview.string.apply') }}</el-button>
        </div>
      </div>
    </div>

    <!-- 表格 -->
    <!-- V24-F101 (P2-2, 规则 8): 列表加载失败时显示重试 UI -->
    <el-alert
      v-if="loadError"
      type="error"
      show-icon
      :closable="false"
      class="mb-2"
    >
      <template #default>
        <div class="flex items-center justify-between">
          <span>{{ loadError }}</span>
          <el-button size="small" @click="load" :disabled="loading">
            {{ loading ? t('pub.retrying') : t('common.retry') }}
          </el-button>
        </div>
      </template>
    </el-alert>
    <!-- P1-5 修复: 表格容器加 overflow-x-auto - 13 列总宽 800+px, 移动端触发水平滚动而非列被裁切 -->
    <!-- P-Admin-UX v2: tableLayout="auto" 让列按内容分配, 加一个无 width 的弹性列填满右侧空区 -->
    <div class="hairline overflow-x-auto">
      <el-table
        :data="items"
        v-loading="loading"
        size="small"
        table-layout="auto"
        @selection-change="(rows: ProductListItem[]) => (selected = rows)"
        max-height="calc(100vh - 240px)"
      >
        <el-table-column type="selection" width="36" />
        <el-table-column label="OEM Brand" width="110" show-overflow-tooltip>
          <template #default="{ row }">
            <!-- 客户输入单个 OEM 号时，仅展示与本次搜索命中的「品牌↔号码」配对，且两列按同一顺序对齐 -->
            <template v-if="usePairedOemRefs(row)">
              <div v-for="(ref, idx) in row.oemRefs" :key="idx" class="leading-tight">{{ ref.oemBrand || '—' }}</div>
            </template>
            <span v-else>{{ row.oemBrand || '—' }}</span>
          </template>
        </el-table-column>
        <el-table-column prop="oemNoDisplay" label="OEM NO 1" width="160" fixed />
        <el-table-column prop="mr1" label="MR.1" width="100" show-overflow-tooltip>
          <template #default="{ row }">{{ row.mr1 || '—' }}</template>
        </el-table-column>
        <el-table-column label="OEM NO 3" width="120" show-overflow-tooltip>
          <template #default="{ row }">
            <template v-if="usePairedOemRefs(row)">
              <div v-for="(ref, idx) in row.oemRefs" :key="idx" class="leading-tight">{{ ref.oemNo3 || '—' }}</div>
            </template>
            <span v-else>{{ row.oemNo3 || '—' }}</span>
          </template>
        </el-table-column>
        <el-table-column prop="oem2" label="OEM 2" width="120" show-overflow-tooltip>
          <template #default="{ row }">
            <span :title="row.oem2 ? '' : t('admin.productsview.string.no_oem2_hint')" >{{ row.oem2 || '—' }}</span>
          </template>
        </el-table-column>
        <el-table-column prop="type" :label="t('common.action.type')" width="100" show-overflow-tooltip />
        <el-table-column prop="h1Mm" label="H1" width="76" align="right">
          <template #default="{ row }">{{ formatDimensionMm(row.h1Mm) }}</template>
        </el-table-column>
        <el-table-column prop="h2Mm" label="H2" width="76" align="right">
          <template #default="{ row }">{{ formatDimensionMm(row.h2Mm) }}</template>
        </el-table-column>
        <el-table-column prop="h3Mm" label="H3" width="76" align="right">
          <template #default="{ row }">{{ formatDimensionMm(row.h3Mm) }}</template>
        </el-table-column>
        <el-table-column prop="h4Mm" label="H4" width="76" align="right">
          <template #default="{ row }">{{ formatDimensionMm(row.h4Mm) }}</template>
        </el-table-column>
        <el-table-column prop="d1Mm" label="D1" width="76" align="right">
          <template #default="{ row }">{{ formatDimensionMm(row.d1Mm) }}</template>
        </el-table-column>
        <el-table-column prop="d2Mm" label="D2" width="76" align="right">
          <template #default="{ row }">{{ formatDimensionMm(row.d2Mm) }}</template>
        </el-table-column>
        <el-table-column prop="d3Mm" label="D3" width="76" align="right">
          <template #default="{ row }">{{ formatDimensionMm(row.d3Mm) }}</template>
        </el-table-column>
        <el-table-column prop="d4Mm" label="D4" width="76" align="right">
          <template #default="{ row }">{{ formatDimensionMm(row.d4Mm) }}</template>
        </el-table-column>
        <el-table-column prop="d7Thread" label="D7" width="80">
          <template #default="{ row }">{{ row.d7Thread || '—' }}</template>
        </el-table-column>
        <el-table-column prop="d8Thread" label="D8" width="80">
          <template #default="{ row }">{{ row.d8Thread || '—' }}</template>
        </el-table-column>
        <el-table-column prop="media" label="Media" width="100" show-overflow-tooltip>
          <template #default="{ row }">{{ row.media || '—' }}</template>
        </el-table-column>
        <el-table-column prop="mediaModel" label="MediaModel" width="110" show-overflow-tooltip>
          <template #default="{ row }">
            <span :title="row.mediaModel ? '' : t('admin.productsview.string.no_media_model_hint')" >{{ row.mediaModel || '—' }}</span>
          </template>
        </el-table-column>
        <el-table-column v-if="showAllColumns" prop="qtyPerCarton" :label="t('common.action.carton_per_pcs')" width="60" align="right" />
        <el-table-column v-if="showAllColumns" prop="weightKgs" label="kg" width="60" align="right" />
        <el-table-column :label="t('admin.productsview.label.update')" width="120">
          <template #default="{ row }">{{ fmtDate(row.updatedAt) }}</template>
        </el-table-column>
        <el-table-column :label="t('admin.productsview.label.action')" width="200" fixed="right">
          <template #default="{ row }">
            <el-button v-if="row.isCatalog" size="small" text @click="viewCatalogProduct(row)">{{ t('common.view') }}</el-button>
            <el-button v-if="row.isCatalog" size="small" text @click="editProduct(row)">{{ t('common.edit') }}</el-button>
            <el-button v-if="!row.isCatalog" size="small" text @click="editProduct(row)">{{ t('common.edit') }}</el-button>
            <el-button v-if="!row.isCatalog" size="small" text @click="viewHistory(row)">{{ t('dict.pageTitles.products.history') }}</el-button>
            <!-- Day 9.2: history 打开后自动 reload, 避免先开再选筛选项空跑 -->

          </template>
        </el-table-column>
        <!-- P-Admin-UX v3: 无 width 弹性列, fixed 模式下自动填充剩余空间 -->
        <el-table-column label="" />
      </el-table>
    </div>

    <!-- 分页 -->
    <div class="flex items-center justify-between mt-3">
      <span class="text-xs text-muted">{{ countModeUsed === 'estimated' ? t('admin.productsview.string.total_estimated', { total }) : t('admin.productsview.string.total_exact', { total }) }}</span>
      <el-pagination
        :current-page="page"
        :page-size="pageSize"
        :page-sizes="[20, 50, 100, 200]"
        :total="total"
        layout="sizes, prev, pager, next, jumper"
        @current-change="onPageChange"
        @size-change="onSizeChange"
      />
    </div>

    <el-drawer v-model="catalogEditOpen" class="catalog-edit-drawer" data-testid="catalog-edit-drawer" :title="t('admin.productsview.string.edit_override_title')" size="min(720px, 96vw)" direction="rtl">
      <el-skeleton v-if="catalogEditLoading" :rows="10" animated />
      <template v-else>
        <el-alert type="info" :closable="false" class="mb-3" :title="t('admin.productsview.string.anchor_readonly_hint')" />
        <el-descriptions :column="1" border size="small" class="mb-4">
          <el-descriptions-item label="OEM NO 1"><span class="font-mono">{{ catalogEditOemNo1 }}</span></el-descriptions-item>
          <el-descriptions-item label="MR.1">{{ t('admin.productsview.string.mr1_readonly') }}</el-descriptions-item>
        </el-descriptions>
        <el-tabs v-model="catalogEditTab" class="catalog-edit-tabs" data-testid="catalog-edit-tabs">
        <el-tab-pane :label="t('admin.productsview.string.tab_basic')" name="basic">
        <el-form label-position="top" size="small">
          <el-form-item :label="t('admin.productsview.string.product_name_1')"><el-input v-model="catalogEditForm.productName1" /></el-form-item>
          <el-form-item label="Type"><el-input v-model="catalogEditForm.type" /></el-form-item>
          <el-form-item label="OEM Brand"><el-input v-model="catalogEditForm.oemBrand" /></el-form-item>
          <el-form-item label="OEM NO 3"><el-input v-model="catalogEditForm.oemNo3" /></el-form-item>
          <el-form-item label="OEM 2"><el-input v-model="catalogEditForm.oem2" /></el-form-item>
        </el-form>
        </el-tab-pane>
        <el-tab-pane :label="t('admin.productsview.string.tab_dimensions')" name="dimensions">
        <el-form label-position="top" size="small">
          <div class="grid grid-cols-2 gap-2">
            <el-form-item v-for="key in ['d1','d2','d3','d4','h1','h2','h3','h4','d7','d8']" :key="key" :label="key.toUpperCase()"><el-input v-model="catalogEditForm[key]" /></el-form-item>
          </div>
        </el-form>
        </el-tab-pane>
        <el-tab-pane :label="t('admin.productsview.string.tab_performance')" name="performance">
        <el-form label-position="top" size="small">
          <div class="grid grid-cols-2 gap-2">
            <el-form-item label="Media"><el-input v-model="catalogEditForm.media" /></el-form-item>
            <el-form-item label="MediaModel"><el-input v-model="catalogEditForm.mediaModel" /></el-form-item>
            <el-form-item label="Sealing Material"><el-input v-model="catalogEditForm.sealingMaterial" /></el-form-item>
            <el-form-item label="Efficiency 1"><el-input v-model="catalogEditForm.efficiency1" /></el-form-item>
            <el-form-item label="Efficiency 2"><el-input v-model="catalogEditForm.efficiency2" /></el-form-item>
          </div>
          <el-form-item :label="t('admin.productsview.string.remark')"><el-input v-model="catalogEditForm.remark" type="textarea" :rows="2" /></el-form-item>
        </el-form>
        </el-tab-pane>
        <el-tab-pane :label="t('admin.productsview.string.tab_images')" name="images">
          <el-skeleton v-if="catalogEditImageLoading" :rows="4" animated />
          <div v-else class="grid grid-cols-3 gap-3">
            <div v-for="slot in [1,2,3,4,5,6]" :key="slot" class="hairline p-2">
              <div class="text-xs text-muted mb-1">{{ t('admin.productsview.string.image_slot', { slot }) }}</div>
              <img v-if="catalogEditImages.find((image) => image.slot === slot)" :src="catalogEditImages.find((image) => image.slot === slot)?.imageUrl" class="w-full h-24 object-contain bg-[var(--color-bg-hover)] mb-2" />
              <div v-else class="h-24 flex items-center justify-center text-xs text-muted bg-[var(--color-bg-hover)] mb-2">{{ t('admin.productsview.string.no_image') }}</div>
              <input type="file" accept="image/jpeg,image/png,image/webp" :disabled="catalogEditImageSaving" @change="uploadCatalogImage(slot, $event)" class="text-xs w-full" />
              <el-button v-if="catalogEditImages.some((image) => image.slot === slot)" text type="danger" size="small" :loading="catalogEditImageSaving" @click="removeCatalogImage(slot)">{{ t('common.delete') }}</el-button>
            </div>
          </div>
        </el-tab-pane>
        </el-tabs>
        <el-form label-position="top" size="small">
          <el-form-item :label="t('admin.productsview.string.save_reason')"><el-input v-model="catalogEditReason" :placeholder="t('admin.productsview.string.save_reason_placeholder')" /></el-form-item>
        </el-form>
        <div class="flex justify-end gap-2 mt-4">
          <el-button @click="catalogEditOpen = false">{{ t('common.cancel') }}</el-button>
          <el-button type="primary" :loading="catalogEditSaving" @click="saveCatalogEdit">{{ t('admin.productsview.string.save_override') }}</el-button>
        </div>
      </template>
    </el-drawer>


    <!-- 历史抽屉 (Day 9.1: 解析 changedFields JSON, 按字段展示) -->
    <!-- Day 9.2: 顶部加筛选 (changeType / since / until / limit) -->
    <el-drawer v-model="historyOpen" :title="t('admin.productsview.title.en_v6')" size="700px" direction="rtl" :close-on-click-modal="true">
      <!-- 筛选条 -->
      <div class="px-3 py-2 hairline-b bg-[var(--color-bg-hover)]">
        <div class="grid grid-cols-4 gap-2 items-end">
          <div>
            <div class="text-xs text-muted mb-1">{{ t('admin.productsview.string.col_type') }}</div>
            <el-select v-model="historyFilter.changeType" :placeholder="t('common.field.all')" clearable size="small" @change="reloadCurrentHistory">
              <el-option :label="t('common.field.all')" value="" />
              <el-option label="create" value="create" />
              <el-option label="update" value="update" />
              <el-option label="discontinue" value="discontinue" />
              <el-option label="restore" value="restore" />
            </el-select>
          </div>
          <div>
            <div class="text-xs text-muted mb-1">{{ t('admin.productsview.string.history_start') }}</div>
            <el-date-picker
              v-model="historyFilter.since"
              type="datetime"
              :placeholder="t('common.field.unlimited')"
              size="small"
              value-format="YYYY-MM-DDTHH:mm:ss"
              @change="reloadCurrentHistory"
            />
          </div>
          <div>
            <div class="text-xs text-muted mb-1">{{ t('admin.productsview.string.history_end') }}</div>
            <el-date-picker
              v-model="historyFilter.until"
              type="datetime"
              :placeholder="t('common.field.unlimited')"
              size="small"
              value-format="YYYY-MM-DDTHH:mm:ss"
              @change="reloadCurrentHistory"
            />
          </div>
          <div>
            <div class="text-xs text-muted mb-1">{{ t('admin.productsview.string.history_count') }}</div>
            <el-select v-model.number="historyFilter.limit" size="small" @change="reloadCurrentHistory">
              <el-option :value="20" label="20" />
              <el-option :value="50" label="50" />
              <el-option :value="100" label="100" />
              <el-option :value="200" label="200" />
            </el-select>
          </div>
        </div>
        <div class="mt-2 text-xs text-muted flex items-center gap-2">
          <!-- Day 9.3: total 反映筛选后真实总数, 不受 limit 影响 -->
          <span>{{ t('admin.productsview.string.history_total', { total: historyTotal }) }}
            <span v-if="historyTotal > historyItems.length" class="text-muted">{{ t('admin.productsview.string.history_page_hint', { shown: historyItems.length, limit: historyFilter.limit }) }}</span>
          </span>
          <span v-if="historyLoading">{{ t('admin.productsview.string.loading_dots') }}</span>
          <el-button size="small" text @click="resetHistoryFilter">{{ t('admin.productsview.string.reset') }}</el-button>
        </div>
      </div>

      <div class="p-3" v-loading="historyLoading">
        <div v-if="historyItems.length === 0" class="text-center text-muted py-8">{{ t('admin.productsview.string.no_history') }}</div>
        <el-timeline v-else>
          <el-timeline-item
            v-for="h in historyItems"
            :key="h.id"
            :timestamp="fmtDate(h.changedAt)"
            placement="top"
          >
            <div class="text-sm mb-1">
              <el-tag size="small" :type="h.changeType === 'discontinue' ? 'warning' : h.changeType === 'create' ? 'success' : h.changeType === 'restore' ? 'primary' : 'info'">
                {{ h.changeType }}
              </el-tag>
              <span class="ml-2 text-muted">by {{ h.changedBy || 'system' }}</span>
            </div>
            <el-table
              v-if="parseChangedFields(h.changedFields).length > 0"
              :data="parseChangedFields(h.changedFields)"
              size="small"
              border
              max-height="240"
            >
              <el-table-column prop="key" :label="t('admin.productsview.label.field')" width="160" />
              <!-- 🔧 fix(审查): 新增"原值"列 — 此前只显示新值, 无法追溯修改前后 (用户实测反馈) -->
              <el-table-column :label="t('admin.productsview.label.old_value', '原值')" width="180">
                <template #default="{ row }">
                  <code v-if="row.oldVal !== undefined && row.oldVal !== null" class="text-xs text-muted">{{ typeof row.oldVal === 'object' ? JSON.stringify(row.oldVal) : String(row.oldVal) }}</code>
                  <span v-else class="text-xs text-muted">—</span>
                </template>
              </el-table-column>
              <el-table-column :label="t('admin.productsview.label.value')">
                <template #default="{ row }">
                  <code class="text-xs">{{ row.newVal === null || row.newVal === undefined ? 'null' : typeof row.newVal === 'object' ? JSON.stringify(row.newVal) : String(row.newVal) }}</code>
                </template>
        </el-table-column>
        <!-- P-Admin-UX v3: 历史表无 width 弹性列 (fixed 模式下自动填充剩余空间) -->
        <el-table-column label="" />
      </el-table>
            <div v-else class="text-xs text-muted">{{ t('admin.productsview.string.no_field_change') }}</div>
          </el-timeline-item>
        </el-timeline>
        <!-- Day 9.4: cursor 加载更多 (keyset 翻页) -->
        <div v-if="historyHasMore" class="text-center mt-3">
          <el-button :loading="historyLoading" @click="loadMoreHistory">{{ t('admin.productsview.string.load_more') }}</el-button>
        </div>
        <div v-else-if="historyItems.length > 0" class="text-center text-xs text-muted mt-3">{{ t('admin.productsview.string.all_loaded') }}</div>
      </div>
    </el-drawer>
  </div>

  <!-- 批量粘贴输入弹窗（从公开 Product 页迁移） -->
  <el-dialog
    v-model="batchDialogOpen"
    :title="t('pub.batchPasteTitle')"
    width="900px"
    :close-on-click-modal="false"
    destroy-on-close
  >
    <div class="mb-3">
      <el-input
        v-model="batchInput"
        type="textarea"
        :rows="10"
        :placeholder="t('pub.batchPastePlaceholder')"
        :disabled="batchLoading"
      />
      <div class="mt-2 text-xs text-muted flex items-center gap-3">
        <span>{{ t('pub.parsedUnique', { count: batchParsedPreview.unique }) }}</span>
        <span v-if="batchParsedPreview.duplicates > 0" class="text-orange-500">
          {{ t('pub.parsedDuplicates', { count: batchParsedPreview.duplicates }) }}
        </span>
      </div>
    </div>
    <div class="flex items-center gap-2 mb-3">
      <el-button type="primary" :loading="batchLoading" :disabled="batchParsedPreview.unique === 0" @click="doBatchSearch">
        {{ t('pub.query') }}
      </el-button>
      <el-button :disabled="batchLoading" @click="clearBatch">{{ t('pub.clear') }}</el-button>
    </div>
  </el-dialog>

  <!-- 未匹配 OEM 快捷补录：复用后台完整产品表单 -->
  <el-dialog
    v-model="quickAddVisible"
    :title="t('pub.newProduct')"
    width="min(1100px, 96vw)"
    :close-on-click-modal="false"
    destroy-on-close
    top="3vh"
  >
    <AdminProductFormView
      embedded
      :initial-oem="quickAddSourceOem"
      @cancel="quickAddVisible = false"
      @saved="onFullProductSaved"
    />
  </el-dialog>
</template>

<style scoped>
/* 批量逐行结果：移除语义说明（客户特别确认「移除 ≠ 删除产品」） */
.batch-remove-hint {
  background: #fff7e6;
  border: 1px solid #ffd591;
  border-left: 4px solid #fa8c16;
  border-radius: 4px;
  padding: 7px 12px;
  font-size: 12px;
  line-height: 1.5;
  color: #874d00;
}
/* 已移出行加回条：与移除提示同层级，采用单一蓝色强调 */
.batch-restore-bar {
  background: #f5f8ff;
  border: 1px solid #bfdbfe;
  border-left: 4px solid #2563eb;
  border-radius: 4px;
  padding: 7px 12px;
  font-size: 12px;
  line-height: 1.5;
  color: #1e40af;
}
/* 未命中行浅红底，便于与命中行区分 */
:deep(.batch-miss-row td.el-table__cell) {
  background: #fffafa;
}
</style>
