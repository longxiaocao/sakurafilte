import { reactive, watch } from 'vue'
import { ElMessage } from 'element-plus'
import i18n from '@/i18n'
import { publicCompareApi, publicOemCatalogCompareApi } from '@/api'
import type { PublicProductDetail } from '@/api/types'

// WHY 用 i18n.global.t 而非 useI18n(): 本模块是模块级单例 (模块顶层即调用 restore()),
//   不在组件 setup() 上下文中, useI18n() 会抛 "Must be called at the top of a setup function"。
//   与 router/index.ts 的既有范式保持一致。
const t = (key: string, fallback: string) => {
  const msg = i18n.global.t(key)
  return msg && msg !== key ? msg : fallback
}

// WHY 必须与 t 分开: vue-i18n 9 的 t(key, 第二参) 语义是「具名插值对象」,
//   传字符串会被当成插值上下文 —— 实测把 "已加入 ({n}/{max})" 当第二参传入时,
//   得到 "Added to comparison (/)" (占位符被替换成空串)。
//   因此含占位符的文案一律走本函数: 字典命中时由 vue-i18n 插值,
//   未命中时自行替换 fallback 中的 {占位符} (fallback 是纯字符串, vue-i18n 不会碰它)。
const tWithParams = (
  key: string,
  params: Record<string, string | number>,
  fallback: string
): string => {
  const msg = i18n.global.t(key, params)
  if (msg && msg !== key) return msg
  return Object.entries(params).reduce(
    (acc, [name, value]) => acc.replace(`{${name}}`, String(value)),
    fallback
  )
}

// V3(2026-08-25) 用户反馈: 加入对比后没有常驻浮动 N/6 控件, 客户没地方点"查看对比".
//   全局共享对比状态 (模块级单例) — 任何页面 (聚合搜索/高级搜索/详情页) 的
//   加入对比/移除/清空/查看 都走这里, 全局浮动栏 CompareFloatingBar 消费.
//   持久化: sessionStorage (key 与 PublicSearchView 历史一致, 兼容已存数据)
export const MAX_COMPARE = 6
export const COMPARE_STORAGE_KEY = 'sakurafilter_compare_ids'
export const CATALOG_COMPARE_STORAGE_KEY = 'sakurafilter_catalog_compare_oem1'

interface CompareState {
  ids: number[]
  open: boolean
  products: PublicProductDetail[]
  loading: boolean
}

interface CatalogCompareState {
  oemNo1: string[]
  open: boolean
  products: PublicProductDetail[]
  loading: boolean
}

const state = reactive<CompareState>({
  ids: [],
  open: false,
  products: [],
  loading: false,
})

const catalogState = reactive<CatalogCompareState>({
  oemNo1: [],
  open: false,
  products: [],
  loading: false,
})

// 初始化: 从 sessionStorage 恢复 (兼容 PublicSearchView 旧实现写入的数据)
function restore() {
  try {
    const raw = sessionStorage.getItem(COMPARE_STORAGE_KEY)
    if (raw) {
      const list = (JSON.parse(raw) as number[]).filter((n) => Number.isInteger(n) && n > 0)
      state.ids = list.slice(0, MAX_COMPARE)
    }
  } catch { /* 忽略损坏数据 */ }
}
restore()

function restoreCatalog() {
  try {
    const raw = sessionStorage.getItem(CATALOG_COMPARE_STORAGE_KEY)
    if (raw) {
      const list = (JSON.parse(raw) as string[]).filter((value) => typeof value === 'string' && normalizeOemKey(value))
      catalogState.oemNo1 = list.slice(0, MAX_COMPARE)
    }
  } catch { /* 忽略损坏数据 */ }
}
restoreCatalog()

// 任何变化持久化 (统一入口, 替代各页面手写)
watch(
  () => state.ids,
  (ids) => {
    try {
      sessionStorage.setItem(COMPARE_STORAGE_KEY, JSON.stringify(ids))
    } catch { /* 隐私模式忽略 */ }
  },
  { deep: true }
)

watch(() => catalogState.oemNo1, (keys) => {
  try { sessionStorage.setItem(CATALOG_COMPARE_STORAGE_KEY, JSON.stringify(keys)) } catch { /* 隐私模式忽略 */ }
}, { deep: true })

function persist() {
  try {
    sessionStorage.setItem(COMPARE_STORAGE_KEY, JSON.stringify(state.ids))
  } catch { /* 忽略 */ }
}

function persistCatalog() {
  try { sessionStorage.setItem(CATALOG_COMPARE_STORAGE_KEY, JSON.stringify(catalogState.oemNo1)) } catch { /* 忽略 */ }
}

function normalizeOemKey(value: string): string {
  return value.replace(/[^a-z\d]/gi, '').toUpperCase()
}

// V3(2026-08-26) 用户反馈: 3 个产品只显示 2 个 — 根因是 add() 多次并发 fetchProducts 竞态:
//   add(id1) 触发 fetch([id1]) 请求 A, add(id2) 触发 fetch([id1,id2]) 请求 B, add(id3) 触发 fetch([id1,id2,id3]) 请求 C
//   三个请求并发, 最后完成的覆盖 state.products, 但 map 只有最早请求的 N 个详情 (后完成的 N 多也来不及) —
//   state.ids=[id1,id2,id3] 但 map 只有 1 或 2 个, filter 后 products 缺失.
//   修复: 每次 fetchProducts 取最新 state.ids 快照, 用 AbortController 取消上一次未完成请求.
let fetchAbort: AbortController | null = null
async function fetchProducts() {
  if (state.ids.length === 0) return
  fetchAbort?.abort()  // 取消上一次未完成请求
  const ctrl = new AbortController()
  fetchAbort = ctrl
  const idsSnapshot = [...state.ids]  // 拍快照 (用最新 ids)
  state.loading = true
  try {
    const data = await publicCompareApi.compare(idsSnapshot, { signal: ctrl.signal })
    const map = new Map(data.items.map((p) => [p.id, p]))
    state.products = idsSnapshot.map((id) => map.get(id)).filter((p): p is PublicProductDetail => !!p)
  } catch (e: any) {
    if (e?.name === 'CanceledError' || e?.code === 'ERR_CANCELED') return  // 主动 abort, 忽略
    ElMessage.error(e?.problem?.detail || e?.response?.data?.error || e?.message
      || t('compare.toast.load_failed', '对比加载失败'))
  } finally {
    if (fetchAbort === ctrl) fetchAbort = null
    state.loading = false
  }
}

let catalogFetchAbort: AbortController | null = null
async function fetchCatalogProducts() {
  if (catalogState.oemNo1.length === 0) return
  catalogFetchAbort?.abort()
  const ctrl = new AbortController()
  catalogFetchAbort = ctrl
  const keysSnapshot = [...catalogState.oemNo1]
  catalogState.loading = true
  try {
    const data = await publicOemCatalogCompareApi.compare(keysSnapshot, { signal: ctrl.signal })
    // Abort 不能保证传输层一定及时丢弃成功响应；仅允许最新请求写回，避免旧快照复活已移除商品。
    if (catalogFetchAbort !== ctrl) return
    const items = new Map(data.items.map((item) => [normalizeOemKey(item.oemNo1), item]))
    catalogState.products = catalogState.oemNo1.flatMap((key) => {
      const item = items.get(normalizeOemKey(key))
      if (!item) return []
      return [{
        id: item.catalogId,
        oemNoDisplay: item.oemNo1Display,
        // WHY: 公开对比浮层字段全部来自对比接口；此前漏映射 oem2 与旁通/耐压/温度/包装字段，
        //   导致 API 已返回真实值但浮层仍显示「—」（与详情页不一致）。
        oem2: item.oem2 ?? undefined,
        productName1: item.productName1 ?? undefined,
        productName2: item.productName2 ?? undefined,
        remark: item.remark ?? undefined,
        type: item.type ?? undefined,
        noCheckValves: item.noCheckValves ?? undefined,
        noBypassValves: item.noBypassValves ?? undefined,
        bypassValveLr: item.bypassValveLr ?? undefined,
        bypassValveHr: item.bypassValveHr ?? undefined,
        bypassPressure: item.bypassPressure ?? undefined,
        collapsePressureBar: item.collapsePressureBar ?? undefined,
        tempRange: item.tempRange ?? undefined,
        qtyPerCarton: item.qtyPerCarton ?? undefined,
        weightKgs: item.weightKgs ?? undefined,
        cartonLengthMm: item.cartonLengthMm ?? undefined,
        cartonWidthMm: item.cartonWidthMm ?? undefined,
        cartonHeightMm: item.cartonHeightMm ?? undefined,
        volumePerCartonM3: item.volumePerCartonM3 ?? undefined,
        d1Mm: item.d1Mm ?? undefined, d2Mm: item.d2Mm ?? undefined,
        d3Mm: item.d3Mm ?? undefined, d4Mm: item.d4Mm ?? undefined,
        h1Mm: item.h1Mm ?? undefined, h2Mm: item.h2Mm ?? undefined,
        h3Mm: item.h3Mm ?? undefined, h4Mm: item.h4Mm ?? undefined,
        d7Thread: item.d7Thread ?? undefined, d8Thread: item.d8Thread ?? undefined,
        media: item.media ?? undefined, mediaModel: item.mediaModel ?? undefined,
        sealingMaterial: item.sealingMaterial ?? undefined,
        efficiency1: item.efficiency1 ?? undefined, efficiency2: item.efficiency2 ?? undefined,
        crossReferences: item.crossReferences,
        machineApplications: item.machineApplications.map((application) => ({
          id: application.sourceRowNo,
          machineBrand: application.machineBrand ?? undefined,
          machineModel: application.machineModel ?? undefined,
          modelName: application.modelName ?? undefined,
          engineBrand: application.engineBrand ?? undefined,
          engineModel: application.engineModel ?? undefined,
          productionDateStart: application.productionDate ?? undefined,
          power: application.power ?? undefined,
        })),
        machineApplicationCount: item.machineApplications.length,
        images: item.images,
      } as PublicProductDetail]
    })
  } catch (e: any) {
    if (e?.name === 'CanceledError' || e?.code === 'ERR_CANCELED') return
    ElMessage.error(e?.problem?.detail || e?.response?.data?.detail || e?.response?.data?.error || e?.message
      || t('compare.toast.catalog_load_failed', '目录对比加载失败'))
  } finally {
    // 被新请求取消的旧请求不得提前覆盖新请求的 loading 状态。
    if (catalogFetchAbort === ctrl) {
      catalogFetchAbort = null
      catalogState.loading = false
    }
  }
}

export function useCompareStore() {
  return {
    state,
    catalogState,

    get count() {
      return state.ids.length
    },

    /** 加入对比 (任意页面调用). 返回是否成功 */
    add(id: number): boolean {
      if (state.ids.includes(id)) {
        ElMessage.info(t('compare.toast.already_added', '已在对比列表中'))
        return false
      }
      if (state.ids.length >= MAX_COMPARE) {
        ElMessage.warning({
          message: tWithParams(
            'compare.toast.max_reached',
            { max: MAX_COMPARE },
            '最多对比 {max} 个产品, 可点击浮动栏"清空对比"后重新添加'
          ),
          duration: 4000,
        })
        return false
      }
      state.ids.push(id)
      persist()
      // V3(2026-08-26): 每次 add 都触发 fetchProducts — 内部用 AbortController 取消旧请求,
      //   保证 products 数组最终覆盖为最新完整 ids 的详情 (修复竞态导致 3 个只显示 2 个的 bug).
      fetchProducts().catch(() => {})
      ElMessage.success(tWithParams(
        'compare.toast.added',
        { n: state.ids.length, max: MAX_COMPARE },
        '已加入对比 ({n}/{max})'
      ))
      return true
    },

    /** 正式 OEM 目录对比：以 OEM NO 1 字符串身份隔离旧产品数字 ID 集合。 */
    addCatalog(oemNo1: string): boolean {
      const key = normalizeOemKey(oemNo1)
      if (!key) {
        ElMessage.warning(t('compare.toast.missing_oem_no1', '缺少有效 OEM NO 1，无法加入目录对比'))
        return false
      }
      if (catalogState.oemNo1.some((value) => normalizeOemKey(value) === key)) {
        ElMessage.info(t('compare.toast.catalog_already_added', '该目录产品已在对比列表中'))
        return false
      }
      if (catalogState.oemNo1.length >= MAX_COMPARE) {
        ElMessage.warning({
          message: tWithParams(
            'compare.toast.catalog_max_reached',
            { max: MAX_COMPARE },
            '目录产品最多对比 {max} 个，请清空目录对比后重新添加'
          ),
          duration: 4000,
        })
        return false
      }
      catalogState.oemNo1.push(oemNo1.trim())
      persistCatalog()
      fetchCatalogProducts().catch(() => {})
      ElMessage.success(tWithParams(
        'compare.toast.catalog_added',
        { n: catalogState.oemNo1.length, max: MAX_COMPARE },
        '已加入目录对比 ({n}/{max})'
      ))
      return true
    },

    removeCatalog(oemNo1: string) {
      const key = normalizeOemKey(oemNo1)
      catalogState.oemNo1 = catalogState.oemNo1.filter((value) => normalizeOemKey(value) !== key)
      catalogState.products = catalogState.products.filter((product) => normalizeOemKey(product.oemNoDisplay) !== key)
      persistCatalog()
      if (catalogState.oemNo1.length === 0) {
        catalogFetchAbort?.abort()
        catalogState.loading = false
        catalogState.open = false
      } else {
        fetchCatalogProducts().catch(() => {})
      }
    },

    clearCatalog() {
      catalogFetchAbort?.abort()
      catalogState.oemNo1 = []
      catalogState.products = []
      catalogState.open = false
      catalogState.loading = false
      persistCatalog()
    },

    remove(id: number) {
      state.ids = state.ids.filter((x) => x !== id)
      state.products = state.products.filter((p) => p.id !== id)
      persist()
      if (state.ids.length === 0) state.open = false
    },

    clear() {
      state.ids = []
      state.products = []
      state.open = false
      persist()
      ElMessage.success(t('compare.toast.cleared', '已清空对比'))
    },

    /** 打开对比抽屉 (首次打开拉详情) */
    async openCompare() {
      if (state.ids.length === 0) {
        ElMessage.warning(t('compare.toast.pick_first', '请先在结果中点击"加入对比"'))
        return
      }
      state.open = true
      if (state.products.length === 0) await fetchProducts()
    },

    async openCatalogCompare() {
      if (catalogState.oemNo1.length === 0) {
        ElMessage.warning(t('compare.toast.pick_catalog_first', '请先从 OEM 目录产品详情加入对比'))
        return
      }
      catalogState.open = true
      if (catalogState.products.length === 0) await fetchCatalogProducts()
    },

    close() {
      state.open = false
    },

    closeCatalog() {
      catalogState.open = false
    },

    /** URL ?compare= 落地: 只填入 ids 不开抽屉 (用户主动点浮动栏/摘要条才开) */
    adoptFromUrl(ids: number[]) {
      state.ids = ids.slice(0, MAX_COMPARE)
      persist()
      fetchProducts().catch(() => {})  // 总是触发 (abort 取消旧, 用最新 ids)
    },

    move(idx: number, dir: -1 | 1) {
      const target = idx + dir
      if (target < 0 || target >= state.products.length) return
      const arr = [...state.products]
      ;[arr[idx], arr[target]] = [arr[target], arr[idx]]
      state.products = arr
      state.ids = arr.map((p) => p.id)
      persist()
    },
  }
}
