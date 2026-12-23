<script setup lang="ts">
/* eslint-disable vue/no-v-html -- 高亮内容由本文件 highlight() 先完整转义后仅插入固定 mark 标签 */
import { useI18n } from 'vue-i18n'
const { t } = useI18n()
// P3.4 (Task 11.5): 公开搜索页多字段搜索
//   URL 可含旧 oemNo2 参数，但正式数据未提供该字段，因此忽略它
//   当前正式目录支持 7 个搜索字段
//   - 搜索字段全部 optional, 全部空 → 展示最新产品
//   - 多字段 = AND 关系 (收窄范围)
//   - 全部走 P0.1 ILIKE ESCAPE (后端负责转义)
//   - URL 同步: 改字段 → 自动更新 URL, 浏览器后退/前进 → 还原字段
//   - SEO: <title> + meta description 反映当前搜索条件
//   - 设计: Musk 风格极简专业 (纯黑白, 1px 细线, 无阴影, 8px 网格)
import { ref, computed, onMounted, watch, onUnmounted, reactive } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { publicSearchApi } from '@/api'
import type { PublicSearchHit, PublicEightResponse } from '@/api/types'
import { buildProductUrl } from '@/utils/build-product-url'
// V24-F33 (spec F5-4/Task 4.5.22.4): 401 重定向时跳过 URL 同步, 避免 sync loop
//   WHY: 401 时 router.replace 触发 watch route.query, 若继续执行 syncUrlFromForm + doSearch
//        会再次发请求 → 再次 401 → 循环
import { isHttpRedirecting } from '@/utils/http'

const route = useRoute()
const router = useRouter()

// ===== 搜索字段状态 (与 URL query 双向同步) =====
interface SearchForm {
  oemBrand: string
  oemNo3: string
  machineBrand: string
  machineModel: string
  modelName: string
  engineBrand: string
  engineType: string
}

function emptyForm(): SearchForm {
  return {
    oemBrand: '',
    oemNo3: '',
    machineBrand: '',
    machineModel: '',
    modelName: '',
    engineBrand: '',
    engineType: ''
  }
}

const form = reactive<SearchForm>(emptyForm())
const page = ref(1)
const pageSize = ref(20)

// 字段定义 — 集中维护 label / placeholder / key / typeaheadField, 模板循环用
//   typeaheadField: 后端 /api/public/oem-catalog/typeahead?field= 的 field 名 (kebab-case)
//     ⚠️ 端点订正(2026-12-23): 实际调 publicSearchApi.typeahead → /oem-catalog/typeahead (查 catalog 明细,
//        与搜索同源同可见性); 旧 /api/public/typeahead/{field} 走 typeahead_dict + 基数守卫, 仅 perf 门禁/兼容保留。
// placeholder 走 i18n: 用 computed 保证语言切换后即时更新 (模块级常量会冻结)
const fields = computed(() => [
  { key: 'oemBrand',     label: 'OEM Brand',      placeholder: 'e.g. MANN, Bosch, CAT',  typeaheadField: 'oem-brand' },
  { key: 'oemNo3',       label: 'OEM 3 NO.',      placeholder: t('pub.phOemNo3'),        typeaheadField: 'oem-no3' },
  { key: 'machineBrand', label: 'Machine Brand',  placeholder: 'e.g. Caterpillar, JCB',  typeaheadField: 'machine-brand' },
  { key: 'machineModel', label: 'Machine Model',  placeholder: t('pub.phMachineModel'),  typeaheadField: 'machine-model' },
  { key: 'modelName',    label: 'Model Name',     placeholder: t('pub.phModelName'),     typeaheadField: 'model-name' },
  { key: 'engineBrand',  label: 'Engine Brand',   placeholder: t('pub.phEngineBrand'),   typeaheadField: 'engine-brand' },
  { key: 'engineType',   label: 'Engine Type',    placeholder: t('pub.phEngineType'),    typeaheadField: 'engine-type' }
] as const)

// ===== typeahead 候选项 (快速输入优化: 取消 300ms debounce, 改为立即查) =====
//   WHY: 用户体验优先 — 输入即下拉, 不再等 300ms
//   同时保留 AbortController: 快速输入时取消前序请求, 只保留最后一次 (避免响应错乱)
const typeaheadControllers: Record<string, AbortController | null> = {}

async function fetchSuggestions(fieldKey: string, typeaheadField: string, query: string, cb: (items: { value: string }[]) => void) {
  // 输入 < 2 字符不查 (与后端一致, 避免全表扫描)
  if (!query || query.trim().length < 2) {
    cb([])
    return
  }
  // 取消上一次同字段的请求 (快速输入时只保留最后一次)
  const prev = typeaheadControllers[fieldKey]
  if (prev) prev.abort()
  const ctrl = new AbortController()
  typeaheadControllers[fieldKey] = ctrl
  try {
    const resp = await publicSearchApi.typeahead(typeaheadField, query.trim(), 20, ctrl.signal)
    // 🔧 fix(2026-08-23 走查): el-autocomplete 默认 value-key="value", 期望对象数组 [{value: 'xxx'}]
    //   之前直接传字符串数组 → 下拉不渲染 (Element Plus 静默忽略非预期格式)
    cb((resp.items || []).map((s) => ({ value: s })))
  } catch {
    cb([])
  } finally {
    if (typeaheadControllers[fieldKey] === ctrl) typeaheadControllers[fieldKey] = null
  }
}

// ===== 融合搜索 (2026-08-23 走查): 不区分字段, 随便输入自动查 =====
const fuzzy = ref('')

// ===== 关键词高亮工具 =====
//   escape HTML 后把匹配子串包 <mark> (黄色底), 返回 v-html 字符串
function highlight(text: string | null | undefined, keyword: string): string {
  if (!text) return ''
  const escaped = String(text).replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c] as string))
  const kw = keyword?.trim()
  if (!kw) return escaped
  // 大小写不敏感: 用 lower 定位, 从原文按偏移切
  const lower = escaped.toLowerCase()
  const kl = kw.toLowerCase()
  if (!lower.includes(kl)) return escaped
  let out = ''
  let i = 0
  let idx = 0
  while ((idx = lower.indexOf(kl, i)) !== -1) {
    out += escaped.slice(i, idx) + `<mark class="bg-yellow-200 dark:bg-yellow-700/40 px-0.5 rounded">` + escaped.slice(idx, idx + kl.length) + '</mark>'
    i = idx + kl.length
  }
  out += escaped.slice(i)
  return out
}
// 融合搜索词优先级: fuzzy 框 > 任一字段非空 (高亮用户输入)
// 高亮词: 优先 fuzzy 框; 否则任一字段的表单值
const highlightKeyword = computed(() => {
  if (fuzzy.value.trim()) return fuzzy.value.trim()
  const filled = fields.value.find(f => form[f.key])
  return filled ? String(form[filled.key] ?? '') : ''
})

// ===== 搜索结果状态 =====
const loading = ref(false)
const results = ref<PublicSearchHit[]>([])
const total = ref(0)
const totalPages = ref(0)
const elapsedMs = ref(0)
const countMode = ref<string>('exact')
const lastError = ref('')

// P-Demo: 页面进入时展示的"最新产品"明细表 (未输入搜索条件时显示)
const featuredItems = ref<PublicSearchHit[]>([])
const featuredLoading = ref(false)

// V3(2026-08-25): 对比状态提升到全局共享 store (useCompareStore) —
//   任何页面 (聚合搜索/详情页) 的加入/移除/清空/查看 共用同一状态 + sessionStorage 持久化,
//   全局浮动栏 CompareFloatingBar 消费同一状态显示 N/6.
import { useCompareStore, MAX_COMPARE } from '@/composables/useCompareStore'
const store = useCompareStore()

// 可用字段是否全部空 — 不包含融合搜索框
const allEmpty = computed(() =>
  !form.oemBrand && !form.oemNo3
  && !form.machineBrand && !form.machineModel
  && !form.modelName && !form.engineBrand && !form.engineType
)

// 🔧 fix(2026-10-01 走查): 是否具备任一搜索条件 — 必须把融合搜索框 fuzzy 计入
//   WHY: 原 doSearch 守卫只看 allEmpty, 用户在融合框输入时字段为空
//        → 被误判为"空表单"并弹出对比上限提示(warn_040)后 return, 搜索根本不执行。
//   注意: 不能用 allEmpty 替代本判断去禁用按钮/重置结果, 否则会再次漏掉融合框输入。
const hasCondition = computed(() => !allEmpty.value || !!fuzzy.value.trim())

// 当前填了几个字段 — 显示在结果区顶部
const filledCount = computed(() =>
  fields.value.reduce((acc, f) => acc + (form[f.key] ? 1 : 0), 0)
)

// ===== URL 双向同步 =====
//   WHY: 分享链接 (R8 规格 "/search?oemBrand=CAT" 可直接发给客户), 浏览器后退能回到上次的搜索
//   策略: form → router.replace 同步 (不污染 history); route.query → form 还原 (用户分享/后退)
function syncFormFromUrl() {
  const q = route.query
  form.oemBrand = String(q.oemBrand ?? '')
  form.oemNo3 = String(q.oemNo3 ?? '')
  form.machineBrand = String(q.machineBrand ?? '')
  form.machineModel = String(q.machineModel ?? '')
  form.modelName = String(q.modelName ?? '')
  form.engineBrand = String(q.engineBrand ?? '')
  form.engineType = String(q.engineType ?? '')
  page.value = Math.max(1, Number(q.page ?? 1) || 1)
  pageSize.value = Math.max(1, Math.min(100, Number(q.pageSize ?? 20) || 20))
}

function syncUrlFromForm() {
  const q: Record<string, string> = {}
  for (const f of fields.value) {
    if (form[f.key]) q[f.key] = form[f.key]
  }
  if (page.value > 1) q.page = String(page.value)
  if (pageSize.value !== 20) q.pageSize = String(pageSize.value)
  // 用 replace 不入栈, 避免每个按键都新增 history entry
  router.replace({ path: '/public/search', query: q })
}

// 监听 form 变化 → 同步到 URL (用 nextTick 避免重入)
let syncing = false
watch(form, () => {
  if (syncing) return
  syncUrlFromForm()
}, { deep: true })

watch(page, () => {
  if (syncing) return
  syncUrlFromForm()
})

watch(pageSize, () => {
  if (syncing) return
  syncUrlFromForm()
  // 🔧 fix(审查): 已在第 1 页时切换每页条数, el-pagination 重置 current-page 为 1 但值不变,
  //   watch(page) 不触发 → 列表不刷新; 显式刷新
  if (page.value === 1 && hasCondition.value) doSearch()
})

// 🔧 fix(2026-08-23 走查): 融合搜索框 watch — 用户输入 AIR/G1312 等需自动搜索
//   el-autocomplete 只有 @select 和 @keyup.enter, 用户只敲字符不回车时不会触发 doSearch
//   → 用户误以为搜索失败。改为 v-model 绑定 + 500ms 防抖 watch (与 form watch 同源体验)
let fuzzyDebounceTimer: number | null = null
watch(fuzzy, (nv, ov) => {
  if (syncing) return
  if (nv === ov) return
  if (fuzzyDebounceTimer) window.clearTimeout(fuzzyDebounceTimer)
  // 🔧 fix(2026-10-01 走查): 清空融合框 (或点「清空」按钮) 后条件为空时, 自动触发路径不得发起搜索 —
  //   否则误弹「请在融合搜索框或字段中输入至少一项」(用户主动清空却收到警示)。
  //   与上方 watch(form) 的空态处理保持一致: 静默重置结果。
  if (!hasCondition.value) {
    results.value = []
    total.value = 0
    totalPages.value = 0
    return
  }
  fuzzyDebounceTimer = window.setTimeout(() => {
    doSearch()
  }, 500)
})

// 监听 route 变化 (浏览器后退/前进/分享链接打开) → 还原 form
watch(() => route.query, () => {
  if (syncing) return
  // V24-F33 (spec F5-4): 401 重定向过程中跳过 URL 同步, 避免 sync loop
  //   WHY: router.replace('/login?return=...') 触发此 watch, 若执行 doSearch 会再次 401 → 循环
  if (isHttpRedirecting()) return
  syncing = true
  syncFormFromUrl()
  syncing = false
  if (route.query.oemNo2 !== undefined) syncUrlFromForm()
  // 🔧 fix(审查): 移除此处立即 doSearch — 输入时 watch(form) 同步 URL 会触发本 watch,
  //   与下方 500ms debounce watch(form) 叠加, 造成每按键 2 次请求 (1 次立即 + 1 次防抖)
  //   表单还原后的搜索由 debounce watch 自动承担, 初始分享链接搜索由 onMounted 处理
})

// ===== 搜索执行 =====
// 取消前序未完成请求, 防止旧响应后到覆盖新结果 (快速输入竞态)
let searchAbort: AbortController | null = null
async function doSearch() {
  if (!hasCondition.value) {
    ElMessage.warning(t('common.feedback.warn_empty_form'))
    return
  }
  searchAbort?.abort()
  const ctrl = new AbortController()
  searchAbort = ctrl
  loading.value = true
  lastError.value = ''
  try {
    const resp: PublicEightResponse = await publicSearchApi.eightField({
      oemBrand: form.oemBrand || undefined,
      oemNo3: form.oemNo3 || undefined,
      machineBrand: form.machineBrand || undefined,
      machineModel: form.machineModel || undefined,
      modelName: form.modelName || undefined,
      engineBrand: form.engineBrand || undefined,
      engineType: form.engineType || undefined,
      // 🔧 fix(2026-08-23 走查): 融合搜索 — 不区分字段
      fuzzy: fuzzy.value.trim() || undefined,
      page: page.value,
      pageSize: pageSize.value
    }, { signal: ctrl.signal })
    results.value = resp.items
    total.value = resp.total
    totalPages.value = resp.totalPages
    elapsedMs.value = resp.elapsedMs
    countMode.value = resp.countMode
    applySeo()
  } catch (e: any) {
    // 被新请求取消 (AbortError): 静默, 不覆盖 loading/结果
    if (e?.name === 'CanceledError' || e?.code === 'ERR_CANCELED') return
    lastError.value = e?.problem?.detail || e?.response?.data?.detail || e?.response?.data?.error || e?.message || t('pub.searchFailed')
    results.value = []
    total.value = 0
    totalPages.value = 0
  } finally {
    // 仅当前请求负责关闭 loading (被取消的旧请求不干扰新请求状态)
    if (searchAbort === ctrl) {
      loading.value = false
      searchAbort = null
    }
  }
}

// 任意字段输入 → 自动搜索 (debounce 500ms, 与 Day 9 SearchView 体验一致)
let debounceTimer: number | null = null
watch(form, () => {
  if (!hasCondition.value) {
    // 全部清空 (含融合框) → 重置结果
    results.value = []
    total.value = 0
    return
  }
  if (debounceTimer) window.clearTimeout(debounceTimer)
  debounceTimer = window.setTimeout(() => {
    page.value = 1  // 改条件回到第 1 页
    doSearch()
  }, 500)
}, { deep: true })

// 翻页
watch(page, () => {
  if (!hasCondition.value) return
  doSearch()
})

function clearAll() {
  for (const f of fields.value) form[f.key] = ''
  fuzzy.value = ''
  results.value = []
  total.value = 0
  page.value = 1
  // 🔧 fix(2026-10-01 走查): 原用 success_016（文案是「已在对比列表中, 跳转查看」）—— 与「清空」语义无关，
  //   用户点清空却收到对比列表提示。改用专用文案 success_020「已清空搜索条件」。
  ElMessage.success(t('common.feedback.success_020'))
}

// ===== 详情页跳转 =====
function viewDetail(row: PublicSearchHit) {
  // V2 Task 4.4: 改用 SEO URL (PublicSearchHit 仅含 oemNoDisplay/oem2/productName1, 降级走 /product/{oem} 301)
  // 🔧 fix(2026-08-23 走查): window.location.href 整页刷新 → router.push 无刷新跳转 (同 AggregateSearchView)
  const oem = row.oemNoDisplay || row.oem2
  if (oem) {
    const url = buildProductUrl({
      oemNoDisplay: oem,
      productName1: row.productName1
    })
    router.push(url)
  }
}

// P-Demo: 拉取最新 20 条产品 (页面进入时调用, 用于"明细表"展示)
async function loadFeatured() {
  featuredLoading.value = true
  try {
    const resp = await publicSearchApi.featured(20)
    featuredItems.value = resp.items || []
  } catch {
    // 静默失败 — featured 失败不影响搜索功能
    featuredItems.value = []
  } finally {
    featuredLoading.value = false
  }
}

// 🔧 fix(审查): 对比功能内嵌 — 移除独立 /compare 页 (用户反馈与高级搜索重复), 勾选后在页内抽屉展示对比
//   V3(2026-08-25): 状态已提升到全局 store (useCompareStore), 本地函数委托 store 方法
function addToCompare(row: PublicSearchHit, event?: Event) {
  if (event) event.stopPropagation()  // 阻止冒泡到 row-click (查看详情)
  store.add(row.id)
}

function addCatalogToCompare(row: PublicSearchHit, event?: Event) {
  if (event) event.stopPropagation()
  store.addCatalog(row.oemNoDisplay)
}

// 对比抽屉 (全局浮动栏 CompareFloatingBar 持有; 本页只触发开关)
// ===== SEO meta =====
let ogTags: HTMLMetaElement[] = []
function applySeo() {
  const filled = fields.value.filter(f => form[f.key]).map(f => `${f.label}=${form[f.key]}`).join(', ')
  const title = filled
    ? t('pub.seoTitleWithKeyword', { keyword: filled.slice(0, 60) })
    : t('pub.seoTitleDefault')
  document.title = title
  ensureMeta('description', filled
    ? t('pub.seoDescWithTotal', { total: total.value, ms: elapsedMs.value, filled })
    : t('pub.seoDescDefault'))
}
function ensureMeta(name: string, content: string) {
  let el = document.head.querySelector<HTMLMetaElement>(`meta[name="${name}"]`)
  if (!el) {
    el = document.createElement('meta')
    el.setAttribute('name', name)
    document.head.appendChild(el)
    ogTags.push(el)
  }
  el.setAttribute('content', content)
}
onUnmounted(() => {
  for (const el of ogTags) el.remove()
  ogTags = []
  document.title = 'SakuraFilter'
})

onMounted(() => {
  syncFormFromUrl()
  // 🔧 fix(2026-08-23 走查): 无 URL 参数时也恢复 sessionStorage 残留对比 — 否则
  //   用户上次选满 6 个后手动进本页 (无 ?compare=), compareIds 为空, 不知道已有
  //   6 个残留, 加新时触发 warn_040 以为系统 bug。摘要条也依赖 compareIds 显示。
  const cmp = route.query.compare
  if (typeof cmp === 'string' && cmp) {
    const ids = cmp.split(',').map(Number).filter((n) => Number.isInteger(n) && n > 0)
    if (ids.length > 0) {
      // V3(2026-08-25): 只填入 store.ids (摘要条/浮动栏显示), 不开抽屉 — 用户主动点查看才展开.
      //   store 内部已持久化 + 预拉产品详情
      store.adoptFromUrl(ids)
    }
  } else {
    // 无 URL 参数: store 构造时已从 sessionStorage 恢复 (摘要条/浮动栏显示; 不自动开抽屉)
  }
  // 无 URL 参数时, 全局 store 在模块加载时已从 sessionStorage 恢复对比集合
  // 进入页面拉一次 featured 明细表 (即使有搜索条件也拉, 用户清空后可看)
  loadFeatured()
  if (filledCount.value > 0) doSearch()
})

// P1-4 修复: 组件卸载时清理 debounceTimer, 防止内存泄漏 (规则 5.2 副作用清理)
//   WHY: watch 内 setTimeout 若未清理, 组件卸载后仍会触发 doSearch, 访问已销毁的响应式状态
//   同时清理 typeahead 未完成请求的 AbortController (debounce 已移除, 无 timer)
onUnmounted(() => {
  if (debounceTimer) {
    window.clearTimeout(debounceTimer)
    debounceTimer = null
  }
  searchAbort?.abort()
  searchAbort = null
  for (const key in typeaheadControllers) {
    typeaheadControllers[key]?.abort()
    typeaheadControllers[key] = null
  }
})
</script>

<template>
  <div class="p-3 max-w-screen-2xl mx-auto">
    <!-- 标题 + 清空按钮 -->
    <div class="flex items-center justify-between mb-3">
      <div>
        <h1 class="text-lg font-medium">{{ t('pub.productSearchTitle') }}</h1>
        <p class="text-xs text-muted mt-1">
          {{ t('pub.specHint') }}
        </p>
      </div>
      <el-button @click="clearAll" size="small" :disabled="!hasCondition">{{ t('pub.clear') }}</el-button>
    </div>

    <!-- 融合搜索框 — 不区分字段, 随便输入自动查 (全部字段 OR) -->
    <div class="hairline p-3 mb-3">
      <label class="block text-xs text-muted mb-1">{{ t('pub.fused') }}</label>
      <el-autocomplete
        v-model="fuzzy"
        :placeholder="t('pub.autoHint')"
        :fetch-suggestions="(q: any, cb: any) => fetchSuggestions('fuzzy', 'oem-brand', String(q ?? ''), cb as any)"
        :trigger-on-focus="true"
        clearable
        size="large"
        class="w-full"
        data-testid="public-search-fuzzy"
        @select="() => doSearch()"
        @keyup.enter="doSearch"
      />
      <div class="mt-2 text-xs text-muted flex items-center gap-3">
        <span>{{ t('pub.fusedHint') }}</span>
      </div>
    </div>

    <!-- 🔧 fix(2026-08-23 走查): 对比状态摘要条 — 选满 6 个后用户能看到/清空/跳转对比页 -->
    <div
      v-if="store.state.ids.length > 0"
      class="hairline p-3 mb-3 flex items-center gap-3 border-amber-200 dark:border-amber-700 bg-amber-50 dark:bg-amber-900/20"
      data-testid="compare-summary-bar"
    >
      <span class="text-amber-600 text-lg leading-none">⚠</span>
      <span class="text-sm">
        {{ t('pub.alreadyCompare') }} <b>{{ store.state.ids.length }} / {{ MAX_COMPARE }}</b> {{ t('pub.productsUnit') }}
      </span>
      <span class="text-xs text-muted hidden sm:inline">{{ t('pub.limitHint') }}</span>
      <div class="ml-auto flex items-center gap-2">
        <el-button size="small" @click="store.openCompare">{{ t('pub.viewCompare') }}</el-button>
        <el-button size="small" type="danger" plain @click="store.clear">{{ t('pub.clearCompare') }}</el-button>
      </div>
    </div>

    <!-- 搜索字段网格布局 (响应式) -->
    <div class="hairline p-3 mb-3">
      <div class="grid grid-cols-1 sm:grid-cols-2 md:grid-cols-4 gap-3">
        <div v-for="f in fields" :key="f.key">
          <label class="block text-xs text-muted mb-1">{{ f.label }}</label>
          <el-autocomplete
            v-model="form[f.key]"
            :placeholder="t('pub.assocHint', { placeholder: f.placeholder })"
            :fetch-suggestions="(q: any, cb: any) => fetchSuggestions(f.key, f.typeaheadField, String(q ?? ''), cb as any)"
            :trigger-on-focus="true"
            clearable
            size="default"
            class="w-full"
            :data-testid="`public-search-${f.key}`"
            @select="() => doSearch()"
            @keyup.enter="doSearch"
          />
        </div>
      </div>
      <div class="mt-2 text-xs text-muted flex items-center gap-3">
        <span>{{ t('pub.filledFields', { filled: filledCount }) }}</span>
        <span v-if="filledCount > 0" class="text-blue-600">{{ t('pub.debounce') }}</span>
        <span v-else>{{ t('pub.startHint') }}</span>
      </div>
      <p class="mt-2 text-xs text-muted">{{ t('pub.oem2Unavailable') }}</p>
    </div>

    <!-- 错误提示 -->
    <div v-if="lastError" class="text-red-600 text-sm mb-2">{{ lastError }}</div>

    <!-- 无任何条件 (含融合框为空) → 显示最新产品明细表 (用户可点行查看/点按钮加入对比) -->
    <div v-if="!hasCondition">
      <div class="flex items-center justify-between mb-2">
        <div class="text-xs text-muted">
          <el-icon class="mr-1 align-middle"><InfoFilled /></el-icon>
          {{ t('pub.minChars') }}
        </div>
        <div class="flex items-center gap-2">
          <span v-if="store.state.ids.length > 0" class="text-xs text-blue-600">
            {{ t('pub.selectedCompare', { selected: store.state.ids.length, max: MAX_COMPARE }) }}
          </span>
          <el-button
            v-if="store.state.ids.length > 0"
            @click="store.openCompare"
            type="primary"
            size="small"
            plain
          >{{ t('pub.viewCompare') }}</el-button>
        </div>
      </div>
      <el-table
        v-loading="featuredLoading"
        :data="featuredItems"
        stripe
        size="small"
        :row-style="{ cursor: 'pointer' }"
        @row-click="viewDetail"
        max-height="calc(100vh - 320px)"
      >
        <el-table-column prop="id" label="ID" width="70" />
        <el-table-column label="OEM" min-width="180" show-overflow-tooltip>
          <template #default="{ row }">
            <!-- 🔧 fix(2026-08-23 走查): 关键词高亮 -->
            <span class="text-blue-600" v-html="highlight(row.oemNoDisplay || row.oem2, highlightKeyword)"></span>
          </template>
        </el-table-column>
        <el-table-column label="OEM 2" min-width="160" show-overflow-tooltip>
          <template #default="{ row }">
            <span v-html="highlight(row.oem2, highlightKeyword) || '—'"></span>
          </template>
        </el-table-column>
        <!-- 🔧 fix(2026-08-23 走查): 新增 3 列 — 用户能确认结果是否目标 (字段偏少) -->
        <el-table-column label="OEM Brand" min-width="130" show-overflow-tooltip>
          <template #default="{ row }">
            <span v-html="highlight(row.oemBrand, highlightKeyword) || '—'"></span>
          </template>
        </el-table-column>
        <el-table-column label="Machine Brand" min-width="140" show-overflow-tooltip>
          <template #default="{ row }">
            <span v-html="highlight(row.machineBrand, highlightKeyword) || '—'"></span>
          </template>
        </el-table-column>
        <el-table-column label="Engine Brand" min-width="130" show-overflow-tooltip>
          <template #default="{ row }">
            <span v-html="highlight(row.engineBrand, highlightKeyword) || '—'"></span>
          </template>
        </el-table-column>
        <el-table-column label="Product Name 1" min-width="200" show-overflow-tooltip>
          <template #default="{ row }">
            <span v-html="highlight(row.productName1, highlightKeyword) || '—'"></span>
          </template>
        </el-table-column>
        <el-table-column prop="type" label="Type" width="100" />
        <el-table-column label="D1 (mm)" width="100" align="right">
          <template #default="{ row }">{{ row.d1Mm || '—' }}</template>
        </el-table-column>
        <el-table-column label="H1 (mm)" width="100" align="right">
          <template #default="{ row }">{{ row.h1Mm || '—' }}</template>
        </el-table-column>
        <el-table-column :label="t('pub.action')" width="110" fixed="right">
          <template #default="{ row }">
            <el-button
              @click="(e: any) => addToCompare(row, e)"
              :disabled="store.state.ids.includes(row.id)"
              size="small"
              plain
              type="primary"
            >{{ store.state.ids.includes(row.id) ? t('pub.added') : t('pub.addCompare') }}</el-button>
          </template>
        </el-table-column>
      </el-table>
    </div>

    <!-- 结果区 -->
    <div v-else>
      <!-- 结果头: 数量 + 耗时 + countMode + 翻页 -->
      <div class="hairline-b px-2 py-1 bg-[var(--color-bg-hover)] text-xs text-muted flex items-center justify-between">
        <div class="flex items-center gap-3">
          <span>
            {{ t('pub.totalPrefix') }} <strong class="text-[var(--color-text)]">{{ total.toLocaleString() }}</strong> {{ t('pub.resultsUnit') }}
            <span v-if="countMode === 'estimated'" class="text-orange-500 ml-1">{{ t('pub.estimated') }}</span>
          </span>
          <span>{{ t('pub.elapsedMs', { ms: elapsedMs }) }}</span>
          <span>{{ t('pub.showingRange', { from: (page - 1) * pageSize + 1, to: Math.min(page * pageSize, total) }) }}</span>
        </div>
        <div class="flex items-center gap-2">
          <span v-if="store.catalogState.oemNo1.length > 0" class="text-blue-600">
            {{ t('pub.selectedCompare', { selected: store.catalogState.oemNo1.length, max: MAX_COMPARE }) }}
          </span>
          <el-button
            v-if="store.catalogState.oemNo1.length > 0"
            @click="store.openCatalogCompare"
            size="small"
            plain
            type="primary"
          >{{ t('pub.viewCompare') }}</el-button>
          <el-pagination
            v-model:current-page="page"
            v-model:page-size="pageSize"
            :total="total"
            :page-sizes="[10, 20, 50, 100]"
            layout="sizes, prev, pager, next"
            small
            background
          />
        </div>
      </div>

      <!-- 结果表格 — 8 个搜索字段全作列, 命中字段高亮 (用户可确认自己搜的是哪个字段) -->
      <el-table
        v-loading="loading"
        :data="results"
        stripe
        size="small"
        :row-style="{ cursor: 'pointer' }"
        @row-click="viewDetail"
        max-height="calc(100vh - 320px)"
      >
        <el-table-column prop="id" label="ID" width="70" />
        <el-table-column label="OEM Brand" min-width="120" show-overflow-tooltip>
          <template #default="{ row }">
            <span v-html="highlight(row.oemBrand, form.oemBrand || highlightKeyword) || '—'"></span>
          </template>
        </el-table-column>
        <el-table-column label="OEM 2" min-width="130" show-overflow-tooltip>
          <template #default="{ row }">
            <span v-html="highlight(row.oem2, highlightKeyword) || '—'"></span>
          </template>
        </el-table-column>
        <el-table-column label="OEM 3" min-width="130" show-overflow-tooltip>
          <template #default="{ row }">
            <span v-html="highlight(row.oemNoDisplay, form.oemNo3 || highlightKeyword)" class="text-blue-600"></span>
          </template>
        </el-table-column>
        <el-table-column label="Machine Brand" min-width="130" show-overflow-tooltip>
          <template #default="{ row }">
            <span v-html="highlight(row.machineBrand, form.machineBrand || highlightKeyword) || '—'"></span>
          </template>
        </el-table-column>
        <el-table-column label="Machine Model" min-width="130" show-overflow-tooltip>
          <template #default="{ row }">
            <span v-html="highlight(row.machineModel, form.machineModel || highlightKeyword) || '—'"></span>
          </template>
        </el-table-column>
        <el-table-column label="Model Name" min-width="140" show-overflow-tooltip>
          <template #default="{ row }">
            <span v-html="highlight(row.modelName, form.modelName || highlightKeyword) || '—'"></span>
          </template>
        </el-table-column>
        <el-table-column label="Engine Brand" min-width="130" show-overflow-tooltip>
          <template #default="{ row }">
            <span v-html="highlight(row.engineBrand, form.engineBrand || highlightKeyword) || '—'"></span>
          </template>
        </el-table-column>
        <el-table-column label="Engine Type" min-width="130" show-overflow-tooltip>
          <template #default="{ row }">
            <span v-html="highlight(row.engineType, form.engineType || highlightKeyword) || '—'"></span>
          </template>
        </el-table-column>
        <el-table-column label="Product Name 1" min-width="180" show-overflow-tooltip>
          <template #default="{ row }">{{ row.productName1 || '—' }}</template>
        </el-table-column>
        <el-table-column :label="t('pub.action')" width="110" fixed="right">
          <template #default="{ row }">
            <el-button
              @click="(e: any) => addCatalogToCompare(row, e)"
              :disabled="store.catalogState.oemNo1.includes(row.oemNoDisplay)"
              size="small"
              plain
              type="primary"
            >{{ store.catalogState.oemNo1.includes(row.oemNoDisplay) ? t('pub.added') : t('pub.addCompare') }}</el-button>
          </template>
        </el-table-column>
      </el-table>

      <!-- 底部翻页 -->
      <div class="mt-3 flex justify-end">
        <el-pagination
          v-model:current-page="page"
          v-model:page-size="pageSize"
          :total="total"
          :page-sizes="[10, 20, 50, 100]"
          layout="sizes, prev, pager, next, total"
          background
        />
      </div>
    </div>
  </div>

  <!-- V3(2026-08-25): 对比抽屉已上移到全局浮动栏 CompareFloatingBar (所有页面统一入口) -->
</template>

<style scoped>
/* 搜索字段网格在窄屏 (mobile) 折叠为 1 列, 桌面 4 列 */
@media (max-width: 640px) {
  .grid-cols-1 { grid-template-columns: repeat(1, minmax(0, 1fr)) !important; }
}
</style>
