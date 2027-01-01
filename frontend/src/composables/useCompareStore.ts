import { reactive, watch } from 'vue'
import { ElMessage } from 'element-plus'
import i18n from '@/i18n'
import { publicOemCatalogCompareApi } from '@/api'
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
//   持久化: sessionStorage.
//
// ADR #100 (两套路径收敛): legacy 数字 id 对比路径已整体移除 —
//   公开搜索页 featured 明细表与搜索结果、详情页、后台批量查询全部统一走
//   catalog (OEM NO 1) 对比集合。旧 key `sakurafilter_compare_ids` 不再读写;
//   遗留 sessionStorage 数据由浏览器会话结束自然失效。
export const MAX_COMPARE = 6
export const CATALOG_COMPARE_STORAGE_KEY = 'sakurafilter_catalog_compare_oem1'

interface CatalogCompareState {
  oemNo1: string[]
  open: boolean
  products: PublicProductDetail[]
  loading: boolean
}

const catalogState = reactive<CatalogCompareState>({
  oemNo1: [],
  open: false,
  products: [],
  loading: false,
})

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

watch(() => catalogState.oemNo1, (keys) => {
  try { sessionStorage.setItem(CATALOG_COMPARE_STORAGE_KEY, JSON.stringify(keys)) } catch { /* 隐私模式忽略 */ }
}, { deep: true })

function persistCatalog() {
  try { sessionStorage.setItem(CATALOG_COMPARE_STORAGE_KEY, JSON.stringify(catalogState.oemNo1)) } catch { /* 忽略 */ }
}

function normalizeOemKey(value: string): string {
  return value.replace(/[^a-z\d]/gi, '').toUpperCase()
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
    // ADR #100: `state` (legacy 数字 id 集合) 已移除；`catalogState` 是唯一对比集合。
    //   保留同名 `state` 别名指向 catalogState, 减少存量组件/测试的引用改动面。
    state: catalogState,
    catalogState,

    get count() {
      return catalogState.oemNo1.length
    },

    /** 正式 OEM 目录对比：以 OEM NO 1 字符串身份加入唯一对比集合。 */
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

    clear() {
      catalogFetchAbort?.abort()
      catalogState.oemNo1 = []
      catalogState.products = []
      catalogState.open = false
      catalogState.loading = false
      persistCatalog()
      ElMessage.success(t('compare.toast.cleared', '已清空对比'))
    },

    /** 打开对比抽屉 (首次打开拉详情) */
    async openCompare() {
      if (catalogState.oemNo1.length === 0) {
        ElMessage.warning(t('compare.toast.pick_catalog_first', '请先从 OEM 目录产品详情加入对比'))
        return
      }
      catalogState.open = true
      if (catalogState.products.length === 0) await fetchCatalogProducts()
    },

    close() {
      catalogState.open = false
    },
  }
}
