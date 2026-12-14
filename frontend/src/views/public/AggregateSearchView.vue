<script setup lang="ts">
/* eslint-disable vue/no-v-html -- _formatted 内容统一经过 sanitizeFormatted 白名单过滤，仅允许 mark 标签 */
// V2 Task 1.3.2: 聚合搜索页 (需求 5)
//   URL: /search/aggregate?q=CAT 320D&page=1
//   - 调 POST /api/public/search/aggregate (Meili 主 + PG 兜底)
//   - 文档级聚合、OEM 3 对外展示 + 可展开 oemList (每个 OEM 3 一行)
//   - _formatted 高亮渲染 (sanitizeFormatted 双保险, 只允许 <mark> 标签)
//   - 500ms 防抖 + AbortController 取消前序请求 (复用 PublicSearchView 模式)
//   - Musk 风格极简: 纯黑白 + 1px 细线 + 8px 网格 + 无阴影
import { ref, reactive, computed, nextTick, onMounted, onBeforeUnmount, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useI18n } from 'vue-i18n'
import { ElMessage } from 'element-plus'
// V24-F38: 改用 searchWithFallback (封装聚合 API 404 降级逻辑)
//   保留 publicSearchApi 导入: clearSearch 等其他函数可能用到 (此处仅类型兼容)
// V24-F40: shouldShowLegacyFallbackWarn 5 秒去重, 避免连续搜索刷屏
import { publicSearchApi, searchApi, searchWithFallback, wasLastSearchLegacyFallback, shouldShowLegacyFallbackWarn } from '@/api'
import type {
  AggregateSearchHit,
  AggregateSearchResponse,
  MachineCatalogBrand,
  MachineCatalogCategory,
  MachineCatalogResponse,
  MachineCatalogSearchResponse,
  MachineCatalogType,
  BatchOemResult
} from '@/api/types'
import { sanitizeFormatted } from '@/utils/html-sanitizer'
import { buildProductUrl } from '@/utils/build-product-url'
// 2026-12-14: 命中依据（客户搜什么，结果里就要能看到什么）
import {
  collectLocalMatches,
  hasQueryContext,
  normalizeQueryContext,
  toQueryParams,
  type SearchMatch
} from '@/utils/search-match'
// W7 (2026-10-01 走查): 快捷添加复用后台 Operator 接口 → 需判断登录态 (未登录先跳登录, 不新增公开写接口)
import { useAdminAuth } from '@/composables/useAdminAuth'
import AdminProductFormView from '@/views/admin/AdminProductFormView.vue'

const route = useRoute()
const router = useRouter()
const { t } = useI18n()
const { isAuthenticated } = useAdminAuth()

// ===== 搜索表单 =====
const q = ref<string>((route.query.q as string) || '')
const page = ref<number>(route.query.page ? Number(route.query.page) : 1)
// 🔧 fix(2026-08-23 走查): pageSize 20 → 6 (首屏仅 6 张图并发 ≈ 100ms 完, 避免 20 张图冷启动 ~500ms 卡顿)
//   配合页面底部"加载更多"按钮, 用户主动翻页, 每次 +6 条/图, 显著降低返回时感知卡顿
const pageSize = ref<number>(6)
// 高级筛选 (默认收起; ?advanced=1 可直达展开面板, 供分享链接/旧书签还原)
// WHY: 高级搜索已并入本页, 顶栏只保留单一 Product 入口;
//   条件面板由页面内主按钮切换, 状态同步到 URL 保证刷新/分享一致。
const showAdvanced = ref(route.query.advanced === '1')
const routeTolerance = Number(route.query.tolerance)

// W5 (2026-10-01 走查): 高级搜索与筛选合并 — 8 字段集中定义 (模板循环渲染 + URL 同步 + 请求组装共用)
//   WHY: 原"高级筛选"(分类/机型分类/容差) 与 8 字段搜索分处两页 (/search/aggregate 与 /public/search),
//     用户需在两个面板间切换; 合并为单一"高级搜索与筛选"入口, 一次提交。
//   语义保持各自独立: OEM Brand 与其他 7 字段互不替代, 空字段不参与, 多字段 AND 收窄。
// placeholder 走 i18n: 用 computed 保证语言切换后即时更新 (模块级常量会冻结)
const EIGHT_FIELDS = computed<ReadonlyArray<{ key: EightFieldKey; label: string; placeholder: string }>>(() => [
  { key: 'oemBrand',     label: 'OEM Brand',     placeholder: 'e.g. MANN, Bosch, CAT' },
  { key: 'oemNo2',       label: 'OEM 2 NO.',     placeholder: t('pub.phOemNo2') },
  { key: 'oemNo3',       label: 'OEM 3 NO.',     placeholder: t('pub.phOemNo3') },
  { key: 'machineBrand', label: 'Machine Brand', placeholder: 'e.g. Caterpillar, JCB' },
  { key: 'machineModel', label: 'Machine Model', placeholder: t('pub.phMachineModel') },
  { key: 'modelName',    label: 'Model Name',    placeholder: t('pub.phModelName') },
  { key: 'engineBrand',  label: 'Engine Brand',  placeholder: t('pub.phEngineBrand') },
  { key: 'engineType',   label: 'Engine Type',   placeholder: t('pub.phEngineType') }
])

// 尺寸子条件独立筛选；共用上方容差设置。
const DIMENSIONS: ReadonlyArray<{ key: DimensionKey; label: string }> = [
  { key: 'd1', label: 'D1 (mm)' }, { key: 'd2', label: 'D2 (mm)' }, { key: 'd3', label: 'D3 (mm)' },
  { key: 'd4', label: 'D4 (mm)' },
  { key: 'h1', label: 'H1 (mm)' }, { key: 'h2', label: 'H2 (mm)' }, { key: 'h3', label: 'H3 (mm)' },
  { key: 'h4', label: 'H4 (mm)' }
]

// WHY: 8 字段统一走同一网格 (OEM Brand 不再独占整行), 保持视觉对齐与信息密度。
//   OEM NO.2 因正式数据缺失仍保留字段位, 但禁用并给出单行提示。

// W5: 显式声明表单模型类型 — WHY: reactive 推断类型下 advancedForm[f.key] 会被扩宽为
//   string | number | undefined 的联合, 循环里调用 .trim() / 赋 undefined 均无法通过 vue-tsc;
//   显式接口让 8 字段组恒为 string、尺寸组恒为 number | undefined。
type EightFieldKey =
  | 'oemBrand' | 'oemNo2' | 'oemNo3' | 'machineBrand'
  | 'machineModel' | 'modelName' | 'engineBrand' | 'engineType'
type DimensionKey = 'd1' | 'd2' | 'd3' | 'd4' | 'h1' | 'h2' | 'h3' | 'h4'

interface AdvancedSearchFormModel {
  type: string
  machineCategory: string
  // 真实机型类型 (machine_name, 450 种) - 目录二级导航点选即写这里
  machineName: string
  tolerance: number
  oemBrand: string
  oemNo2: string
  oemNo3: string
  machineBrand: string
  machineModel: string
  modelName: string
  engineBrand: string
  engineType: string
  // 用 undefined (而非 null) 表示"该尺寸子条件不参与" — 与 el-input-number 的 v-model 类型一致
  d1: number | undefined
  d2: number | undefined
  d3: number | undefined
  d4: number | undefined
  h1: number | undefined
  h2: number | undefined
  h3: number | undefined
  h4: number | undefined
}

function queryStr(key: string): string {
  return (route.query[key] as string) || ''
}
// 尺寸是数字: 空/非数字 → undefined (undefined 表示该子条件不参与过滤)
function queryNum(key: string): number | undefined {
  const raw = route.query[key]
  if (raw === undefined || raw === '') return undefined
  const n = Number(raw)
  return Number.isFinite(n) ? n : undefined
}

const advancedForm = reactive<AdvancedSearchFormModel>({
  type: queryStr('type'),
  machineCategory: queryStr('machineCategory'),
  machineName: queryStr('machineName'),
  tolerance: [1, 5, 10].includes(routeTolerance) ? routeTolerance : 5,
  // 8 字段 (与融合搜索框可叠加, 互不替代)
  oemBrand: queryStr('oemBrand'),
  // 当前正式导入数据不包含 OEM NO.2；忽略旧分享链接中的该筛选值。
  oemNo2: '',
  oemNo3: queryStr('oemNo3'),
  machineBrand: queryStr('machineBrand'),
  machineModel: queryStr('machineModel'),
  modelName: queryStr('modelName'),
  engineBrand: queryStr('engineBrand'),
  engineType: queryStr('engineType'),
  // 尺寸条件从 URL 还原，确保分享链接与表单筛选一致。
  d1: queryNum('d1'), d2: queryNum('d2'), d3: queryNum('d3'), d4: queryNum('d4'),
  h1: queryNum('h1'), h2: queryNum('h2'), h3: queryNum('h3'), h4: queryNum('h4')
})
// 🔧 fix(切库 2026-10-01): 原快捷分类直接把展示名 ('Air Filter') 当过滤值发给后端,
//   而 products.type 实际取值是短码 (air/oil/fuel/hydraulic/cabin/others, 由 catalog 派生分类写入),
//   Meili 过滤 type = "Air Filter" 恒为 0 结果。改为 value/label 分离, 请求只发短码。
const quickProductTypes = [
  { value: 'hydraulic', label: 'Hydraulic Filter' },
  { value: 'air', label: 'Air Filter' },
  { value: 'fuel', label: 'Fuel Filter' },
  { value: 'oil', label: 'Oil Filter' },
  { value: 'cabin', label: 'Cabin Filter' },
  { value: 'separator', label: 'Air/Oil Separator' },
  { value: 'breather', label: 'Breather' },
  { value: 'process', label: 'Industrial Filter' },
  { value: 'accessory', label: 'Accessories' },
  { value: 'others', label: 'Others' }
] as const

// 分类短码 → 展示名。卡片上的分类标签用这个, 避免直接暴露 process/accessory 这类内部短码。
const TYPE_LABEL: Record<string, string> = {
  hydraulic: 'Hydraulic', air: 'Air', fuel: 'Fuel', oil: 'Oil', cabin: 'Cabin',
  separator: 'Separator', breather: 'Breather', process: 'Industrial',
  accessory: 'Accessory', others: 'Others'
}
function typeLabel(type: string | null | undefined): string {
  const key = (type || '').trim().toLowerCase()
  return TYPE_LABEL[key] || type || ''
}

function toggleQuickProductType(type: string) {
  advancedForm.type = advancedForm.type === type ? '' : type
  // 🔧 fix(2026-10-01 走查): 快捷分类点击后同步 URL — 原实现只改 advancedForm,
  //   watch(advancedForm) 只触发 doSearch 不同步 URL, 导致刷新/分享后分类条件丢失。
  syncUrl()
}

// W5: 是否存在任一搜索条件 — 8 字段/尺寸任一有值即视为有条件
//   WHY: doSearch 原守卫只看 q/type/machineCategory, 合并面板新增 8 字段与尺寸后必须同步,
//     否则"只填 OEM Brand 点搜索"会被当作空条件直接清空结果。
const hasEightField = computed(() => EIGHT_FIELDS.value.some((f) => !!advancedForm[f.key].trim()))
const hasDimension = computed(() => DIMENSIONS.some((d) => advancedForm[d.key] !== undefined))
const hasCondition = computed(() =>
  !!q.value.trim() || !!advancedForm.type || !!advancedForm.machineCategory || !!advancedForm.machineName
  || hasEightField.value || hasDimension.value
)

// 2026-12-14: 当前生效条件 → 查询上下文。
//   WHY: 命中依据在后端已回填（hit.matches）；但旧 API 降级模式没有该字段，
//        详情页也只拿到 URL 参数、拿不到后端上下文。两处都需要同一份「客户搜了什么」，
//        且归一化口径必须与后端一致，否则会出现「联想有、搜索无」这类口径错位。
const currentQueryContext = computed(() =>
  normalizeQueryContext({
    q: q.value.trim() || undefined,
    oemBrand: advancedForm.oemBrand.trim() || undefined,
    oemNo3: advancedForm.oemNo3.trim() || undefined,
    machineBrand: advancedForm.machineBrand.trim() || undefined,
    machineModel: advancedForm.machineModel.trim() || undefined,
    modelName: advancedForm.modelName.trim() || undefined,
    engineBrand: advancedForm.engineBrand.trim() || undefined,
    engineType: advancedForm.engineType.trim() || undefined
  })
)

/**
 * 卡片要展示的命中依据。
 * 后端优先（/oem-catalog/search 的 matches）；降级到旧 API 时本地按同口径现算，
 * 保证「降级」不会退化成一个没有命中提示的列表 —— 那正是客户判定「没收录」的场景。
 */
function hitMatches(hit: AggregateSearchHit): SearchMatch[] {
  if (hit.matches && hit.matches.length > 0) return hit.matches
  if (!hasQueryContext(currentQueryContext.value)) return []
  return collectLocalMatches(currentQueryContext.value, hit)
}
function crossRefCount(hit: AggregateSearchHit): number {
  return hit.crossReferenceCount ?? hit.oemList?.length ?? 0
}

// ===== 搜索结果状态 =====
const loading = ref(false)
// 🔧 fix(2026-08-23 走查): 区分新搜索与加载更多 (后者累积结果不替换)
const _loadMoreInFlight = ref(false)
const results = ref<AggregateSearchHit[]>([])
const total = ref(0)
const totalPages = ref(0)
// 2026-12-15: hasMore 增加「服务端已无更多」闩锁 —— 加载更多时若本页返回的条目全是已展示过的
//   （分页期间后台数据重排/去重命中），results.length 会永远小于 total，只按长度判断会无限加载。
const reachedEnd = ref(false)
const hasMore = computed(() => !reachedEnd.value && results.value.length < total.value)
const lastError = ref('')

// 🔧 fix(2026-12-07 走查): 目录默认收起品牌, 避免 1000 机型 DOM 首次渲染卡顿
//   WHY: 之前 v-for 默认展开全部 brand.models.slice(0,8) = ~1000 DOM 节点
//   进搜索页时主线程渲染卡顿明显。改为默认收起, 点品牌按钮再展开。
const expandedBrands = ref<Set<string>>(new Set())
function toggleBrand(brand: string) {
  if (expandedBrands.value.has(brand)) expandedBrands.value.delete(brand)
  else expandedBrands.value.add(brand)
  // 触发响应式 (Set 的 add/delete 不自动触发 ref 更新, 需重新赋值)
  expandedBrands.value = new Set(expandedBrands.value)
}

// ===== 机型目录: 分类 -> 真实机型类型 -> 品牌 =====
// fix(2026-12-07 走查 P0): 原来只有「分类 -> 品牌」两层, Industrial 一类就有 1,516 个品牌,
//   用户必须滚过约 3,960 个品牌才能找到目标 —— 而真实机型类型 (machine_name, 450 种) 完全没用起来。
//   现改为 分类(折叠) -> 类型(前 12, 可展开) -> 类型内热门品牌, 2~3 次点击即可命中。
const CATALOG_BRAND_PAGE = 30
const CATALOG_TYPE_PAGE = 12
const catalogKeyword = ref('')
const catalogBrandLimit = ref<Record<string, number>>({})
const catalogTypeLimit = ref<Record<string, number>>({})
// 展开状态用 Set 而非对象: 分类/类型数量固定且需要频繁判断
const catalogOpenCategories = ref<Set<string>>(new Set())
const catalogExpandedTypes = ref<Set<string>>(new Set())
const catalogSearching = computed(() => catalogKeyword.value.trim().length > 0)

// 有类型的分类集合 (老数据结构没有 types 时回退到品牌列表)
const catalogCategories = computed(() => machineCatalog.value.categories)
const firstCatalogCategory = computed(() =>
  catalogCategories.value.find((category) => (category.types?.length ?? 0) > 0)?.category
  ?? catalogCategories.value[0]?.category ?? '')
function isCatalogCategoryOpen(category: string): boolean {
  if (catalogOpenCategories.value.has(category)) return true
  // 初始 (用户还没点过任何分类) 时默认展开第一个, 否则首屏一片折叠、看不出目录有内容
  return catalogOpenCategories.value.size === 0 && category === firstCatalogCategory.value
}
function toggleCatalogCategory(category: string) {
  const next = new Set(catalogOpenCategories.value)
  if (next.has(category)) next.delete(category)
  else next.add(category)
  catalogOpenCategories.value = next
}

function catalogTypesOf(category: MachineCatalogCategory): MachineCatalogType[] {
  const types = category.types ?? []
  return types.slice(0, catalogTypeLimit.value[category.category] ?? CATALOG_TYPE_PAGE)
}
function showMoreCatalogTypes(category: MachineCatalogCategory) {
  const current = catalogTypeLimit.value[category.category] ?? CATALOG_TYPE_PAGE
  catalogTypeLimit.value = { ...catalogTypeLimit.value, [category.category]: current + CATALOG_TYPE_PAGE }
}
function catalogTypeKey(category: string, typeName: string): string {
  return category + '|' + typeName
}
function isCatalogTypeOpen(category: string, typeName: string): boolean {
  return catalogExpandedTypes.value.has(catalogTypeKey(category, typeName))
}
function toggleCatalogType(category: string, typeName: string) {
  const key = catalogTypeKey(category, typeName)
  const next = new Set(catalogExpandedTypes.value)
  if (next.has(key)) next.delete(key)
  else next.add(key)
  catalogExpandedTypes.value = next
}

function catalogBrandsOf(category: MachineCatalogCategory): MachineCatalogBrand[] {
  const limit = catalogBrandLimit.value[category.category] ?? CATALOG_BRAND_PAGE
  return category.brands.slice(0, limit)
}
function showMoreCatalogBrands(category: MachineCatalogCategory) {
  const current = catalogBrandLimit.value[category.category] ?? CATALOG_BRAND_PAGE
  catalogBrandLimit.value = { ...catalogBrandLimit.value, [category.category]: current + CATALOG_BRAND_PAGE }
}

// 目录内搜索走后端全量: 每个分类只带 80 个头部品牌, 内存过滤会漏掉长尾品牌与机型类型
const catalogSearchResult = ref<MachineCatalogSearchResponse | null>(null)
const catalogSearchLoading = ref(false)
let catalogSearchTimer: ReturnType<typeof setTimeout> | null = null
watch(catalogKeyword, (raw) => {
  if (catalogSearchTimer) clearTimeout(catalogSearchTimer)
  const keyword = raw.trim()
  if (keyword.length < 2) {
    catalogSearchResult.value = null
    catalogSearchLoading.value = false
    return
  }
  catalogSearchTimer = setTimeout(() => {
    catalogSearchLoading.value = true
    publicSearchApi.machineCatalogSearch(keyword, 8)
      .then((resp) => { catalogSearchResult.value = resp })
      .catch(() => { catalogSearchResult.value = null })
      .finally(() => { catalogSearchLoading.value = false })
  }, 300)
})

// 目录总量: 页头给"共 N 类型 / M 品牌", 让用户一眼看出目录不是空的
const catalogTotals = computed(() => {
  const categories = machineCatalog.value.categories
  return {
    types: machineCatalog.value.typeCount ?? categories.reduce((sum, c) => sum + (c.types?.length ?? 0), 0),
    brands: categories.reduce((sum, category) => sum + (category.brandCount ?? category.brands.length), 0),
    models: categories.reduce((sum, category) => sum + (category.modelCount ?? 0), 0)
  }
})

// 🔧 fix(2026-08-23 走查): 目录选中态 — 之前点击品牌/机型无任何视觉反馈
//   (el-button text 无 active 样式), 用户不知道当前选中了什么。
//   selectedCatalog 记录最近一次目录选择, 模板按钮按需高亮 (暗色底 + 主题色文字)。
const selectedCatalog = ref<{ category: string; type?: string; brand?: string; model?: string } | null>(null)

// 🔧 fix(2026-08-23 走查): 批量粘贴对话框 — 旧 SearchView 含此功能 (P3.2 Task 10),
//   重构成 AggregateSearchView 时未迁移, /search 又重定向到 /search/aggregate → 用户报"批量查询界面没了"。
//   修复: 顶部搜索框旁加"批量粘贴"按钮 → 弹 el-dialog, 复用 SearchView 的批量粘贴逻辑 (textarea 解析 + 进度条 + 命中表)。
const batchDialogOpen = ref(false)
const batchInput = ref('')
const batchLoading = ref(false)
const batchError = ref('')
const batchResults = ref<BatchOemResult[]>([])
const batchTotal = ref(0)
const batchHits = ref(0)
const batchMiss = ref(0)
const batchElapsedMs = ref(0)
const batchStateKey = 'sakurafilter:aggregate-batch-state'
const batchParsedPreview = computed(() => {
  const oems = batchInput.value
    .split(/[\t\n,;]+/)
    .map((s) => s.trim())
    .filter(Boolean)
  const unique = [...new Set(oems)]
  return { raw: oems.length, unique: unique.length, duplicates: oems.length - unique.length }
})
function openBatchSearch() {
  batchDialogOpen.value = true
}
async function doBatchSearch() {
  batchError.value = ''
  const oems = [...new Set(
    batchInput.value.split(/[\t\n,;]+/).map((s) => s.trim()).filter(Boolean)
  )]
  if (oems.length === 0) { ElMessage.warning(t('pub.batchPasteRequired')); return }
  if (oems.length > 500) { ElMessage.error(t('pub.batchTooMany', { count: oems.length })); return }
  batchLoading.value = true
  const t0 = performance.now()
  try {
    const resp = await searchApi.batchOem({ oems })
    batchResults.value = resp.results
    batchTotal.value = resp.total
    batchHits.value = resp.hits
    batchMiss.value = resp.miss
    batchElapsedMs.value = Math.round(performance.now() - t0)
    batchDialogOpen.value = false
    // 查询结果固定展示在页面主体下方；关闭输入弹窗后主动定位，避免结果已返回但用户误以为页面没有内容。
    await nextTick()
    // el-dialog 关闭动画期间主滚动容器仍会锁定，等待过渡结束后再定位才可靠。
    await new Promise<void>((resolve) => window.setTimeout(resolve, 320))
    document.querySelector<HTMLElement>('[data-testid="batch-results-section"]')?.scrollIntoView({
      // 使用 auto 保证结果立即可见，避免用户在滚动动画期间再次点击或误判无结果。
      behavior: 'auto',
      block: 'start'
    })
  } catch (e: any) {
    batchError.value = e?.message || t('pub.batchQueryFailed')
    batchResults.value = []
    batchTotal.value = 0; batchHits.value = 0; batchMiss.value = 0
  } finally { batchLoading.value = false }
}
function clearBatch() {
  batchInput.value = ''
  batchResults.value = []
  batchError.value = ''
  batchTotal.value = 0; batchHits.value = 0; batchMiss.value = 0; batchElapsedMs.value = 0
  sessionStorage.removeItem(batchStateKey)
  // 清空批量上下文后交还给普通高级搜索：保留既有结果，但不残留批量分区与统计。
}

function persistBatchState() {
  if (batchTotal.value === 0 && batchResults.value.length === 0) return
  sessionStorage.setItem(batchStateKey, JSON.stringify({
    input: batchInput.value, results: batchResults.value, total: batchTotal.value,
    hits: batchHits.value, miss: batchMiss.value, elapsedMs: batchElapsedMs.value,
    scrollY: window.scrollY
  }))
}

function restoreBatchState() {
  try {
    const raw = sessionStorage.getItem(batchStateKey)
    if (!raw) return
    const saved = JSON.parse(raw)
    if (!Array.isArray(saved.results) || !saved.results.length) return
    batchInput.value = saved.input || ''
    batchResults.value = saved.results
    batchTotal.value = Number(saved.total) || saved.results.length
    batchHits.value = Number(saved.hits) || saved.results.filter((r: BatchOemResult) => r.hit).length
    batchMiss.value = Number(saved.miss) || saved.results.filter((r: BatchOemResult) => !r.hit).length
    batchElapsedMs.value = Number(saved.elapsedMs) || 0
    nextTick(() => window.scrollTo({ top: Number(saved.scrollY) || 0, behavior: 'auto' }))
  } catch {
    sessionStorage.removeItem(batchStateKey)
  }
}
// ===== W6 (2026-10-01 走查): 批量结果分区 (已匹配 / 未匹配) =====
//   WHY: 用户需求 5 — 未命中的 OEM 需要单独成区, 才能对其做"快捷添加"(补录缺失数据)。
const batchHitRows = computed(() => batchResults.value.filter((r) => r.hit))
const batchMissRows = computed(() => batchResults.value.filter((r) => !r.hit))
// 批量命中结果复用高级搜索的产品卡片，避免另起一套表格展示，且不改写普通搜索 results。
const batchHitCards = computed<AggregateSearchHit[]>(() => batchHitRows.value.map((row) => ({
  key: `batch-${row.productId ?? row.oem}`,
  productName1: row.productName1,
  productName2: null,
  oem2: row.oem2,
  type: 'product',
  remark: null,
  media: null,
  primaryImageKey: null,
  primaryImageUrl: null,
  oemList: [{
    oemBrand: row.oemBrand,
    oemNo3: row.oem,
    oem2: row.oem2,
    sortOrder: 0,
    machineType: null,
    isPublished: true,
    brandSortOrder: null
  }],
  machineList: [],
  formatted: null,
  rankingScore: null
})))

// ===== W7: 未匹配行快捷添加 (页内弹窗直接新建产品, 复用 POST /api/admin/products, 策略 Operator) =====
const quickAddVisible = ref(false)
const quickAddSourceOem = ref('')

function openQuickAdd(row: BatchOemResult) {
  // 复用后台写接口 → 未登录先引导登录 (回跳当前页), 不新增公开写接口
  if (!isAuthenticated()) {
    ElMessage.warning(t('pub.quickAddNeedLogin'))
    router.push({ path: '/login', query: { redirect: route.fullPath } })
    return
  }
  quickAddSourceOem.value = row.oem
  quickAddVisible.value = true
}
async function onFullProductSaved() {
  quickAddVisible.value = false
  await doBatchSearch()
  await doSearch()
}

// 🔧 fix(2026-08-23 走查): 加载更多 — page++ 后调 doSearch, 因 _loadMoreInFlight 累积结果
async function loadMore() {
  if (!hasMore.value || loading.value) return
  _loadMoreInFlight.value = true
  page.value++
  try { await doSearch() } finally { _loadMoreInFlight.value = false }
}
// 展开的聚合卡片使用服务端提供的公开键。
const expandedKeys = ref<Set<string>>(new Set())
// V24-F38 (spec 改进建议): 标记本次搜索是否降级到旧 API
//   - true: 聚合 API 404, 降级到 searchApi.search, 无 oemList/machineList 嵌套
//   - false: 聚合 API 正常, 完整渲染
//   - 渲染时检查: 降级时隐藏 "展开 OEM" 按钮 + 机型列表区域
const isLegacyFallback = ref(false)
const machineCatalog = ref<MachineCatalogResponse>({ categories: [] })
// 🔧 fix(审查): 目录为空时 grid 回退单列 — 原两列模板 (220px+1fr) 在 aside 不渲染时
//   只剩 1 个子项 → 内容被压缩在 220px 列 (用户实测 "页面居左 + 搜索框宽度异常")
const hasMachineCatalog = computed(() => machineCatalog.value.categories.some((c) => c.brands.length > 0))
// 🔧 fix(审查): 程序性批量更新标志 (selectMachine 合并触发, 防重复请求)
let programmaticUpdate = false

// 页面内主按钮切换面板: 同步 URL, 保证刷新/分享后状态一致。
function toggleAdvanced() {
  showAdvanced.value = !showAdvanced.value
  syncUrl()
}

// Product 入口写 advanced=0, 分享链接可带 advanced=1; query 变化需驱动面板状态。
watch(() => route.query.advanced, (value) => {
  const next = value === '1'
  if (showAdvanced.value !== next) showAdvanced.value = next
})

// ===== 防抖 + AbortController (Task 1.3.5) =====
let debounceTimer: number | null = null
let abortCtrl: AbortController | null = null

async function doSearch() {
  // 取消前序请求 (快速连续搜索时只保留最后一次)
  if (abortCtrl) abortCtrl.abort()
  abortCtrl = new AbortController()

  if (!hasCondition.value) {
    // W5: 合并面板后条件来源变多, 空条件提示不能只提关键词 (见 t('common.feedback.warn_empty_form'))
    ElMessage.warning(t('common.feedback.warn_empty_form'))
    results.value = []
    total.value = 0
    totalPages.value = 0
    reachedEnd.value = false
    return
  }

  const isLoadMore = _loadMoreInFlight.value
  loading.value = true
  lastError.value = ''
  try {
    // V24-F38: 改用 searchWithFallback, 支持聚合 API 404 时降级到旧 API
    //   WHY 不直接用 publicSearchApi.aggregate: 降级逻辑封装在 searchWithFallback 中
    //   降级时 wasLastSearchLegacyFallback() 返回 true, 设置 isLegacyFallback 标志
    const resp: AggregateSearchResponse = await searchWithFallback(
      {
        q: q.value.trim() || undefined,
        page: page.value,
        pageSize: pageSize.value,
        tolerance: advancedForm.tolerance,
        type: advancedForm.type || undefined,
        machineCategory: advancedForm.machineCategory || undefined,
        machineName: advancedForm.machineName || undefined,
        // W4/W5: 8 字段多框条件 (后端任一非空 → 走 PG 精确过滤; 与 q 可叠加)
        oemBrand: advancedForm.oemBrand.trim() || undefined,
        oemNo3: advancedForm.oemNo3.trim() || undefined,
        machineBrand: advancedForm.machineBrand.trim() || undefined,
        machineModel: advancedForm.machineModel.trim() || undefined,
        modelName: advancedForm.modelName.trim() || undefined,
        engineBrand: advancedForm.engineBrand.trim() || undefined,
        engineType: advancedForm.engineType.trim() || undefined,
        // 尺寸字段独立过滤；undefined 表示不参与。
        d1: advancedForm.d1 ?? undefined,
        d2: advancedForm.d2 ?? undefined,
        d3: advancedForm.d3 ?? undefined,
        d4: advancedForm.d4 ?? undefined,
        h1: advancedForm.h1 ?? undefined,
        h2: advancedForm.h2 ?? undefined,
        h3: advancedForm.h3 ?? undefined,
        h4: advancedForm.h4 ?? undefined
      },
      abortCtrl.signal
    )
    // V24-F38: 检查是否降级, 降级时隐藏 oemList/machineList 展开按钮
    isLegacyFallback.value = wasLastSearchLegacyFallback()
    if (isLegacyFallback.value) {
      // V24-F40: 5 秒去重, 避免连续搜索时 ElMessage.warning 刷屏
      //   WHY: 用户输入关键词时 500ms 防抖触发搜索, 连续输入会多次降级
      //        5 秒窗口内只提示一次, 类似后端 ETL 告警抑制窗口
      if (shouldShowLegacyFallbackWarn()) {
        ElMessage.warning(t('pub.aggDegraded'))
      }
    }
    // 🔧 fix(2026-08-23 走查): 加载更多累积结果, 新搜索/筛选仍重置
    // 2026-12-15: 累积时按 key 去重 —— 翻页期间后台 ETL 可能重排，旧偏移会重复返回同一条，
    //   卡片出现重复产品比"少一条"更像 bug（客户会以为站内数据重复）。去重后若本页无新增，
    //   置 reachedEnd，避免 hasMore 永远为真导致无限加载。
    if (isLoadMore) {
      const seen = new Set(results.value.map((h) => h.key))
      const fresh = (resp.hits || []).filter((h) => !seen.has(h.key))
      results.value = results.value.concat(fresh)
      if (fresh.length === 0) reachedEnd.value = true
    } else {
      results.value = resp.hits || []
      reachedEnd.value = false
    }
    total.value = resp.total
    totalPages.value = resp.totalPages
  } catch (e: any) {
    // AbortError 静默 (用户快速输入时正常取消)
    if (e?.name === 'CanceledError' || e?.code === 'ERR_CANCELED') return
    lastError.value = e?.problem?.detail || e?.response?.data?.detail || e?.response?.data?.error || e?.message || t('pub.searchFailed')
    results.value = []
    total.value = 0
    totalPages.value = 0
    reachedEnd.value = false
  } finally {
    loading.value = false
  }
}

// 🔧 fix(2026-08-22 走查 P2-1): 已在聚合搜索页时, 用顶部全局搜索框输入回车
//   → 路由 query.q 变化但组件复用不重挂载 → onMounted 不触发, q ref 不更新 → 结果区空。
//   watch route.query.q: 同步到 q ref 并立即搜索 (programmaticUpdate 跳过 watch(q) 防抖防重复)。
watch(() => route.query.q as string | undefined, (newQ, oldQ) => {
  if (newQ === oldQ) return
  programmaticUpdate = true
  setTimeout(() => { programmaticUpdate = false }, 0)
  q.value = (newQ as string) || ''
  page.value = 1
  syncUrl()
  doSearch()
})

// q 输入 → 500ms 防抖搜索
watch(q, () => {
  if (programmaticUpdate) return
  if (debounceTimer) window.clearTimeout(debounceTimer)
  // 🔧 fix(2026-10-01 走查): 清空关键词/点「清空」后已无任何条件时, 自动触发路径不得发起搜索 —
  //   否则误弹「请在融合搜索框或 8 字段中输入至少一项」。与 clearSearch() 空态一致: 静默重置结果。
  if (!hasCondition.value) {
    results.value = []
    total.value = 0
    totalPages.value = 0
    return
  }
  debounceTimer = window.setTimeout(() => {
    page.value = 1
    syncUrl()
    doSearch()
  }, 500)
})

// 翻页
watch(page, () => {
  syncUrl()
  doSearch()
})

// 高级筛选变化 → 立即搜索 (用户主动改条件, 无需防抖)
watch(advancedForm, () => {
  if (programmaticUpdate) return
  // 🔧 fix(2026-10-01 走查): 8 字段/尺寸被清空且无其它条件时, 不应自动搜索 (同 watch(q) 守卫理由)
  if (!hasCondition.value) {
    results.value = []
    total.value = 0
    totalPages.value = 0
    return
  }
  page.value = 1
  // 2026-12-14: 8 字段/联想选中同样要同步 URL，否则「选中品牌 → 刷新」条件丢失，
  //   而分享出去的高级搜索链接也只剩关键词。
  syncUrl()
  doSearch()
}, { deep: true })

// URL 同步 (刷新页面可还原状态)
function syncUrl() {
  const query: Record<string, string> = {}
  if (q.value.trim()) query.q = q.value.trim()
  if (page.value > 1) query.page = String(page.value)
  if (advancedForm.type) query.type = advancedForm.type
  if (advancedForm.machineCategory) query.machineCategory = advancedForm.machineCategory
  // 机型类型也进 URL: 分享"某类机型适配产品"的链接要能还原
  if (advancedForm.machineName) query.machineName = advancedForm.machineName
  if (advancedForm.tolerance !== 5) query.tolerance = String(advancedForm.tolerance)
  // 面板展开状态进入 URL: 分享链接可直接打开条件区, Product 入口则用 advanced=0 收起。
  if (showAdvanced.value) query.advanced = '1'
  // W5 (2026-10-01 走查): 合并面板新增的 8 字段 + 6 尺寸同样需要同步,
  //   否则刷新/分享链接后 OEM Brand、尺寸等条件全部丢失 (与 advancedForm 初始 queryStr/queryNum 读取对称)。
  for (const f of EIGHT_FIELDS.value) {
    const value = advancedForm[f.key].trim()
    if (value) query[f.key] = value
  }
  for (const d of DIMENSIONS) {
    const value = advancedForm[d.key]
    if (value !== undefined) query[d.key] = String(value)
  }
  router.replace({ path: '/search/aggregate', query })
}

// 展开/收起聚合卡片的 oemList
function toggleExpand(key: string) {
  const next = new Set(expandedKeys.value)
  if (next.has(key)) next.delete(key)
  else next.add(key)
  expandedKeys.value = next
}

function getPrimaryOem(hit: AggregateSearchHit) {
  return hit.oemList?.find((item) => item.oemNo3)
}

function getPublicOemLabel(hit: AggregateSearchHit): string {
  return hit.oemNo1Display || getPrimaryOem(hit)?.oemNo3 || hit.oem2 || 'OEM -'
}

function stripSearchHighlight(value: string | null | undefined): string | undefined {
  return value?.replace(/<\/?mark>/gi, '')
}

const placeholderImage = '/images/product-placeholder.svg'

function getPrimaryImageUrl(hit: AggregateSearchHit): string {
  // 🔧 fix(2026-08-24): 优先用后端回填的 R2 主图 (经 /api/public/images 代理);
  //   旧 /oem2/{oem3}.jpg 静态路径仅作降级 (nginx 静态目录, 容器重建会丢图)
  if (hit.primaryImageUrl) return hit.primaryImageUrl
  // 正式 OEM NO.1 目录没有关联图片时必须显示占位图，不能误读旧产品表中的同名 OEM3 图片。
  if (hit.oemNo1Display) return placeholderImage
  const oemNo3 = getPrimaryOem(hit)?.oemNo3
  return oemNo3 ? `/oem2/${encodeURIComponent(oemNo3)}.jpg` : placeholderImage
}

// 🔧 fix(2026-08-24): 无主图产品的占位块缩写 (OIL FILTER → OIL), 未配图产品全覆盖
// fix(2026-12-07 走查): 无主图时占位块原来直接取 type 前 4 字母, type=others 会显示 "OTHE",
//   用户完全看不懂。改为已知分类 -> 中文/短码, others 退到产品名首词, 再兜底 "FILTER"。
const TYPE_ABBREV: Record<string, string> = {
  air: 'AIR', oil: 'OIL', fuel: 'FUEL', hydraulic: 'HYD', cabin: 'CAB',
  separator: 'SEP', breather: 'BRTH', process: 'PROC', accessory: 'ACC', others: 'OTHR',
  airfilter: 'AIR', oilfilter: 'OIL', fuelfilter: 'FUEL', hydraulicfilter: 'HYD', cabinfilter: 'CAB'
}
function getTypeAbbrev(hit: AggregateSearchHit): string {
  const raw = (hit.type || '').trim().toLowerCase().replace(/[^a-z]/g, '')
  if (raw && TYPE_ABBREV[raw]) return TYPE_ABBREV[raw]
  // others / 空: 用产品名首词, 比 "OTHE" 有信息量
  const name = (hit.productName1 || '').trim().split(/\s+/)[0] || ''
  if (name.length >= 2) return name.slice(0, 4).toUpperCase()
  return 'FILTER'
}

// 卡片"适配机型"摘要: 后端已按 (brand, model) 去重返回, 这里只取前几个做预览
function machineLabels(hit: AggregateSearchHit, max = 2): string[] {
  const labels: string[] = []
  const seen = new Set<string>()
  for (const app of hit.machineList || []) {
    const brand = (app.machineBrand || '').trim()
    const model = (app.machineModel || app.modelName || '').trim()
    if (!brand && !model) continue
    const label = [brand, model].filter(Boolean).join(' ')
    if (seen.has(label)) continue
    seen.add(label)
    labels.push(label)
    if (labels.length >= max) break
  }
  return labels
}
function machineTotal(hit: AggregateSearchHit): number {
  return (hit.machineList || []).length
}

function usePlaceholder(event: Event): void {
  const image = event.currentTarget as HTMLImageElement | null
  if (image && image.src !== new URL(placeholderImage, window.location.origin).href) {
    image.src = placeholderImage
  }
}

// V2 Task 4.4: 跳转产品详情 SEO URL
//   AggregateSearchHit 含产品名和 OEM3，可拼完整 SEO URL。
// 🔧 fix(2026-08-23 走查): window.location.href 整页刷新 → router.push 无刷新跳转。
//   /seo/{oem} 是 SPA 路由 (ProductDetailView), 整页刷新会白屏重载 (用户感知"半秒多");
//   router.push 同一 URL 无刷新, 详情进入感知瞬间 (URL 不变, SEO/分享不受影响)。
function viewDetail(hit: AggregateSearchHit) {
  persistBatchState()
  // 2026-12-14: 带上「客户搜了什么」—— 详情页据此回显「你的查询命中本条交叉引用」。
  //   WHY 不进后端: 详情接口只按 OEM 编号取数（SEO/分享链接要保持干净），
  //   查询上下文属于一次浏览的临时上下文，放 URL 上刷新/分享后仍能复现，且可被 E2E 断言。
  const query = toQueryParams(currentQueryContext.value)
  if (hit.oemNo1Display) {
    void router.push({ name: 'SeoProductDetail', params: { oem: hit.key }, query })
    return
  }
  const firstOem = getPrimaryOem(hit)
  const url = buildProductUrl({
    productName1: stripSearchHighlight(hit.productName1),
    productName2: stripSearchHighlight(hit.productName2),
    oemBrand: firstOem?.oemBrand,
    oemNo3: firstOem?.oemNo3,
    oemNoDisplay: firstOem?.oemNo3 || hit.oem2
  })
  void router.push({ path: url, query })
}

// 清空搜索
function clearSearch() {
  q.value = ''
  advancedForm.type = ''
  advancedForm.machineCategory = ''
  advancedForm.machineName = ''
  advancedForm.tolerance = 5
  // W5: 合并面板新增条件必须一并清空, 否则"清空"后仍被 8 字段/尺寸过滤 (用户会以为清空无效)
  for (const f of EIGHT_FIELDS.value) advancedForm[f.key] = ''
  for (const d of DIMENSIONS) advancedForm[d.key] = undefined
  page.value = 1
  results.value = []
  total.value = 0
  // 清空高级搜索时同步退出批量结果模式，避免批量结果遮挡后续筛选。
  clearBatch()
  syncUrl()
}

async function loadMachineCatalog() {
  try {
    // 🔧 fix(2026-08-22 走查 P3-3): 目录 15.5MB JSON (gzip 4.2MB) 每次进页都拉取 → sessionStorage 缓存 30 分钟,
    //   配合后端 MemoryCache (30 分钟 TTL) 双重减少传输与构建开销。
    // 🔧 fix(2026-12-07 走查): key v1 → v2 — 目录结构变了 (只含有数据分类 + 品牌/机型计数),
    //   浏览器里残留的 v1 缓存会让用户继续看到"5 个分类全空、机型都在 others"的旧数据。
    // v3: 目录新增真实机型类型 (machine_name) 二级结构。老缓存的 categories[].types 为空,
    //   前端会回退到品牌列表渲染 -> 用户看不到新的类型导航, 所以必须换 key 并清掉旧版本。
    const CACHE_KEY = 'machine-catalog-v3'
    for (const legacy of ['machine-catalog-v1', 'machine-catalog-v2']) {
      try { sessionStorage.removeItem(legacy) } catch { /* ignore */ }
    }
    const cachedRaw = sessionStorage.getItem(CACHE_KEY)
    if (cachedRaw) {
      machineCatalog.value = JSON.parse(cachedRaw)
      return
    }
    // 🔧 fix(2026-12-07 走查): 目录改为"首屏不阻塞" — 详情/搜索不该等目录。
    //   onMounted 里不 await 本函数, 目录到达后由响应式补渲染左侧栏。
    machineCatalog.value = await publicSearchApi.machineCatalog()
    try { sessionStorage.setItem(CACHE_KEY, JSON.stringify(machineCatalog.value)) } catch { /* 超限忽略 */ }
    // 30 分钟后清除, 由下一次加载刷新
    setTimeout(() => { try { sessionStorage.removeItem(CACHE_KEY) } catch { /* ignore */ } }, 30 * 60 * 1000)
  } catch (error) {
    // 目录加载失败不阻断公开搜索，避免辅助导航影响主流程。
    console.warn('[AggregateSearchView] 机型目录加载失败', error)
  }
}

function selectMachine(category: string, brand?: string, model?: string, machineType?: string) {
  // 🔧 fix(审查): 程序性批量更新标志 — selectMachine 同时改 machineCategory + 机型字段,
  //   watch(advancedForm)(立即) + watch(q)(500ms 防抖) 会触发两次 doSearch (用户实测 "快速显示两遍")
  //   setTimeout 0 是宏任务: watch 回调(微任务)执行时标志仍为 true → 跳过; 随后清除 → 后续手动输入不受影响
  programmaticUpdate = true
  setTimeout(() => { programmaticUpdate = false }, 0)
  const categoryMap: Record<string, string> = {
    Agriculture: 'agriculture', Commercial: 'commercial', Construction: 'construction',
    Industrial: 'industrial', others: 'others'
  }
  advancedForm.machineCategory = categoryMap[category] || ''
  // 🔧 fix(2026-12-07 走查): 目录点击改为机型条件过滤, 不再把品牌/型号塞进关键词框。
  //   WHY: 原实现 q='CAT' 走全文检索, 会命中产品名/其它字段里含 CAT 的产品,
  //     与"这台机器上适配的产品"语义不符; 且关键词框被覆盖, 用户已输入的条件被冲掉。
  //   现改为 machineBrand / machineModel 精确过滤 (与高级搜索 8 字段同一套条件), 关键词保持不变可叠加。
  advancedForm.machineBrand = brand || ''
  advancedForm.machineModel = model || ''
  // 目录二级 = 真实机型类型。点类型时只按类型过滤(品牌/型号留空); 点类型下的品牌时三者叠加。
  advancedForm.machineName = machineType || ''
  // 🔧 fix(2026-08-23 走查): 记录目录选中态供按钮高亮
  selectedCatalog.value = { category, type: machineType, brand, model }
  page.value = 1
  syncUrl()
  doSearch()
}

// 🔧 fix(2026-12-07 走查): 高级搜索 8 字段智能联想
//   - 后端接口按字段返回 distinct 候选 (输入 ≥2 字符, 最多 20 条)
//   - 前端 5 分钟 LRU 缓存: 同一前缀反复聚焦/清空不重复打接口
//   - oemNo2 在正式数据中不存在 (后端也返回空), 字段保持禁用
const TYPEAHEAD_CACHE_TTL_MS = 5 * 60 * 1000
const typeaheadCache = new Map<string, { items: string[]; at: number }>()
const EIGHT_FIELD_TO_TYPEAHEAD: Record<EightFieldKey, string> = {
  oemBrand: 'oem-brand',
  oemNo2: 'oem-no2',
  oemNo3: 'oem-no3',
  machineBrand: 'machine-brand',
  machineModel: 'machine-model',
  modelName: 'model-name',
  engineBrand: 'engine-brand',
  engineType: 'engine-type'
}

// 2026-12-14: 联想候选项带上「来源字段」。
//   WHY: 同一个词可能在不同字段下都有候选（例如 "99" 在 OEM Brand 里是 "UMWELT TECHNIK 99"），
//        下拉里不标来源，客户不知道这个候选会被填进哪个条件、也就无法判断点了会不会有结果。
type EightFieldSuggestion = { value: string; source: string }

async function suggestEightField(
  key: EightFieldKey,
  query: string,
  cb: (items: EightFieldSuggestion[]) => void
) {
  const keyword = query.trim()
  // 少于 2 字符不请求: 后端会做全表 ILIKE, 也是接口自身的下限约定
  if (key === 'oemNo2' || keyword.length < 2) {
    cb([])
    return
  }
  // 来源标签与面板上的字段名完全一致，客户看到的就是他正在填的那个框
  const source = EIGHT_FIELDS.value.find((field) => field.key === key)?.label ?? key
  const withSource = (items: string[]): EightFieldSuggestion[] =>
    items.map((value) => ({ value, source }))
  const cacheKey = `${key}:${keyword.toLowerCase()}`
  const cached = typeaheadCache.get(cacheKey)
  if (cached && Date.now() - cached.at < TYPEAHEAD_CACHE_TTL_MS) {
    cb(withSource(cached.items))
    return
  }
  try {
    const resp = await publicSearchApi.typeahead(EIGHT_FIELD_TO_TYPEAHEAD[key], keyword, 20)
    const items = resp.items || []
    typeaheadCache.set(cacheKey, { items, at: Date.now() })
    // 缓存上限: 简单裁剪 (联想缓存不需要精确 LRU, 控制内存即可)
    if (typeaheadCache.size > 300) {
      const firstKey = typeaheadCache.keys().next().value
      if (firstKey) typeaheadCache.delete(firstKey)
    }
    cb(withSource(items))
  } catch {
    // 联想失败不打断搜索: 用户仍可手动输入完整值
    cb([])
  }
}

// el-autocomplete 的 fetch-suggestions 需要固定签名; 用工厂函数绑定字段名, 避免模板内联箭头函数丢类型
function suggestionsFor(key: EightFieldKey) {
  return (query: string, cb: (items: EightFieldSuggestion[]) => void) => {
    void suggestEightField(key, query, cb)
  }
}

/**
 * 选中联想候选 = 一次已完成的查询意图，必须立刻出结果。
 * WHY 显式处理（2026-12-14 用户体验）:
 *   客户输入 99 → 点联想里的 "UMWELT TECHNIK 99" → 若界面毫无反应（没搜索、卡片也没有品牌），
 *   只会得出「联想是假的」这一种结论。选中候选与继续打字语义不同，不能让它只填框不查询。
 * 重复点击同一候选时值不变、watch 不触发，所以这里必须显式调用（doSearch 自带 abort 去重）。
 */
function onPickSuggestion() {
  if (!hasCondition.value) return
  if (page.value !== 1) page.value = 1
  syncUrl()
  void doSearch()
}

// 取 _formatted 字段值 (后端高亮版本, 前端 sanitizeFormatted 双保险)
function getHighlighted(hit: AggregateSearchHit, field: string): string {
  const formatted = hit.formatted as Record<string, unknown> | null
  const raw = formatted?.[field]
  if (typeof raw === 'string') return sanitizeFormatted(raw)
  // 降级: 用原始字段 (无高亮)
  const fallback = (hit as unknown as Record<string, unknown>)[field]
  return typeof fallback === 'string' ? fallback : ''
}

// 滚动到底自动加载下一页 (长列表连续浏览); 按钮保留作为显式入口与兜底
function onResultsScroll() {
  if (!hasMore.value || loading.value || batchTotal.value > 0) return
  const doc = document.documentElement
  if (doc.scrollHeight - (doc.scrollTop + window.innerHeight) < 320) void loadMore()
}

onMounted(() => {
  window.addEventListener('scroll', onResultsScroll, { passive: true })
  restoreBatchState()
  loadMachineCatalog()
  // W5: 首屏条件判断改用 hasCondition — 合并面板后 URL 可能只带 oemBrand/尺寸等条件 (原判断会漏掉不搜索)
  if (hasCondition.value) doSearch()
})

onBeforeUnmount(persistBatchState)

onBeforeUnmount(() => {
  window.removeEventListener('scroll', onResultsScroll)
  if (debounceTimer) window.clearTimeout(debounceTimer)
  if (catalogSearchTimer) clearTimeout(catalogSearchTimer)
  if (abortCtrl) abortCtrl.abort()
})
</script>

<template>
  <!-- P-Admin-UX: 改 max-w-screen-2xl mx-auto → w-full, 撑满容器 (同 AdminProductsView 先例: 原 1536px 限制下内容只占左侧, 右侧留白) -->
  <div class="p-4 w-full">
    <div :class="hasMachineCatalog ? 'lg:grid lg:grid-cols-[220px_minmax(0,1fr)] lg:gap-6' : ''">
      <aside
        v-if="hasMachineCatalog"
        class="hidden lg:block self-start sticky top-4 max-h-[calc(100vh-5rem)] overflow-y-auto border border-gray-200 p-3 dark:border-[var(--color-border)]"
        :aria-label="t('pub.catalogAria')"
        data-testid="machine-catalog"
      >
        <div class="pb-2 mb-2 border-b border-gray-200 dark:border-[var(--color-border)]">
          <div class="text-sm font-medium">{{ t('pub.catalogTitle') }}</div>
          <div class="text-xs text-muted mt-1" data-testid="machine-catalog-summary">
            {{ t('pub.catalogTotals', { types: catalogTotals.types, brands: catalogTotals.brands }) }}
          </div>
        </div>
        <!-- 目录内搜索: 走后端全量 (每类只带 80 个头部品牌, 内存过滤会漏长尾) -->
        <el-input
          v-model="catalogKeyword"
          size="small"
          clearable
          :placeholder="t('pub.catalogSearch')"
          class="!mb-2"
          data-testid="machine-catalog-search"
        />

        <div v-if="catalogSearching" data-testid="machine-catalog-search-result">
          <div v-if="catalogSearchLoading" class="py-2 text-xs text-muted">{{ t('pub.searchingEllipsis') }}</div>
          <template v-else-if="catalogSearchResult">
            <div v-if="catalogSearchResult.types.length" class="pb-2 mb-2 border-b border-gray-100 dark:border-[var(--color-border-subtle)]">
              <div class="text-[11px] text-muted mb-1">{{ t('pub.machineType') }}</div>
              <el-button
                v-for="type in catalogSearchResult.types"
                :key="type.name"
                text
                size="small"
                class="!h-auto !px-0 block text-left catalog-node"
                :aria-label="type.name"
                :class="{ 'is-selected': selectedCatalog?.type === type.name }"
                @click="selectMachine(type.category, undefined, undefined, type.name)"
              >
                {{ type.name }}
                <span class="ml-1 text-[10px] text-muted font-normal">{{ type.modelCount }}</span>
              </el-button>
            </div>
            <div v-if="catalogSearchResult.brands.length">
              <div class="text-[11px] text-muted mb-1">{{ t('pub.brand') }}</div>
              <el-button
                v-for="brand in catalogSearchResult.brands"
                :key="brand.brand + '|' + brand.category"
                text
                size="small"
                class="!h-auto !px-0 block text-left catalog-node"
                :aria-label="brand.brand"
                :class="{ 'is-selected': selectedCatalog?.brand === brand.brand }"
                @click="selectMachine(brand.category, brand.brand)"
              >
                {{ brand.brand }}
                <span class="ml-1 text-[10px] text-muted font-normal">{{ brand.modelCount }}</span>
              </el-button>
            </div>
            <div
              v-if="!catalogSearchResult.types.length && !catalogSearchResult.brands.length"
              class="py-3 text-xs text-muted"
            >
              {{ t('pub.catalogNoMatch') }}
            </div>
          </template>
        </div>

        <template v-else>
          <section
            v-for="category in catalogCategories"
            :key="category.category"
            class="py-2 border-b border-gray-100 last:border-b-0 dark:border-[var(--color-border-subtle)]"
            :data-category="category.category"
          >
            <div class="flex items-center">
              <!-- 分类名按钮保持"点即按分类搜索"语义 (折叠用右侧独立按钮, 避免一次点击两种含义) -->
              <el-button
                text
                size="small"
                class="!px-0 !font-medium catalog-node"
                :class="{ 'is-selected': selectedCatalog?.category === category.category && !selectedCatalog?.brand && !selectedCatalog?.type }"
                :title="t('pub.catalogCatTip', { name: category.category, brands: category.brandCount ?? category.brands.length, models: category.modelCount ?? 0 })"
                :aria-label="category.category"
                @click="selectMachine(category.category)"
              >
                {{ category.category }}
                <span class="ml-1 text-[10px] text-muted font-normal">{{ category.brandCount ?? category.brands.length }}</span>
              </el-button>
              <el-button
                text
                size="small"
                class="!px-1 text-[10px]"
                :aria-label="t('pub.catalogExpandCat', { name: category.category })"
                @click.stop="toggleCatalogCategory(category.category)"
              >
                {{ isCatalogCategoryOpen(category.category) ? '▾' : '▸' }}
              </el-button>
            </div>

            <div v-if="isCatalogCategoryOpen(category.category)" class="mt-1 ml-2">
              <!-- 二级: 真实机型类型 (machine_name) -->
              <template v-if="(category.types?.length ?? 0) > 0">
                <div v-for="type in catalogTypesOf(category)" :key="type.name" class="mt-1">
                  <div class="flex items-center">
                    <el-button
                      text
                      size="small"
                      class="!h-auto !px-0 catalog-node"
                      :class="{ 'is-selected': selectedCatalog?.type === type.name && !selectedCatalog?.brand }"
                      :title="t('pub.catalogCatTip', { name: type.name, brands: type.brandCount, models: type.modelCount })"
                      :aria-label="type.name"
                      @click="selectMachine(category.category, undefined, undefined, type.name)"
                    >
                      {{ type.name }}
                      <span class="ml-1 text-[10px] text-muted font-normal">{{ type.modelCount }}</span>
                    </el-button>
                    <el-button
                      v-if="type.brands.length"
                      text
                      size="small"
                      class="!px-1 text-[10px]"
                      :aria-label="t('pub.catalogExpandTypeBrands', { name: type.name })"
                      @click.stop="toggleCatalogType(category.category, type.name)"
                    >
                      {{ isCatalogTypeOpen(category.category, type.name) ? '▾' : '▸' }}
                    </el-button>
                  </div>
                  <div v-if="isCatalogTypeOpen(category.category, type.name)" class="ml-3">
                    <el-button
                      v-for="brand in type.brands"
                      :key="brand.brand"
                      text
                      size="small"
                      class="!h-auto !px-0 block text-left text-gray-500 dark:text-[var(--color-text-muted)] catalog-node"
                      :aria-label="brand.brand"
                      :class="{ 'is-selected': selectedCatalog?.brand === brand.brand && selectedCatalog?.type === type.name }"
                      @click="selectMachine(category.category, brand.brand, undefined, type.name)"
                    >
                      {{ brand.brand }}
                      <span class="ml-1 text-[10px]">{{ brand.modelCount }}</span>
                    </el-button>
                  </div>
                </div>
                <el-button
                  v-if="(category.types?.length ?? 0) > (catalogTypeLimit[category.category] ?? CATALOG_TYPE_PAGE)"
                  text
                  size="small"
                  class="!h-auto !px-0 mt-1 text-xs"
                  @click="showMoreCatalogTypes(category)"
                >
                  {{ t('pub.catalogMoreTypesCount', { count: (category.types?.length ?? 0) - (catalogTypeLimit[category.category] ?? CATALOG_TYPE_PAGE) }) }}
                </el-button>
              </template>

              <!-- 回退: 后端没给 types 时 (旧缓存/旧数据) 仍然列品牌, 不至于空白 -->
              <template v-else>
                <div v-for="brand in catalogBrandsOf(category)" :key="brand.brand" class="mt-1 text-xs">
                  <el-button
                    text
                    size="small"
                    class="!h-auto !px-0 catalog-node"
                    :class="{ 'is-selected': selectedCatalog?.brand === brand.brand }"
                    :title="t('pub.catalogBrandTip', { name: brand.brand, models: brand.modelCount ?? brand.models.length })"
                    :aria-label="brand.brand"
                    @click="toggleBrand(brand.brand); selectMachine(category.category, brand.brand)"
                  >
                    {{ brand.brand }}
                    <span class="ml-1 text-[10px] text-muted font-normal">{{ brand.modelCount ?? brand.models.length }}</span>
                  </el-button>
                  <div v-if="brand.models.length && expandedBrands.has(brand.brand)" class="ml-2 mt-1 space-y-1">
                    <el-button
                      v-for="model in brand.models.slice(0, 8)"
                      :key="model"
                      text
                      size="small"
                      class="!h-auto !px-0 block text-left text-gray-500 dark:text-[var(--color-text-muted)] catalog-node"
                      :class="{ 'is-selected': selectedCatalog?.model === model }"
                      @click="selectMachine(category.category, brand.brand, model)"
                    >
                      {{ model }}
                    </el-button>
                  </div>
                </div>
                <el-button
                  v-if="category.brands.length > (catalogBrandLimit[category.category] ?? CATALOG_BRAND_PAGE)"
                  text
                  size="small"
                  class="!h-auto !px-0 mt-1 text-xs"
                  @click="showMoreCatalogBrands(category)"
                >
                  {{ t('pub.catalogShowMoreCount', { count: Math.min(CATALOG_BRAND_PAGE, category.brands.length - (catalogBrandLimit[category.category] ?? CATALOG_BRAND_PAGE)) }) }}
                </el-button>
              </template>
            </div>
          </section>
        </template>
      </aside>

      <div class="min-w-0">
    <!-- 标题 + 搜索框 -->
    <div class="border-b border-gray-200 pb-3 mb-4 dark:border-[var(--color-border)]">
      <h1 class="text-xl font-medium mb-3">{{ t('pub.aggTitle') }}</h1>
      <!-- fix(2026-12-07 走查): 390px 下 flex-1 被 3 个按钮挤到宽度 0, 搜索框无法输入。
           改为 flex-wrap + min-w-[12rem]: 窄屏自动换行, 输入框永远保底可输入宽度。 -->
      <div class="flex flex-wrap gap-2 items-center">
        <el-input
          v-model="q"
          data-testid="aggregate-search-input"
          :placeholder="t('pub.keywordPlaceholder')"
          clearable
          size="large"
          class="flex-1 min-w-[12rem]"
          @keyup.enter="page = 1; syncUrl(); doSearch()"
        />
        <el-button type="primary" size="large" @click="page = 1; syncUrl(); doSearch()" :loading="loading">
          {{ t('pub.search') }}
        </el-button>
        <el-button size="large" @click="clearSearch">{{ t('pub.clear') }}</el-button>
        <!-- 🔧 fix(2026-08-23 走查): 恢复批量粘贴入口 — 见 openBatchSearch/batchDialogOpen -->
        <el-button size="large" @click="openBatchSearch">{{ t('pub.batchPaste') }}</el-button>
      </div>
      <div class="flex flex-wrap gap-2 mt-3" :aria-label="t('pub.typeQuickFilter')">
        <el-button
          v-for="type in quickProductTypes"
          :key="type.value"
          size="small"
          :type="advancedForm.type === type.value ? 'primary' : 'default'"
          @click="toggleQuickProductType(type.value)"
        >
          {{ type.label }}
        </el-button>
      </div>
      <!-- W5 (2026-10-01 走查): 原「高级筛选」与 8 字段搜索合并为统一入口「高级搜索与筛选」 — 见用户需求 6/8 -->
      <div class="mt-2">
        <div class="flex items-center justify-between gap-2">
          <el-button type="primary" plain size="small" data-testid="advanced-search-toggle" @click="toggleAdvanced">
            {{ showAdvanced ? t('pub.advCollapse') : t('pub.advExpand') }}
          </el-button>
          <span v-if="showAdvanced" class="text-xs text-muted">{{ t('pub.andHint') }}</span>
        </div>
        <div
          v-if="showAdvanced"
          class="mt-1 p-3 border border-gray-200 rounded dark:border-[var(--color-border)]"
          data-testid="advanced-search-panel"
        >
          <!-- 8 字段统一 4 列网格: 原 OEM Brand 独占整行 + OEM NO.2 三行提示会撑高网格单元导致错位。 -->
          <div class="grid grid-cols-2 lg:grid-cols-4 gap-x-3 gap-y-2">
            <div v-for="field in EIGHT_FIELDS" :key="field.key" class="min-w-0">
              <label class="block text-xs leading-4 mb-1 text-muted" :for="`adv-${field.key}`">
                {{ field.label }}
                <!-- WHY: 提示压进标签行, 不再占用独立行高, 保证同排输入框基线一致。 -->
                <span
                  v-if="field.key === 'oemNo2'"
                  data-testid="oem-no2-unavailable"
                  class="ml-1"
                  :title="t('pub.oem2FilterDisabled')"
                >{{ t('pub.noDataParen') }}</span>
              </label>
              <!-- 🔧 fix(2026-12-07 走查): 8 字段接入智能联想。
                   WHY: 用户反馈"展开高级搜索与筛选，里面的字段均没有智能联想功能"——
                   百万级数据里手打机型品牌/型号/发动机型号几乎不可能命中。
                   后端 /api/public/oem-catalog/typeahead 已按字段返回 distinct 候选 (≥2 字符)。
                   候选来自正式 catalog 数据, 不引入新表; 输入 2 字符才请求, 带 5 分钟内存缓存。 -->
              <el-autocomplete
                v-if="field.key !== 'oemNo2'"
                :id="`adv-${field.key}`"
                v-model="advancedForm[field.key]"
                :fetch-suggestions="suggestionsFor(field.key)"
                :trigger-on-focus="false"
                :debounce="250"
                :placeholder="field.placeholder"
                clearable
                size="small"
                class="!w-full"
                :data-testid="`adv-autocomplete-${field.key}`"
                @select="onPickSuggestion"
              >
                <!-- 2026-12-14: 候选右侧标出它属于哪个字段 —— 客户能确认「这个词会被填进 OEM Brand」
                     以及选中后要查的是什么，不用先点了再猜。 -->
                <template #default="{ item }">
                  <div class="flex items-center justify-between gap-3" data-testid="typeahead-option">
                    <span class="truncate">{{ item.value }}</span>
                    <span class="shrink-0 text-xs text-muted">{{ item.source }}</span>
                  </div>
                </template>
              </el-autocomplete>
              <el-input
                v-else
                :id="`adv-${field.key}`"
                disabled
                placeholder="—"
                size="small"
                class="!w-full"
                data-testid="oem-no2-disabled-input"
              />
            </div>
          </div>

          <!-- 分类 / 机型分类 / 容差: 与字段网格同列宽, 紧凑一行。 -->
          <div class="grid grid-cols-2 lg:grid-cols-4 gap-x-3 gap-y-2 mt-2 pt-2 border-t border-gray-100 dark:border-[var(--color-border-subtle)]">
            <div class="min-w-0">
              <label class="block text-xs leading-4 mb-1 text-muted" for="adv-type">{{ t('pub.category') }}</label>
              <el-select id="adv-type" v-model="advancedForm.type" :placeholder="t('pub.all')" clearable size="small" class="!w-full">
                <el-option v-for="type in quickProductTypes" :key="type.value" :label="type.label" :value="type.value" />
              </el-select>
            </div>
            <div class="min-w-0">
              <label class="block text-xs leading-4 mb-1 text-muted" for="adv-machine-category">{{ t('pub.catalogCategory') }}</label>
              <el-select id="adv-machine-category" v-model="advancedForm.machineCategory" :placeholder="t('pub.all')" clearable size="small" class="!w-full">
                <el-option :label="t('pub.agriculture')" value="agriculture" />
                <el-option :label="t('pub.commercial')" value="commercial" />
                <el-option :label="t('pub.construction')" value="construction" />
                <el-option :label="t('pub.industrial')" value="industrial" />
                <el-option :label="t('pub.other')" value="others" />
              </el-select>
            </div>
            <div class="min-w-0">
              <label class="block text-xs leading-4 mb-1 text-muted" for="adv-tolerance">{{ t('pub.tolerance') }}</label>
              <el-select id="adv-tolerance" v-model="advancedForm.tolerance" size="small" class="!w-full">
                <el-option label="±1mm" :value="1" />
                <el-option label="±5mm" :value="5" />
                <el-option label="±10mm" :value="10" />
              </el-select>
            </div>
          </div>

          <!-- D1-D4/H1-H4 八个尺寸条件独立筛选，共用上方容差。统一 4 列两行, 消除原 6+2 分栏留白。 -->
          <div class="mt-2 pt-2 border-t border-gray-100 dark:border-[var(--color-border-subtle)]">
            <div class="text-xs text-muted mb-1">{{ t('pub.sizeHint') }}</div>
            <div class="grid grid-cols-2 lg:grid-cols-4 gap-x-3 gap-y-2">
              <div v-for="dim in DIMENSIONS" :key="dim.key" class="min-w-0">
                <label class="block text-xs leading-4 mb-1 text-muted" :for="`adv-${dim.key}`">{{ dim.label }}</label>
                <el-input-number
                  :id="`adv-${dim.key}`"
                  v-model="advancedForm[dim.key]"
                  :controls="false"
                  :precision="1"
                  :min="0"
                  placeholder="—"
                  size="small"
                  class="!w-full"
                />
              </div>
            </div>
          </div>
        </div>
      </div>
    </div>

    <el-collapse v-if="hasMachineCatalog" class="mb-4 lg:hidden">
      <el-collapse-item :title="t('pub.catalogTitle')" name="machine-catalog">
        <div class="flex flex-wrap gap-2 mb-2">
          <el-input v-model="catalogKeyword" size="small" clearable :placeholder="t('pub.catalogSearch')" class="flex-1 min-w-[10rem]" />
        </div>
        <!-- 搜索结果 (后端全量) -->
        <div v-if="catalogSearching" class="space-y-2">
          <div v-if="catalogSearchLoading" class="text-xs text-muted">{{ t('pub.searchingEllipsis') }}</div>
          <template v-else-if="catalogSearchResult">
            <div v-if="catalogSearchResult.types.length">
              <div class="text-[11px] text-muted mb-1">{{ t('pub.machineType') }}</div>
              <div class="flex flex-wrap gap-1">
                <el-button
                  v-for="type in catalogSearchResult.types"
                  :key="type.name"
                  size="small"
                  @click="selectMachine(type.category, undefined, undefined, type.name)"
                >
                  {{ type.name }} ({{ type.modelCount }})
                </el-button>
              </div>
            </div>
            <div v-if="catalogSearchResult.brands.length">
              <div class="text-[11px] text-muted mb-1">{{ t('pub.brand') }}</div>
              <div class="flex flex-wrap gap-1">
                <el-button
                  v-for="brand in catalogSearchResult.brands"
                  :key="brand.brand + '|' + brand.category"
                  size="small"
                  @click="selectMachine(brand.category, brand.brand)"
                >
                  {{ brand.brand }} ({{ brand.modelCount }})
                </el-button>
              </div>
            </div>
            <div
              v-if="!catalogSearchResult.types.length && !catalogSearchResult.brands.length"
              class="text-xs text-muted"
            >
              {{ t('pub.catalogNoMatch') }}
            </div>
          </template>
        </div>
        <!-- 浏览: 分类折叠 -> 类型按钮 (移动端不做品牌展开, 避免主线程卡顿) -->
        <div v-else class="grid gap-3 md:grid-cols-2">
          <section v-for="category in catalogCategories" :key="category.category" class="min-w-0">
            <el-button text size="small" class="!px-0 !font-medium" @click="selectMachine(category.category)">
              {{ category.category }}
              <span class="ml-1 text-[10px] text-muted font-normal">{{ category.brandCount ?? category.brands.length }}</span>
            </el-button>
            <template v-if="(category.types?.length ?? 0) > 0">
              <div v-for="type in catalogTypesOf(category)" :key="type.name" class="mt-1">
                <el-button text size="small" class="!h-auto !px-0" @click="selectMachine(category.category, undefined, undefined, type.name)">
                  {{ type.name }}
                  <span class="ml-1 text-[10px] text-muted font-normal">{{ type.modelCount }}</span>
                </el-button>
              </div>
              <el-button
                v-if="(category.types?.length ?? 0) > (catalogTypeLimit[category.category] ?? CATALOG_TYPE_PAGE)"
                text
                size="small"
                class="!h-auto !px-0 mt-1 text-xs"
                @click="showMoreCatalogTypes(category)"
              >
                {{ t('pub.moreTypes') }}
              </el-button>
            </template>
            <template v-else>
              <div v-for="brand in catalogBrandsOf(category)" :key="brand.brand" class="mt-1 text-xs">
                <el-button text size="small" class="!h-auto !px-0" @click="selectMachine(category.category, brand.brand)">
                  {{ brand.brand }}
                </el-button>
              </div>
            </template>
          </section>
        </div>
      </el-collapse-item>
    </el-collapse>

    <!-- 错误提示 -->
    <div v-if="lastError" class="p-3 mb-3 border border-red-300 bg-red-50 text-red-700 text-sm">
      {{ lastError }}
    </div>

    <!-- 批量结果作为高级搜索主体的结果视图，命中卡片与未匹配表格保持同一屏上下分区。 -->
    <section v-if="batchTotal > 0 || batchLoading || batchError" class="mt-3 hairline p-3" data-testid="batch-results-section">
      <div class="flex items-center justify-between mb-1">
        <div>
          <h2 class="text-sm font-medium leading-tight">{{ t('pub.batchTitle') }}</h2>
          <span v-if="batchTotal > 0" class="text-xs leading-tight text-muted">{{ t('pub.batchSummary', { total: batchTotal, hit: batchHits, miss: batchMiss, ms: batchElapsedMs }) }}</span>
        </div>
        <div class="flex items-center gap-2">
          <el-button size="small" data-testid="batch-clear-btn" @click="clearBatch">{{ t('pub.clearBatch') }}</el-button>
          <el-button size="small" @click="openBatchSearch">{{ t('pub.batchRetry') }}</el-button>
        </div>
      </div>

      <div v-if="batchError" class="text-red-600 text-sm mb-2">{{ batchError }}</div>

      <div v-if="batchLoading && batchResults.length === 0" class="py-8 text-center text-gray-500 dark:text-[var(--color-text-muted)]">
        <el-icon class="is-loading text-2xl"><Loading /></el-icon>
        <p class="mt-2">{{ t('pub.querying') }}</p>
      </div>

    </section>

    <!-- 元信息 -->
    <div v-if="total > 0" class="text-sm text-gray-600 mb-3 dark:text-[var(--color-text-muted)]">
      <span>{{ t('pub.resultTotal', { total }) }}</span>
    </div>

    <!-- 加载中 -->
    <div v-if="loading" class="py-12 text-center text-gray-500 dark:text-[var(--color-text-muted)]">
      <el-icon class="is-loading text-2xl"><Loading /></el-icon>
      <p class="mt-2">{{ t('pub.searching') }}</p>
    </div>

    <!-- 批量查询无命中时，命中区不显示空的产品卡片网格；未命中区在下方提供添加入口。 -->
    <div v-else-if="batchTotal > 0 && batchHitCards.length === 0" class="py-12 text-center text-gray-500 dark:text-[var(--color-text-muted)]">
      <p>{{ t('pub.batchNoMatched') }}</p>
      <p class="text-xs mt-1">{{ t('pub.addBelow') }}</p>
    </div>

    <!-- 空结果 -->
    <div v-else-if="batchTotal === 0 && !loading && results.length === 0 && q.trim()" class="py-12 text-center text-gray-500 dark:text-[var(--color-text-muted)]">
      <p>{{ t('pub.noMatch') }}</p>
      <p class="text-xs mt-1">{{ t('pub.tryOther') }}</p>
    </div>

    <!-- 搜索结果列表 (内部按 MR.1 聚合，对外展示 OEM 3) -->
    <div v-if="batchTotal > 0" class="mb-2 flex items-center gap-2" data-testid="batch-hit-section">
      <h2 class="text-sm font-medium">{{ t('pub.matchedCount', { count: batchHitCards.length }) }}</h2>
      <span class="text-xs text-gray-500 dark:text-[var(--color-text-muted)]">{{ t('pub.clickDetail') }}</span>
    </div>
    <div class="grid grid-cols-1 gap-3 md:grid-cols-2 xl:grid-cols-3" :data-testid="batchTotal > 0 ? 'batch-hit-cards' : 'aggregate-result-cards'">
      <div
        v-for="hit in (batchTotal > 0 ? batchHitCards : results)"
        :key="hit.key"
        class="border border-gray-200 rounded p-3 hover:border-gray-400 transition-colors cursor-pointer dark:border-[var(--color-border)] dark:hover:border-[var(--color-border-strong)]"
        role="link"
        tabindex="0"
        :aria-label="t('pub.viewProductDetail', { oem: getPublicOemLabel(hit) })"
        @click="viewDetail(hit)"
        @keyup.enter="viewDetail(hit)"
      >
        <div class="flex items-start gap-3">
          <img
            v-if="hit.primaryImageUrl"
            :src="getPrimaryImageUrl(hit)"
            :alt="t('pub.productMainImage', { oem: getPublicOemLabel(hit) })"
            class="h-20 w-20 shrink-0 border border-gray-100 object-contain bg-white"
            loading="lazy"
            @error="usePlaceholder"
          />
          <!-- 🔧 fix(2026-08-24): 无主图产品显示类型缩写占位块 (替代空白占位图, 100 万产品视觉一致) -->
          <div
            v-else
            class="h-20 w-20 shrink-0 border border-gray-100 bg-gray-50 flex items-center justify-center text-xs font-medium text-gray-400 dark:bg-[var(--color-bg-secondary)] dark:text-[var(--color-text-muted)]"
            :title="t('pub.productNoImage', { oem: getPublicOemLabel(hit) })"
          >
            {{ getTypeAbbrev(hit) }}
          </div>
          <!-- 右侧内容区: 垂直分层 (主信息行 + 操作行), 避免三块混排 -->
          <div class="flex-1 min-w-0 flex flex-col gap-2">
            <!-- 第一行: 物品型号主信息 -->
            <div class="flex items-baseline gap-2 flex-wrap">
              <span class="font-mono text-sm text-gray-900 font-medium dark:text-[var(--color-text)]" data-testid="card-oem">{{ getPublicOemLabel(hit) }}</span>
              <!-- V2 Task 1.3.3: v-html 渲染 _formatted 高亮 (sanitizeFormatted 双保险) -->
              <span
                v-if="getHighlighted(hit, 'product_name_1')"
                class="text-sm text-gray-700 dark:text-[var(--color-text)]"
                data-testid="card-name1"
                v-html="getHighlighted(hit, 'product_name_1')"
              ></span>
              <!-- 12-07: _formatted 只在有关键词命中时才存在。纯筛选搜索 (如只点"液压滤")
                   原先整行不渲染, 卡片上完全没有产品名 —— 补一条无高亮回退。 -->
              <span
                v-else-if="hit.productName1"
                class="text-sm text-gray-700 dark:text-[var(--color-text)]"
                data-testid="card-name1"
              >{{ stripSearchHighlight(hit.productName1) }}</span>
              <span v-if="hit.productName2" class="text-xs text-gray-500 dark:text-[var(--color-text-muted)]" data-testid="card-name2">{{ hit.productName2 }}</span>
              <el-tag size="small" type="info">{{ typeLabel(hit.type) }}</el-tag>
            </div>
            <!-- 2026-12-14: 命中依据 —— 客户搜的品牌/编号必须在这里就能核对。
                 WHY: 原卡片只显示产品名，客户搜 PIUSI 时卡片上没有任何 PIUSI 字样，
                      会判定「这站没收录」而离开，根本不会点进详情页翻下面的替代 OEM 表格。 -->
            <div
              v-if="hitMatches(hit).length"
              class="flex flex-wrap items-center gap-x-2 gap-y-1 text-xs"
              data-testid="hit-match-evidence"
            >
              <span class="text-muted">{{ t('pub.matchedOn') }}</span>
              <span
                v-for="m in hitMatches(hit)"
                :key="`${m.field}:${m.value}`"
                class="inline-flex items-center gap-1 whitespace-nowrap border border-gray-300 rounded px-1.5 py-0.5 dark:border-[var(--color-border-strong)]"
              >
                <span class="text-gray-500 dark:text-[var(--color-text-muted)]">{{ m.label }}</span>
                <span class="font-mono text-gray-900 dark:text-[var(--color-text)]">{{ m.value }}</span>
              </span>
              <span v-if="crossRefCount(hit) > 1" class="text-gray-400 dark:text-[var(--color-text-muted)]">
                {{ t('pub.crossRefTotal', { count: crossRefCount(hit) }) }}
              </span>
            </div>
            <!-- 第二行: 适配机型 (fix 2026-12-07: 后端一直返回 machineList, 卡片却没展示,
                 用户搜到配件看不出这配件适配什么机器, 只能点进详情) -->
            <div
              v-if="machineLabels(hit).length"
              class="text-xs text-gray-600 dark:text-[var(--color-text-muted)] truncate"
              :title="machineLabels(hit, 8).join(' · ')"
              data-testid="hit-machine-summary"
            >
              <span class="text-muted">{{ t('pub.fit') }}</span>
              {{ machineLabels(hit).join(' · ') }}
              <span v-if="machineTotal(hit) > machineLabels(hit).length" class="text-muted">
                +{{ machineTotal(hit) - machineLabels(hit).length }}
              </span>
            </div>
            <!-- 第三行: OEM 2 (可选) -->
            <div v-if="hit.oem2" class="text-xs text-gray-500 dark:text-[var(--color-text-muted)]">OEM 2: {{ hit.oem2 }}</div>
            <!-- 第三行: 操作区 (相关度 + 展开 OEM 按钮), justify-between 分隔 -->
            <div class="flex items-center justify-between gap-2">
              <span v-if="hit.rankingScore != null" class="text-xs text-gray-400 dark:text-[var(--color-text-muted)]">
                {{ t('pub.relevance', { percent: (hit.rankingScore * 100).toFixed(0) }) }}
              </span>
              <span v-else></span>
              <!-- V24-F38: 降级模式 (isLegacyFallback=true) 隐藏 "展开 OEM" 按钮 -->
              <!--   WHY: 旧 API 返回空 oemList, 展开后无内容, 按钮点击无意义 -->
              <el-button
                v-if="!isLegacyFallback"
                text
                size="small"
                @click.stop="toggleExpand(hit.key)"
              >
                {{ expandedKeys.has(hit.key) ? t('pub.collapse') : t('pub.expandOem', { count: hit.oemList.length }) }}
              </el-button>
              <!-- V24-F38: 降级模式显示 "基础模式" 标记, 告知用户无 OEM 嵌套详情 -->
              <el-tag v-if="isLegacyFallback" size="small" type="info">{{ t('pub.basicMode') }}</el-tag>
            </div>
          </div>
        </div>

        <!-- OEM 3 列表 (展开时显示) -->
        <!-- V24-F38: 降级模式 (isLegacyFallback=true) 不渲染 oemList 区域 -->
        <!--   WHY: 旧 API 返回空 oemList, 渲染空表格无意义且误导用户 -->
        <div v-if="!isLegacyFallback && expandedKeys.has(hit.key)" class="mt-3 pt-3 border-t border-gray-100 dark:border-[var(--color-border-subtle)]">
          <div class="text-xs text-gray-500 mb-2 dark:text-[var(--color-text-muted)]">{{ t('pub.crossRef') }}</div>
          <table class="w-full text-xs">
            <thead class="text-gray-500 border-b border-gray-200 dark:text-[var(--color-text-muted)] dark:border-[var(--color-border)]">
              <tr>
                <th class="text-left py-1 px-2 font-normal">OEM Brand</th>
                <th class="text-left py-1 px-2 font-normal">OEM 3</th>
                <th class="text-left py-1 px-2 font-normal">OEM 2</th>
                <th class="text-left py-1 px-2 font-normal">{{ t('pub.machineType') }}</th>
              </tr>
            </thead>
            <tbody>
              <tr
                v-for="(oem, idx) in hit.oemList"
                :key="`${oem.oemBrand}-${oem.oemNo3}-${idx}`"
                class="border-b border-gray-100 hover:bg-gray-50 dark:border-[var(--color-border-subtle)] dark:hover:bg-[var(--color-bg-hover)]"
              >
                <td class="py-1 px-2">{{ oem.oemBrand || '-' }}</td>
                <td class="py-1 px-2 font-mono">{{ oem.oemNo3 || '-' }}</td>
                <td class="py-1 px-2 font-mono">{{ oem.oem2 || '-' }}</td>
                <td class="py-1 px-2">{{ oem.machineType || '-' }}</td>
              </tr>
            </tbody>
          </table>

          <!-- 机型列表 (展开时显示) -->
          <div v-if="hit.machineList.length > 0" class="mt-3">
            <div class="text-xs text-gray-500 mb-2 dark:text-[var(--color-text-muted)]">{{ t('pub.fitMachinesCount', { count: hit.machineList.length }) }}</div>
            <div class="flex flex-wrap gap-1">
              <el-tag
                v-for="(m, idx) in hit.machineList.slice(0, 20)"
                :key="`${m.machineBrand}-${m.machineModel}-${idx}`"
                size="small"
                type="info"
              >
                {{ [m.machineBrand, m.machineModel].filter(Boolean).join(' ') }}
              </el-tag>
              <span v-if="hit.machineList.length > 20" class="text-xs text-gray-400 self-center dark:text-[var(--color-text-muted)]">
                {{ t('pub.moreCount', { count: hit.machineList.length - 20 }) }}
              </span>
            </div>
          </div>
        </div>
      </div>
    </div>

    <!-- 批量未匹配区紧跟命中卡片，清晰保持“上命中、下未命中”的结果顺序。 -->
    <div v-if="batchTotal > 0" class="mt-4 mb-3" data-testid="batch-miss-section">
      <div class="text-sm font-medium mb-2 flex items-center gap-2">
        <span>{{ t('pub.unmatchedCount', { count: batchMissRows.length }) }}</span>
        <span v-if="batchMissRows.length > 0" class="text-xs text-gray-500 dark:text-[var(--color-text-muted)]">
          {{ t('pub.noMatchHover') }}
        </span>
      </div>
      <el-table v-if="batchMissRows.length > 0" :data="batchMissRows" size="small" border :row-class-name="() => 'batch-miss-row'" v-loading="batchLoading" max-height="calc(100vh - 420px)">
        <el-table-column type="index" label="#" width="50" />
        <el-table-column prop="oem" :label="t('pub.oemNo')" min-width="220" show-overflow-tooltip />
        <el-table-column :label="t('pub.status')" width="110"><template #default><span class="text-red-500 font-semibold">{{ t('pub.noMatchMark') }}</span></template></el-table-column>
        <el-table-column :label="t('pub.action')" width="140">
          <template #default="{ row }"><el-button class="quick-add-btn" type="primary" size="small" data-testid="quick-add-btn" @click.stop="openQuickAdd(row)">{{ t('pub.quickAdd') }}</el-button></template>
        </el-table-column>
      </el-table>
      <div v-else class="text-xs text-gray-500 py-2 dark:text-[var(--color-text-muted)]">{{ t('pub.allHit') }}</div>
    </div>

    <!-- fix(2026-12-07 走查): 分页器 + 加载更多曾经并存, 两套状态互相打架
         (分页切页会重置数组, 加载更多又追加到同一数组 → 用户看到"已显示 6 / 870"和"145 页"两种口径)。
         现在只保留连续追加: 滚到底自动加载, 按钮作为兜底入口。 -->
    <div v-if="batchTotal === 0 && hasMore" class="mt-3 flex justify-center">
      <el-button :loading="loading" data-testid="load-more" @click="loadMore">
        {{ t('pub.loadMoreShown', { shown: results.length, total }) }}
      </el-button>
    </div>
    <div v-else-if="batchTotal === 0 && results.length > 0" class="mt-3 text-center text-xs text-muted">
      {{ t('pub.allShown', { total: results.length }) }}
    </div>
      </div>
    </div>
  </div>

  <!-- 批量输入弹窗只负责录入和发起查询 -->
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
      <span v-if="batchTotal > 0" class="text-xs text-muted">
        {{ t('pub.batchSummaryComma', { total: batchTotal, hit: batchHits, miss: batchMiss, ms: batchElapsedMs }) }}
      </span>
    </div>

  </el-dialog>

  <!-- W7: 未匹配 OEM 使用后台完整七分区产品表单，保存后回到批量结果 -->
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

<script lang="ts">
import { Loading } from '@element-plus/icons-vue'
export default { components: { Loading } }
</script>

<style scoped>
/* 🔧 fix(2026-12-09 移动端审计): 触控目标下限 — WCAG 2.5.8 AA 要求 24x24 CSS px。
   本页机型目录树用 el-button size=small + text + !h-auto, 实际高度仅 22px,
   平板上手指点击命中率明显偏低 (实测 Tractor/Combine harvester 等全部 22px)。
   统一兜底最小高度, 不覆盖 h-auto 的换行行为 (长机型名仍可换行撑高)。 */
:deep(.el-button--small.is-text) {
  min-height: 24px;
}

/* 🔧 fix(2026-08-23 走查): 目录选中态 — 暗色底 + 主题色文字, 用户明确看到当前选中项 */
.catalog-node.is-selected {
  background-color: var(--el-color-primary-light-9);
  color: var(--el-color-primary);
  font-weight: 600;
  border-radius: 4px;
}
html.dark .catalog-node.is-selected {
  background-color: rgba(64, 158, 255, 0.15);
  color: var(--el-color-primary-light-3);
}
/* W7 (2026-10-01 走查): 未匹配行 — 默认隐藏「+ 快捷添加」按钮, 悬停/键盘聚焦时显示 (用户需求 5)
   若 :deep 选择器未命中 (例如表格被 teleport 到 body), 按钮保持常显, 属可接受的降级。 */
:deep(.batch-miss-row) .quick-add-btn {
  opacity: 0;
  transition: opacity 0.15s ease;
}
:deep(.batch-miss-row:hover) .quick-add-btn,
:deep(.batch-miss-row:focus-within) .quick-add-btn {
  opacity: 1;
}
</style>
