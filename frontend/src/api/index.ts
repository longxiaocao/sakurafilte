// Day 9: API 客户端 (按业务域拆分)
import { http } from '@/utils/http'
import { AxiosError } from 'axios'
import { captureException } from '@/utils/errorMonitor'
import type {
  SearchRequest,
  SearchResult,
  ProductDetail,
  PublicProductDetail,
  AdminSearchRequest,
  PageResp,
  ProductListItem,
  EtlTriggerRequest,
  EtlProgress,
  EtlActiveTaskInfo,
  EtlHistoryItem,
  EtlReasonCodeAggregate,
  ReindexResult,
  LoginResponse,
  AuthUser,
  UserListResp,
  UserCreateRequest,
  UserUpdateRequest,
  LoginAuditResp,
  AlertHistoryResp,
  AlertHistoryDetail,
  AlertStats,
  AlertRuleItem,
  AlertTestRequest,
  AlertTestResult,
  MachineTreeNode,
  BatchBindRequest,
  BatchBindResponse,
  SiteContent,
  OrphanAppPage,
  OemCatalogSummary,
  OemCatalogProductPage,
  OemCatalogProductDetail,
  OemCatalogCrossReferencePage,
  OemCatalogApplicationPage,
  OemCatalogManagementRequest,
  OemCatalogManagementPage,
  OemImportKind,
  OemImportUpload,
  OemImportJob,
  OemImportJobRequest
} from './types'

// ===== JWT 鉴权 API (commit aff3ac3 后端 JWT 体系) =====
//   login:        POST   /api/auth/login              { username, password }
//   refresh:      POST   /api/auth/refresh            { refreshToken }
//   logout:       POST   /api/auth/logout             { refreshToken }   (需 Authorization)
//   me:           GET    /api/auth/me                                                  (需 Authorization)
//   changePassword: POST /api/auth/change-password    { oldPassword, newPassword }   (需 Authorization)
export const authApi = {
  login(username: string, password: string, turnstileToken?: string): Promise<LoginResponse> {
    return http.post('/auth/login', { username, password, turnstileToken }).then((r) => r.data)
  },
  // 🔧 fix(审查): Turnstile 站点配置 (未配置返回空 siteKey, 前端不渲染验证码)
  turnstileConfig(): Promise<{ siteKey: string }> {
    return http.get('/auth/turnstile-config').then((r) => r.data)
  },
  refresh(refreshToken: string): Promise<LoginResponse> {
    return http.post('/auth/refresh', { refreshToken }).then((r) => r.data)
  },
  logout(refreshToken: string): Promise<void> {
    return http.post('/auth/logout', { refreshToken }).then((r) => r.data)
  },
  me(): Promise<AuthUser> {
    return http.get('/auth/me').then((r) => r.data)
  },
  changePassword(oldPassword: string, newPassword: string): Promise<void> {
    return http.post('/auth/change-password', { oldPassword, newPassword }).then((r) => r.data)
  }
}

// ===== 后台用户管理 API (admin 角色) =====
//   list:           GET    /api/admin/users?page=&pageSize=
//   create:         POST   /api/admin/users                  { username, password, role, email?, fullName? }
//   getById:        GET    /api/admin/users/{id}
//   update:         PATCH  /api/admin/users/{id}             { role?, email?, fullName?, isActive? }
//   remove:         DELETE /api/admin/users/{id}             (软删除)
//   resetPassword:  POST   /api/admin/users/{id}/reset-password  { newPassword }
//   auditLogin:     GET    /api/admin/audit/login?page=&pageSize=
export const usersApi = {
  list(page = 1, pageSize = 20): Promise<UserListResp> {
    return http.get('/admin/users', { params: { page, pageSize } }).then((r) => r.data)
  },
  create(data: UserCreateRequest): Promise<AuthUser> {
    return http.post('/admin/users', data).then((r) => r.data)
  },
  getById(id: number): Promise<AuthUser> {
    return http.get(`/admin/users/${id}`).then((r) => r.data)
  },
  update(id: number, data: UserUpdateRequest): Promise<AuthUser> {
    return http.patch(`/admin/users/${id}`, data).then((r) => r.data)
  },
  remove(id: number): Promise<void> {
    return http.delete(`/admin/users/${id}`).then((r) => r.data)
  },
  resetPassword(id: number, newPassword: string): Promise<void> {
    return http.post(`/admin/users/${id}/reset-password`, { newPassword }).then((r) => r.data)
  },
  auditLogin(page = 1, pageSize = 20): Promise<LoginAuditResp> {
    return http.get('/admin/audit/login', { params: { page, pageSize } }).then((r) => r.data)
  }
}

// ===== Day 10: 字典类型 (P1.3 OEM 品牌字典) =====
export interface OemBrandItem {
  id: number
  brand: string
  sortOrder: number
  createdAt: string
  updatedAt: string
  deletedAt: string | null
  xrefCount: number
}

export interface OemBrandTypeaheadItem {
  id: number
  brand: string
}

export interface OemBrandReorderItem {
  id: number
  sortOrder: number
}

// ===== Day 10+ P2.2: 字典类型 (Product Name 1/2, Type, OEM 3, Media, Machine, Engine) =====
export interface ProductName1Item {
  id: number
  productName1: string
  sortOrder: number
  createdAt: string
  updatedAt: string
  deletedAt: string | null
  xrefCount: number
}
export interface ProductName1TypeaheadItem { id: number; productName1: string }
export interface ProductName1ReorderItem { id: number; sortOrder: number }

export interface ProductName2Item {
  id: number
  productName2: string
  sortOrder: number
  createdAt: string
  updatedAt: string
  deletedAt: string | null
  xrefCount: number
}
export interface ProductName2TypeaheadItem { id: number; productName2: string }
export interface ProductName2ReorderItem { id: number; sortOrder: number }

export interface TypeItem {
  id: number
  type: string
  sortOrder: number
  createdAt: string
  updatedAt: string
  deletedAt: string | null
  xrefCount: number
}
export interface TypeTypeaheadItem { id: number; type: string }
export interface TypeReorderItem { id: number; sortOrder: number }

// 分类依据可观测 (迁移 059): 名称表 / 正则 / 前缀推断 / 待裁决
export interface FamilySummaryRow { family: string; source: string; products: number }
// 待裁决 (迁移 060): 带缺失原因与源表行号 —— 这三列决定"谁来补、补什么、去哪补"
export interface UnclassifiedProductRow {
  id: number
  oemNo: string
  productName: string | null
  unclassifiedReason: 'name_missing' | 'name_generic' | null
  brands: string | null
  xrefRows: number
  brandCount: number
  appRows: number
  specMissing: boolean
  sourceRow: number | null
}
// 待裁决缺口按原因汇总
export interface UnclassifiedSummaryRow {
  reason: string
  products: number
  withSpec: number
  withApp: number
  withMultiXref: number
}

export interface OemNo3Item {
  id: number
  oemNo3: string
  sortOrder: number
  createdAt: string
  updatedAt: string
  deletedAt: string | null
  xrefCount: number
}
export interface OemNo3TypeaheadItem { id: number; oemNo3: string }
export interface OemNo3ReorderItem { id: number; sortOrder: number }

export interface MediaItem {
  id: number
  mediaName: string
  mediaModel: string | null
  sortOrder: number
  createdAt: string
  updatedAt: string
  deletedAt: string | null
  xrefCount: number
}
export interface MediaTypeaheadItem { id: number; mediaName: string; mediaModel: string | null }
export interface MediaReorderItem { id: number; sortOrder: number }

export interface MachineItem {
  id: number
  machineBrand: string
  machineModel: string | null
  machineName: string | null
  // P2.3: 4 大类 (Agriculture/Commercial/Construction/others)
  machineCategory: 'Agriculture' | 'Commercial' | 'Construction' | 'others'
  sortOrder: number
  createdAt: string
  updatedAt: string
  deletedAt: string | null
  xrefCount: number
  // 阶段 4: 正式 OEM 机型启停状态; null/undefined 表示 legacy dict_machine 行 (无启停概念)
  isEnabled?: boolean | null
  disabledAt?: string | null
  disabledBy?: string | null
}
export interface MachineTypeaheadItem { id: number; machineBrand: string; machineModel: string | null; machineName: string | null }
export interface MachineReorderItem { id: number; sortOrder: number }

export interface EngineItem {
  id: number
  engineBrand: string
  engineType: string | null
  sortOrder: number
  createdAt: string
  updatedAt: string
  deletedAt: string | null
  xrefCount: number
}
export interface EngineTypeaheadItem { id: number; engineBrand: string; engineType: string | null }
export interface EngineReorderItem { id: number; sortOrder: number }

// ===== 搜索 (公开, 无需 token) =====
export const searchApi = {
  // P2-8.1: 增加 signal 透传, 支持调用方取消请求 (快速切换容差时取消上一次未完成请求)
  search(req: SearchRequest, config?: { signal?: AbortSignal }): Promise<{ provider: string; result: SearchResult }> {
    return http.post('/search', req, { signal: config?.signal }).then((r) => r.data)
  },
  health(): Promise<{ provider: string; healthy: boolean }> {
    return http.get('/search/health').then((r) => r.data)
  },
  // P3.2 (Task 10): 批量 OEM 查询 (Excel 多行粘贴)
  //   POST /public/search/batch-oem { oems: [...] }
  //   返: { total, hits, miss, results: [{ oem, hit, productId, oemBrand, productName1, oem2 }] }
  batchOem(req: import('./types').BatchOemRequest): Promise<import('./types').BatchOemResponse> {
    return http.post('/public/search/batch-oem', req).then((r) => r.data)
  },

  // 公开搜索以 OEM NO.1 正式目录为数据源，保留相同响应契约供现有结果卡片消费。
  //   WHY: spec Task 4.8.2 要求 searchApi.aggregate 对接聚合 API
  //        之前 aggregate 挂在 publicSearchApi 上, 与 spec 不符, 此处补充 searchApi.aggregate
  //        publicSearchApi.aggregate 保留 (向后兼容, 后续版本可移除)
  aggregate(
    req: import('./types').AggregateSearchRequest,
    config?: { signal?: AbortSignal }
  ): Promise<import('./types').AggregateSearchResponse> {
    return http.post('/public/oem-catalog/search', req, { signal: config?.signal }).then((r) => r.data)
  }
}

// V24-F38 (spec 改进建议): 记录上一次 searchWithFallback 是否降级到旧 API
//   - 供 AggregateSearchView 渲染时检查, 降级时只渲染基础字段 (无 oemList/machineList 嵌套)
//   - 与 isHttpRedirecting 同样的模块级标志模式 (不污染 AggregateSearchResponse 类型)
//   - 每次 searchWithFallback 调用前重置为 false, 降级时设为 true
let lastSearchWasLegacy = false

// V24-F40 (spec 改进建议): 降级提示 5 秒去重时间戳
//   - 避免用户连续搜索时反复弹 ElMessage.warning 刷屏
//   - 5 秒窗口内只提示一次 (类似后端 ETL 告警抑制窗口)
//   - 0 表示从未提示, > 0 表示上次提示的 unix 毫秒时间戳
let lastLegacyWarnTs = 0
const LEGACY_WARN_SUPPRESS_MS = 5000

/**
 * V24-F38: 查询上一次 searchWithFallback 是否降级到旧 API
 *   - 供 AggregateSearchView 检查, 降级时隐藏 oemList/machineList 展开按钮 (因为旧 API 返回空数组)
 *   - 调用时机: searchWithFallback 返回后立即检查
 *   - 返回值: true 表示降级到旧 API (基础字段渲染), false 表示用聚合 API (完整渲染)
 */
export function wasLastSearchLegacyFallback(): boolean {
  return lastSearchWasLegacy
}

/**
 * V24-F40: 检查是否应该显示降级提示 (5 秒去重)
 *   - 5 秒窗口内只提示一次, 避免连续搜索刷屏
 *   - 调用时机: AggregateSearchView 检测到降级时调用
 *   - 返回值: true 表示可以提示 (上次提示超过 5 秒), false 表示抑制 (5 秒内已提示)
 */
export function shouldShowLegacyFallbackWarn(): boolean {
  const now = Date.now()
  if (now - lastLegacyWarnTs < LEGACY_WARN_SUPPRESS_MS) {
    return false  // 5 秒内已提示, 抑制
  }
  lastLegacyWarnTs = now
  return true
}

/**
 * V24-F34 (spec F5-8/Task 4.5.27): searchWithFallback — 聚合搜索 API 404 降级到旧 API
 *
 * 触发条件 (v7 最终版, 三重判断):
 *   1. HTTP 状态码 === 404 (聚合 API 端点不存在, 如 nginx 路由漏配)
 *   2. console.error + captureException Sentry 上报 (避免掩盖配置错误)
 *   3. import.meta.env.VITE_ENABLE_LEGACY_FALLBACK === 'true' 才真正 fallback
 *      - dev (true): 降级到 searchApi.search, 便于本地开发
 *      - prod (false): 直接抛错 "聚合搜索 API 不可用,请联系管理员"
 *
 * 非 404 错误 (5xx / network error) 一律 throw err, 不降级
 *
 * @param req 聚合搜索请求
 * @param signal AbortSignal 用于取消请求
 * @returns AggregateSearchResponse 或降级后的兼容响应
 */
export async function searchWithFallback(
  req: import('./types').AggregateSearchRequest,
  signal?: AbortSignal
): Promise<import('./types').AggregateSearchResponse> {
  // V24-F38: 每次调用前重置标志, 避免上一次降级状态污染本次结果
  lastSearchWasLegacy = false
  try {
    return await searchApi.aggregate(req, { signal })
  } catch (err) {
    // F5-8: 仅 HTTP 404 触发 fallback 逻辑 (5xx / network error 不降级)
    if (err instanceof AxiosError && err.response?.status === 404) {
      // F5-8: 404 时记录 error 级别日志 + Sentry 上报
      //   WHY: 404 可能是 API 路径配置错误 (nginx 路由漏配), 降级会掩盖问题
      console.error('[searchWithFallback] 聚合搜索 API 返回 404,可能 API 路径配置错误', {
        url: err.config?.url,
        method: err.config?.method,
      })
      captureException(err, {
        tags: { component: 'searchWithFallback' },
        extra: { url: err.config?.url, status: 404 },
      })

      // F5-8: 仅在明确降级模式 (配置开关) 下才 fallback, 默认不 fallback 直接抛错
      if (import.meta.env.VITE_ENABLE_LEGACY_FALLBACK !== 'true') {
        throw new Error('聚合搜索 API 不可用,请联系管理员')
      }

      // 降级到旧 API (searchApi.search, POST /search)
      //   WHY: 旧 API 仅返回基础搜索结果, 无聚合 oemList/machineList 嵌套
      //        兼容期返回空 oemList/machineList, 前端按基础字段渲染
      console.warn('[searchWithFallback] 降级到旧 API (searchApi.search)')
      // V24-F38: 标记本次降级, 供 AggregateSearchView 渲染时检查
      lastSearchWasLegacy = true
      const legacyResp = await searchApi.search(
        {
          q: req.q,
          page: req.page ?? 1,
          pageSize: req.pageSize ?? 20,
          tolerance: req.tolerance,
          includeDiscontinued: req.includeDiscontinued ?? false,
          type: req.type
        } as SearchRequest,
        { signal }
      )
      // 将旧 SearchResult 适配为 AggregateSearchResponse 形状 (空 oemList/machineList)
      return {
        total: legacyResp.result.total,
        page: req.page ?? 1,
        pageSize: req.pageSize ?? 20,
        totalPages: Math.ceil(legacyResp.result.total / (req.pageSize ?? 20)),
        hits: (legacyResp.result.items || []).map((item, index) => ({
          key: item.oemNoDisplay ?? `legacy-${index}`,
          type: item.type || '',
          oemList: [],
          machineList: []
        }))
      } as import('./types').AggregateSearchResponse
    }
    // 非 404 错误 (5xx / network error / AbortError) 直接抛出
    throw err
  }
}

// ===== 产品详情 (公开) =====
// P3.3 (Task 11): 调公开端点 /public/product/{slug} (无 token)
//   URL 格式 (R1 规格): {name1}-{name2}-{oemBrand}-{oemNo}
//   后端 GetBySlug 内部解析 slug 末段为 oem
export const productApi = {
  getByOem(slug: string): Promise<PublicProductDetail> {
    // 当前公开目录以 OEM NO.1 为锚点；不再通过旧 products 表的 OEM3/MR.1 回退。
    return http.get(`/public/oem-catalog/products/${encodeURIComponent(slug).replace(/%2F/g, '/')}`).then((r) => r.data)
  },
  getMachineApplicationsPage(oem: string, page: number, pageSize = 50): Promise<import('./types').MachineApplicationsPage> {
    const encodedOem = encodeURIComponent(oem).replace(/%2F/g, '/')
    return http.get(`/public/oem-catalog/applications/${encodedOem}`, { params: { page, pageSize } }).then((r) => r.data)
  },
  // 同组其他 OEM 3 列表，参数使用公开 OEM3，服务端内部按 MR1 聚合。
  //   GET /api/public/products/{oem3}/sibling-oem3
  //   返回排序后列表 (brand_sort_order → sort_order), 前端不再二次排序
  siblingOem3(oem3: string): Promise<{ total: number; items: import('./types').SiblingOem3Item[] }> {
    return http.get(`/public/products/${encodeURIComponent(oem3)}/sibling-oem3`).then((r) => r.data)
  }
}

// ===== P0 (Day 14): 公开产品对比 (游客无需登录) =====
//   GET /api/public/compare?ids=1,2,3,4,5,6 (后端 AllowAnonymous, 排除下架产品)
//   用途: 产品详情页"加入对比" 按钮跳转目标; 也可作为公开 URL 分享
//   限位: 最多 6 个产品 (后端校验, 超限 400)
export const publicCompareApi = {
  compare(ids: number[], config?: { signal?: AbortSignal }): Promise<{ count: number; items: PublicProductDetail[] }> {
    if (ids.length === 0) {
      return Promise.resolve({ count: 0, items: [] })
    }
    return http.get('/public/compare', { params: { ids: ids.join(',') }, signal: config?.signal }).then((r) => r.data)
  }
}

// 正式 OEM 目录比较始终以 OEM NO 1 为键，不复用旧 products 数字 ID API。
export const publicOemCatalogCompareApi = {
  compare(oemNo1: string[], config?: { signal?: AbortSignal }): Promise<import('./types').PublicOemCatalogCompareResponse> {
    if (oemNo1.length === 0) return Promise.resolve({ count: 0, items: [] })
    return http.get('/public/oem-catalog/compare', { params: { oemNo1: oemNo1.join(',') }, signal: config?.signal })
      .then((r) => r.data)
  }
}

// ===== P3.4 (Task 11.5): 公开搜索 (8 字段多框, 无需 token) =====
//   GET /api/public/search?oemBrand=...&oemNo2=...&oemNo3=...&machineBrand=...&machineModel=...&modelName=...&engineBrand=...&engineType=...
//   返: { total, page, pageSize, totalPages, elapsedMs, countMode, items: [{id, oemNoDisplay, oem2, productName1, type, d1Mm, h1Mm}] }
import type { MachineCatalogResponse, MachineCatalogSearchResponse, PublicEightRequest, PublicEightResponse } from './types'
export const publicSearchApi = {
  machineCatalog(): Promise<MachineCatalogResponse> {
    return http.get('/public/machine-brands/catalog').then((r) => r.data)
  },

  // 目录内搜索: 一次同时命中品牌与真实机型类型 (后端全量, 不受每类 80 个头部品牌的截断影响)
  machineCatalogSearch(q: string, limit = 8): Promise<MachineCatalogSearchResponse> {
    return http.get('/public/machine-brands/search', { params: { q, limit } })
      .then((r) => r.data)
      .catch(() => ({ brands: [], types: [] }))
  },

  async eightField(req: PublicEightRequest, config?: { signal?: AbortSignal }): Promise<PublicEightResponse> {
    const response = await http.post<import('./types').AggregateSearchResponse>('/public/oem-catalog/search', {
      q: req.fuzzy, page: req.page ?? 1, pageSize: req.pageSize ?? 20,
      oemBrand: req.oemBrand, oemNo2: req.oemNo2, oemNo3: req.oemNo3,
      machineBrand: req.machineBrand, machineModel: req.machineModel, modelName: req.modelName,
      engineBrand: req.engineBrand, engineType: req.engineType
    }, { signal: config?.signal }).then((r) => r.data)
    const items = response.hits.map((hit) => {
      const xref = hit.oemList?.find((item) => item.oemBrand || item.oemNo3)
      const machine = hit.machineList?.[0]
      return {
        id: hit.productId ?? 0, oemNoDisplay: hit.oemNo1Display ?? hit.key, oem2: null,
        oemBrand: xref?.oemBrand ?? null, machineBrand: machine?.machineBrand ?? null,
        machineModel: machine?.machineModel ?? null, modelName: machine?.modelName ?? null,
        engineBrand: machine?.engineBrand ?? null, engineType: machine?.engineType ?? null,
        productName1: hit.productName1 ?? null, type: hit.type,
        d1Mm: hit.d1Mm ?? null, h1Mm: hit.h1Mm ?? null
      }
    })
    return {
      total: response.total, page: response.page, pageSize: response.pageSize,
      totalPages: response.totalPages, elapsedMs: response.elapsedMs ?? 0,
      countMode: response.countMode ?? 'exact', items
    }
  },

  // P-Demo: 8 字段 typeahead 候选项 (输入 2 字符起返回 distinct 候选, 最多 20 条)
  //   field ∈ oem-brand | oem-no2 | oem-no3 | machine-brand | machine-model | model-name | engine-brand | engine-type
  //   支持 AbortSignal 取消上一次请求 (快速输入时只保留最后一次)
  typeahead(field: string, q: string, limit = 20, signal?: AbortSignal): Promise<{ count: number; items: string[] }> {
    return http.get('/public/oem-catalog/typeahead', { params: { field, q, limit }, signal })
      .then((r) => r.data)
      .catch((err: any) => {
        // AbortError 静默 (用户快速输入时正常取消)
        if (err?.name === 'CanceledError' || err?.code === 'ERR_CANCELED') return { count: 0, items: [] }
        throw err
      })
  },

  // P-Demo: 公开搜索页进入时展示的"最新产品明细表"
  //   GET /api/public/featured?limit=20
  //   返: { total, items: PublicSearchHit[] } (与 eightField.items 形状一致)
  //   后端: OrderByDescending(Id) Take(limit), 仅排除 IsDiscontinued=true
  featured(limit = 20): Promise<{ total: number; items: import('./types').PublicSearchHit[] }> {
    return http.get('/public/featured', { params: { limit } }).then((r) => r.data)
  },

  // V2 Task 1.3.6: 聚合搜索 (实际 POST /api/public/oem-catalog/search; catalog.oem_products 精确过滤)
  //   ⚠️ 端点订正(2026-12-23): 历史注释写 POST /api/public/search/aggregate (Meili 主 + PG 兜底,
  //     含 provider 字段), 但前端早已改打目录端点 /public/oem-catalog/search (纯 PG、无 provider 字段)。
  //     旧端点仅在服务端保留(兼容 + perf 门禁压测目标), 详见 types.ts:968 与 search-endpoint-contract.test.ts。
  //   返回: 文档级聚合键 + oemList/machineList 嵌套 + matches/crossReferenceCount 命中依据
  //   支持 AbortSignal: 500ms 防抖 + 取消前序请求
  aggregate(
    req: import('./types').AggregateSearchRequest,
    config?: { signal?: AbortSignal }
  ): Promise<import('./types').AggregateSearchResponse> {
    return http.post('/public/oem-catalog/search', req, { signal: config?.signal }).then((r) => r.data)
  }
}

// ===== 后台产品管理 (需 token) =====
export const adminProductApi = {
  // P2-8.1: 增加 signal 透传, 支持调用方取消请求 (AdminProductsView 列表快速翻页/筛选切换时取消上一次)
  search(req: AdminSearchRequest, config?: { signal?: AbortSignal }): Promise<PageResp<ProductListItem>> {
    return http.get('/admin/products/search', { params: req, signal: config?.signal }).then((r) => r.data)
  },
  get(id: number): Promise<ProductDetail> {
    return http.get(`/admin/products/${id}`).then((r) => r.data)
  },
  update(id: number, form: any, by: string): Promise<ProductDetail> {
    return http.put(`/admin/products/${id}`, form, { headers: { 'X-User': by } }).then((r) => r.data)
  },
  create(form: any, by: string): Promise<ProductDetail> {
    return http.post('/admin/products', form, { headers: { 'X-User': by } }).then((r) => r.data)
  },
  discontinue(id: number, by: string): Promise<void> {
    return http.delete(`/admin/products/${id}`, { headers: { 'X-User': by } }).then((r) => r.data)
  },
  restore(id: number, by: string): Promise<void> {
    return http.post(`/admin/products/${id}/restore`, null, { headers: { 'X-User': by } }).then((r) => r.data)
  },
  // Day 9.3: 返回 ProductHistoryPage, total 反映筛选后真实总数
  //   Day 9.4: 加 cursor 字段, keyset 翻下一页
  history(
    id: number,
    options?: { limit?: number; changeType?: string; since?: string; until?: string; cursor?: string }
  ): Promise<import('./types').ProductHistoryPage> {
    const params: Record<string, any> = {}
    if (options?.limit) params.limit = options.limit
    if (options?.changeType) params.changeType = options.changeType
    if (options?.since) params.since = options.since
    if (options?.until) params.until = options.until
    if (options?.cursor) params.cursor = options.cursor
    return http.get(`/admin/products/${id}/history`, { params }).then((r) => r.data)
  },
  compare(ids: number[]): Promise<{ count: number; items: ProductDetail[] }> {
    return http.post('/admin/products/compare', { ids }).then((r) => r.data)
  }
}

// ===== V2 Task 2.2.7: OEM 3 排序管理 API =====
export const adminXrefApi = {
  // GET /api/admin/xrefs/reorder/brands — 品牌 + sortOrder + oem3Count
  //   🔧 fix: 后端返回 { brands: [...] } 但前端契约声明 { total, items }
  //     历史不一致导致 AdminXrefReorderView.vue loadBrands 拿到 undefined.items → 页面崩溃
  //     修复: 前端映射 brands → items, 保持外部 API 契约 { total, items } 不变
  listBrands(): Promise<{ total: number; items: import('./types').XrefBrandItem[] }> {
    return http.get('/admin/xrefs/reorder/brands').then((r) => {
      const items = ((r.data?.brands ?? r.data?.items) || []) as import('./types').XrefBrandItem[]
      return { total: items.length, items }
    })
  },
  // POST /api/admin/xrefs/reorder/brands — 新增品牌到字典 (sort_order=max+1, 软删可恢复)
  //   白名单改造: 用户可独立新增品牌, 新增后即可在该品牌下添加白名单
  //   冲突返 409 BRAND_EXISTS (品牌已存在且未软删)
  addBrand(brand: string): Promise<{ brand: string; sortOrder: number; oem3Count: number; restored: boolean }> {
    return http.post('/admin/xrefs/reorder/brands', { brand }).then((r) => r.data)
  },
  // DELETE /api/admin/xrefs/reorder/brands/{brand} — 软删品牌 (从白名单管理列表移除, 数据保留; 同名新增可恢复)
  //   V3(2026-08-24): 品牌"减少"能力 — xref_oem_brand.deleted_at = now()
  deleteBrand(brand: string): Promise<{ brand: string; removed: boolean }> {
    return http.delete(`/admin/xrefs/reorder/brands/${encodeURIComponent(brand)}`).then((r) => r.data)
  },
  // GET /api/admin/xrefs/reorder?oemBrand=BOSCH — 某 Brand 下 OEM 3 列表 (分页 + 搜索, 含 rowVersion)
  //   V24-F86: 加 page/pageSize/q 参数, 返回 XrefOem3Page (含分页元数据)
  listByBrand(
    oemBrand: string,
    // includeNotWhitelisted: 「添加白名单」弹窗要列出该品牌全部 OEM 3 (含未加入白名单的)
    params?: { page?: number; pageSize?: number; q?: string; includeNotWhitelisted?: boolean }
  ): Promise<import('./types').XrefOem3Page> {
    return http
      .get('/admin/xrefs/reorder', { params: { oemBrand, ...params } })
      .then((r) => r.data)
  },
  // POST /api/admin/xrefs/reorder — 批量更新 sort_order (含 xmin 乐观锁, 冲突返 409)
  reorder(req: import('./types').XrefReorderRequest): Promise<{ updated: number }> {
    return http.post('/admin/xrefs/reorder', req).then((r) => r.data)
  },
  // ===== V24-F86: 单条 CRUD =====
  // GET /api/admin/xrefs/reorder/items/{id} — 取单条详情 (编辑回填用)
  getItem(id: number): Promise<import('./types').XrefOem3Detail> {
    return http.get(`/admin/xrefs/reorder/items/${id}`).then((r) => r.data)
  },
  // POST /api/admin/xrefs/reorder/items — 新增单条 (校验 productId 存在, 触发索引重建)
  addItem(payload: import('./types').XrefOem3CreatePayload): Promise<import('./types').XrefOem3Detail> {
    return http.post('/admin/xrefs/reorder/items', payload).then((r) => r.data)
  },
  // PUT /api/admin/xrefs/reorder/items/{id} — 编辑单条 (含 xmin 乐观锁, 冲突返 409)
  updateItem(id: number, payload: import('./types').XrefOem3UpdatePayload): Promise<{ id: number; rowVersion: number }> {
    return http.put(`/admin/xrefs/reorder/items/${id}`, payload).then((r) => r.data)
  },
  // DELETE /api/admin/xrefs/reorder/items/{id}?rowVersion= — 从白名单移除 (置 sort_order=0, 不删产品本身)
  //   rowVersion 通过 query 传递 (DELETE 通常无 body), 缺省时后端不加乐观锁条件
  //   白名单改造: 响应体从 {id, isDiscontinued} 改为 {id, sortOrder, removedFromWhitelist}
  deleteItem(id: number, rowVersion?: number): Promise<{ id: number; sortOrder: number; removedFromWhitelist: boolean }> {
    const params = rowVersion != null ? { rowVersion } : {}
    return http.delete(`/admin/xrefs/reorder/items/${id}`, { params }).then((r) => r.data)
  }
}

// ===== 存储配置 (运维中心: Provider 切换 / 连通测试 / 保存) =====
export const storageApi = {
  getConfig(): Promise<any> {
    return http.get('/admin/storage/config').then((r) => r.data)
  },
  saveConfig(cfg: Record<string, unknown>): Promise<{ ok: boolean; message: string }> {
    return http.put('/admin/storage/config', cfg).then((r) => r.data)
  },
  testConfig(cfg: Record<string, unknown>): Promise<{ ok: boolean; message: string; latencyMs?: number }> {
    return http.post('/admin/storage/test', cfg).then((r) => r.data)
  },
}

// ===== 图片管理 (V2 Task 3.3.3: 主图/详情图分层) =====
//   改进 3.1: uploadPrimary/uploadDetail 新增 onUploadProgress 参数, 支持 UI 进度条
//     类型 AxiosProgressEvent = { loaded: number; total?: number; progress?: number; bytes: number; rate?: number; estimated?: number; upload?: boolean; download?: boolean; event?: ProgressEvent }
export const imageApi = {
  // V2: 按 mr1 列出图片 (含 primary + detail, 后端已按 imageRole + slot 排序)
  list(mr1: string): Promise<ProductDetail['images']> {
    return http.get(`/admin/products/${encodeURIComponent(mr1)}/images`).then((r) => r.data)
  },
  // V2 Task 3.3.3: 上传主图 (slot=1, 按 OEM 3 命名)
  //   改进 3.1: onUploadProgress 回调由调用方传入, 用于 UI 进度条更新
  //   V2(2026-08-24): showDimension 参数 — 上传即指定是否叠加尺寸标注线
  uploadPrimary(
    mr1: string,
    oemNo3: string,
    file: File,
    onProgress?: (progress: number) => void,
    showDimension = false
  ): Promise<import('./types').ProductImageV2> {
    const fd = new FormData()
    fd.append('file', file)
    return http
      .post(`/admin/products/${encodeURIComponent(mr1)}/images/primary`, fd, {
        params: { oemNo3, showDimension },
        headers: { 'Content-Type': 'multipart/form-data' },
        onUploadProgress: onProgress
          ? (e: any) => {
              // e.progress 已是 0-1 之间小数 (axios 5+), 兼容老版本用 loaded/total 计算
              const pct = e.progress != null ? e.progress * 100 : (e.total ? (e.loaded / e.total) * 100 : 0)
              onProgress(Math.min(100, Math.max(0, Math.round(pct))))
            }
          : undefined
      })
      .then((r) => r.data)
  },
  // V2 Task 3.3.3: 上传详情图 (slot 2-6, 按 MR.1 命名)
  //   改进 3.1: onUploadProgress 回调由调用方传入
  uploadDetail(
    mr1: string,
    slot: number,
    file: File,
    onProgress?: (progress: number) => void,
    showDimension = false
  ): Promise<import('./types').ProductImageV2> {
    const fd = new FormData()
    fd.append('file', file)
    return http
      .post(`/admin/products/${encodeURIComponent(mr1)}/images/detail`, fd, {
        params: { slot, showDimension },
        headers: { 'Content-Type': 'multipart/form-data' },
        onUploadProgress: onProgress
          ? (e: any) => {
              const pct = e.progress != null ? e.progress * 100 : (e.total ? (e.loaded / e.total) * 100 : 0)
              onProgress(Math.min(100, Math.max(0, Math.round(pct))))
            }
          : undefined
      })
      .then((r) => r.data)
  },
  // V2(2026-08-24): 切换图片尺寸标注开关 (不重传文件)
  setDimension(mr1: string, imageRole: 'primary' | 'detail', slot: number, showDimension: boolean): Promise<import('./types').ProductImageV2> {
    return http
      .post(`/admin/products/${encodeURIComponent(mr1)}/images/${imageRole}/${slot}/dimension`, { showDimension })
      .then((r) => r.data)
  },
  // V2: 删除图片 (按 mr1 + imageRole + slot)
  remove(mr1: string, imageRole: 'primary' | 'detail', slot: number): Promise<void> {
    return http
      .delete(`/admin/products/${encodeURIComponent(mr1)}/images/${imageRole}/${slot}`)
      .then((r) => r.data)
  }
}

// ===== ETL =====
export const etlApi = {
  // V3(2026-08-25): P0 导入向导 — 模板下载 (blob xlsx)
  template(entity: string): Promise<Blob> {
    return http.get('/admin/etl/template', { params: { entity }, responseType: 'blob' }).then((r) => r.data)
  },
  // V3(2026-08-25): 实体自动识别 — 后端读文件内容判断, 前端传的 entity 仅兜底
  upload(file: File, entity: string): Promise<{ jsonlPath: string; entityType: string; autoDetected?: boolean; fileName: string; sizeBytes: number }> {
    const fd = new FormData()
    fd.append('file', file)
    return http.post('/admin/etl/upload', fd, { params: { entity }, headers: { 'Content-Type': 'multipart/form-data' } }).then((r) => r.data)
  },
  trigger(req: EtlTriggerRequest): Promise<EtlProgress> {
    return http.post('/admin/etl/trigger', req).then((r) => r.data)
  },
  // Day 9.4: 取消 ETL, 接受 reason 写到 etl_progress_log.cancel_reason
  // Day 9.5: 接受 reasonCode 写到 etl_progress_log.reason_code (USER_REQUEST/TIMEOUT/SYSTEM_SHUTDOWN/ADMIN_OVERRIDE/OTHER)
  cancel(reason?: string, reasonCode?: string): Promise<{ cancelled: boolean; reason?: string; reasonCode?: string; normalizedCode?: string }> {
    return http.delete('/admin/etl/task', { data: { reason, reasonCode } }).then((r) => r.data)
  },
  // P1.1 (Task 3): 暂停 ETL 任务 — 区别于 cancel, 当前批次跑完后优雅退出
  //   返回 { paused: true/false, checkpointId?: number, entity?: string }
  pause(): Promise<{ paused: boolean; reason?: string; checkpointId?: number; entity?: string }> {
    return http.post('/admin/etl/pause', {}).then((r) => r.data)
  },
  // P1.1 (Task 3): 恢复 ETL 任务 — 从最近 paused 记录的 checkpoint_id 续读
  //   返回 { resumed: true/false, checkpointId?: number, batchSize?: number, nextLineNo?: number }
  resume(): Promise<{ resumed: boolean; error?: string; entity?: string; mode?: string; checkpointId?: number; batchSize?: number; nextLineNo?: number }> {
    return http.post('/admin/etl/resume', {}).then((r) => r.data)
  },


  progress(): Promise<EtlActiveTaskInfo> {
    return http.get('/admin/etl/progress').then((r) => r.data)
  },
  // V2 Task V17-3.1: 全量重建 Meilisearch 索引
  //   后端 ReindexAllAsync 内部 AcquireActiveCts 防止与 ETL 并发,冲突返回 409
  reindexAll(): Promise<ReindexResult> {
    return http.post('/admin/etl/reindex-all', {}).then((r) => r.data)
  },
  legacyStatus(): Promise<EtlProgress> {
    return http.get('/etl/status').then((r) => r.data)
  },
  // Day 9.8: 历史日志 + reason_code 聚合 (运营审计饼图)
  history(limit = 50, status?: string): Promise<{ count: number; items: EtlHistoryItem[] }> {
    const params: Record<string, any> = { limit }
    if (status) params.status = status
    return http.get('/admin/etl/history', { params }).then((r) => r.data)
  },
  reasonCodeAggregate(): Promise<EtlReasonCodeAggregate> {
    return http.get('/admin/etl/history/aggregate').then((r) => r.data)
  }
}

// ===== 正式 OEM 目录导入 (staging -> clean -> catalog，ADR #68) =====
//   上传与任务创建同步返回，导入/清洗/发布在后台执行，前端轮询任务快照。
export const oemImportApi = {
  template(kind: OemImportKind): Promise<Blob> {
    return http.get('/admin/oem-import/template', { params: { kind }, responseType: 'blob' }).then((r) => r.data)
  },
  upload(kind: OemImportKind, file: File): Promise<OemImportUpload> {
    const fd = new FormData()
    fd.append('file', file)
    return http
      .post('/admin/oem-import/upload', fd, {
        params: { kind },
        headers: { 'Content-Type': 'multipart/form-data' },
        // 大 Excel 上传耗时可能超过默认 30s 超时，单请求放宽到 5 分钟
        timeout: 300000
      })
      .then((r) => r.data)
  },
  createJob(req: OemImportJobRequest): Promise<OemImportJob> {
    return http.post('/admin/oem-import/jobs', req).then((r) => r.data)
  },
  job(jobId: string): Promise<OemImportJob> {
    return http.get(`/admin/oem-import/jobs/${encodeURIComponent(jobId)}`).then((r) => r.data)
  },
  latestJob(): Promise<{ job: OemImportJob | null }> {
    return http.get('/admin/oem-import/jobs/latest').then((r) => r.data)
  }
}

// ===== P2-1 告警系统 API (admin 角色) =====
//   history:     GET    /api/admin/alerts/history?type=&severity=&status=&limit=&offset=
//   detail:      GET    /api/admin/alerts/history/{id}
//   stats:       GET    /api/admin/alerts/stats               (7 日 KPI)
//   rules:       GET    /api/admin/alerts/rules
//   updateRule:  PUT    /api/admin/alerts/rules/{id}         { enabled?, severity?, channels?, recipients? }
//   test:        POST   /api/admin/alerts/test               { type?, severity?, title?, markdown? }
export const alertsApi = {
  history(opts: { type?: string; severity?: string; status?: string; limit?: number; offset?: number } = {}): Promise<AlertHistoryResp> {
    return http.get('/admin/alerts/history', { params: opts }).then((r) => r.data)
  },
  detail(id: number): Promise<AlertHistoryDetail> {
    return http.get(`/admin/alerts/history/${id}`).then((r) => r.data)
  },
  stats(): Promise<AlertStats> {
    return http.get('/admin/alerts/stats').then((r) => r.data)
  },
  rules(): Promise<AlertRuleItem[]> {
    return http.get('/admin/alerts/rules').then((r) => r.data)
  },
  updateRule(id: number, body: { enabled?: boolean; severity?: string; channels?: string[]; recipients?: string[]; description?: string }): Promise<{ success: boolean }> {
    return http.put(`/admin/alerts/rules/${id}`, body).then((r) => r.data)
  },
  test(body: AlertTestRequest = {}): Promise<AlertTestResult> {
    return http.post('/admin/alerts/test', body).then((r) => r.data)
  }
}

// ===== Day 10: 字典 API (P1.3 OEM 品牌字典) =====
//   list:        GET    /api/admin/dict/oem-brands?q=&includeDeleted=&limit=
//   typeahead:   GET    /api/admin/dict/oem-brands/typeahead?q=&limit=
//   create:      POST   /api/admin/dict/oem-brands                { brand, sortOrder? }
//   update:      PUT    /api/admin/dict/oem-brands/:id            { brand?, sortOrder? }
//   delete:      DELETE /api/admin/dict/oem-brands/:id            (软删除)
//   restore:     POST   /api/admin/dict/oem-brands/:id/restore
//   reorder:     POST   /api/admin/dict/oem-brands/reorder        { items: [{id, sortOrder}] }
// ===== P2.2: 复用 BaseDictService 抽象, 7 个新字典走同 URL 模式 =====
export const dictApi = {
  oemBrands: {
    list(q?: string, includeDeleted = false, limit?: number): Promise<{ total: number; count: number; items: OemBrandItem[] }> {
      const params: Record<string, any> = {}
      if (q) params.q = q
      if (includeDeleted) params.includeDeleted = true
      if (limit) params.limit = limit
      return http.get('/admin/dict/oem-brands', { params }).then((r) => r.data)
    },
    typeahead(q?: string, limit = 20): Promise<{ count: number; items: OemBrandTypeaheadItem[] }> {
      const params: Record<string, any> = { limit }
      if (q) params.q = q
      return http.get('/admin/dict/oem-brands/typeahead', { params }).then((r) => r.data)
    },
    create(brand: string, sortOrder?: number): Promise<OemBrandItem> {
      return http.post('/admin/dict/oem-brands', { brand, sortOrder }).then((r) => r.data)
    },
    update(id: number, body: { brand?: string; sortOrder?: number }): Promise<OemBrandItem> {
      return http.put(`/admin/dict/oem-brands/${id}`, body).then((r) => r.data)
    },
    delete(id: number): Promise<void> {
      return http.delete(`/admin/dict/oem-brands/${id}`).then((r) => r.data)
    },
    restore(id: number): Promise<OemBrandItem> {
      return http.post(`/admin/dict/oem-brands/${id}/restore`).then((r) => r.data)
    },
    // 🔧 fix(审查): 批量导入导出 (用户反馈: 无数据导入导出入口, 只能逐个添加)
    exportCsv(): Promise<string> {
      return http.get('/admin/dict/oem-brands/export', { responseType: 'text' }).then((r) => r.data)
    },
    exportXlsx(): Promise<Blob> {
      return http.get('/admin/dict/oem-brands/export-xlsx', { responseType: 'blob' }).then((r) => r.data)
    },
    importCsv(csv: string): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      return http.post('/admin/dict/oem-brands/import', { csv }).then((r) => r.data)
    },
    importXlsx(file: File): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      const fd = new FormData()
      fd.append('file', file)
      return http.post('/admin/dict/oem-brands/import-xlsx', fd).then((r) => r.data)
    },
    reorder(items: OemBrandReorderItem[]): Promise<{ updated: number }> {
      return http.post('/admin/dict/oem-brands/reorder', { items }).then((r) => r.data)
    }
  },
  // ===== P2.2: Product Name 1 =====
  productName1s: {
    list(q?: string, includeDeleted = false, limit?: number): Promise<{ total: number; count: number; items: ProductName1Item[] }> {
      const params: Record<string, any> = {}
      if (q) params.q = q
      if (includeDeleted) params.includeDeleted = true
      if (limit) params.limit = limit
      return http.get('/admin/dict/product-name1s', { params }).then((r) => r.data)
    },
    typeahead(q?: string, limit = 20): Promise<{ count: number; items: ProductName1TypeaheadItem[] }> {
      const params: Record<string, any> = { limit }
      if (q) params.q = q
      return http.get('/admin/dict/product-name1s/typeahead', { params }).then((r) => r.data)
    },
    exportCsv(): Promise<string> {
      return http.get('/admin/dict/product-name1s/export', { responseType: 'text' }).then((r) => r.data)
    },
    exportXlsx(): Promise<Blob> {
      return http.get('/admin/dict/product-name1s/export-xlsx', { responseType: 'blob' }).then((r) => r.data)
    },
    importCsv(csv: string): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      return http.post('/admin/dict/product-name1s/import', { csv }).then((r) => r.data)
    },
    importXlsx(file: File): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      const fd = new FormData()
      fd.append('file', file)
      return http.post('/admin/dict/product-name1s/import-xlsx', fd).then((r) => r.data)
    },
    create(productName1: string, sortOrder?: number): Promise<ProductName1Item> {
      return http.post('/admin/dict/product-name1s', { productName1, sortOrder }).then((r) => r.data)
    },
    update(id: number, body: { productName1?: string; sortOrder?: number }): Promise<ProductName1Item> {
      return http.put(`/admin/dict/product-name1s/${id}`, body).then((r) => r.data)
    },
    delete(id: number): Promise<void> {
      return http.delete(`/admin/dict/product-name1s/${id}`).then((r) => r.data)
    },
    restore(id: number): Promise<ProductName1Item> {
      return http.post(`/admin/dict/product-name1s/${id}/restore`).then((r) => r.data)
    },
    reorder(items: ProductName1ReorderItem[]): Promise<{ updated: number }> {
      return http.post('/admin/dict/product-name1s/reorder', { items }).then((r) => r.data)
    }
  },
  // ===== P2.2: Product Name 2 =====
  productName2s: {
    list(q?: string, includeDeleted = false, limit?: number): Promise<{ total: number; count: number; items: ProductName2Item[] }> {
      const params: Record<string, any> = {}
      if (q) params.q = q
      if (includeDeleted) params.includeDeleted = true
      if (limit) params.limit = limit
      return http.get('/admin/dict/product-name2s', { params }).then((r) => r.data)
    },
    typeahead(q?: string, limit = 20): Promise<{ count: number; items: ProductName2TypeaheadItem[] }> {
      const params: Record<string, any> = { limit }
      if (q) params.q = q
      return http.get('/admin/dict/product-name2s/typeahead', { params }).then((r) => r.data)
    },
    exportCsv(): Promise<string> {
      return http.get('/admin/dict/product-name2s/export', { responseType: 'text' }).then((r) => r.data)
    },
    exportXlsx(): Promise<Blob> {
      return http.get('/admin/dict/product-name2s/export-xlsx', { responseType: 'blob' }).then((r) => r.data)
    },
    importCsv(csv: string): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      return http.post('/admin/dict/product-name2s/import', { csv }).then((r) => r.data)
    },
    importXlsx(file: File): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      const fd = new FormData()
      fd.append('file', file)
      return http.post('/admin/dict/product-name2s/import-xlsx', fd).then((r) => r.data)
    },
    create(productName2: string, sortOrder?: number): Promise<ProductName2Item> {
      return http.post('/admin/dict/product-name2s', { productName2, sortOrder }).then((r) => r.data)
    },
    update(id: number, body: { productName2?: string; sortOrder?: number }): Promise<ProductName2Item> {
      return http.put(`/admin/dict/product-name2s/${id}`, body).then((r) => r.data)
    },
    delete(id: number): Promise<void> {
      return http.delete(`/admin/dict/product-name2s/${id}`).then((r) => r.data)
    },
    restore(id: number): Promise<ProductName2Item> {
      return http.post(`/admin/dict/product-name2s/${id}/restore`).then((r) => r.data)
    },
    reorder(items: ProductName2ReorderItem[]): Promise<{ updated: number }> {
      return http.post('/admin/dict/product-name2s/reorder', { items }).then((r) => r.data)
    }
  },
  // ===== P2.2: Type (10 个产品族: hydraulic/air/fuel/oil/cabin/separator/breather/process/accessory/others) =====
  types: {
    list(q?: string, includeDeleted = false, limit?: number): Promise<{ total: number; count: number; items: TypeItem[] }> {
      const params: Record<string, any> = {}
      if (q) params.q = q
      if (includeDeleted) params.includeDeleted = true
      if (limit) params.limit = limit
      return http.get('/admin/dict/types', { params }).then((r) => r.data)
    },
    typeahead(q?: string, limit = 20): Promise<{ count: number; items: TypeTypeaheadItem[] }> {
      const params: Record<string, any> = { limit }
      if (q) params.q = q
      return http.get('/admin/dict/types/typeahead', { params }).then((r) => r.data)
    },
    exportCsv(): Promise<string> {
      return http.get('/admin/dict/types/export', { responseType: 'text' }).then((r) => r.data)
    },
    exportXlsx(): Promise<Blob> {
      return http.get('/admin/dict/types/export-xlsx', { responseType: 'blob' }).then((r) => r.data)
    },
    importCsv(csv: string): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      return http.post('/admin/dict/types/import', { csv }).then((r) => r.data)
    },
    importXlsx(file: File): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      const fd = new FormData()
      fd.append('file', file)
      return http.post('/admin/dict/types/import-xlsx', fd).then((r) => r.data)
    },
    create(type: string, sortOrder?: number): Promise<TypeItem> {
      return http.post('/admin/dict/types', { type, sortOrder }).then((r) => r.data)
    },
    update(id: number, body: { type?: string; sortOrder?: number }): Promise<TypeItem> {
      return http.put(`/admin/dict/types/${id}`, body).then((r) => r.data)
    },
    delete(id: number): Promise<void> {
      return http.delete(`/admin/dict/types/${id}`).then((r) => r.data)
    },
    restore(id: number): Promise<TypeItem> {
      return http.post(`/admin/dict/types/${id}/restore`).then((r) => r.data)
    },
    reorder(items: TypeReorderItem[]): Promise<{ updated: number }> {
      return http.post('/admin/dict/types/reorder', { items }).then((r) => r.data)
    },
    // 分类依据可观测: 一眼看出分类里有多少靠名称表、多少靠推断、多少无信息
    familySummary(): Promise<{ total: number; unclassified: number; items: FamilySummaryRow[] }> {
      return http.get('/admin/dict/types/family-summary').then((r) => r.data)
    },
    unclassified(limit = 200): Promise<{ count: number; items: UnclassifiedProductRow[]; reasons: UnclassifiedSummaryRow[] }> {
      return http.get('/admin/dict/types/unclassified', { params: { limit } }).then((r) => r.data)
    },
    // 待裁决清单导出 (迁移 060): 交给数据方按「源表行号」补录品类, 补完重跑派生即自动归类
    unclassifiedExport(): Promise<Blob> {
      return http.get('/admin/dict/types/unclassified/export', { responseType: 'blob' }).then((r) => r.data)
    },
    // 重跑产品族派生 (迁移 061): 补录/改名后一键归位, 不必等下一次发版
    refreshFamilies(): Promise<{ changed: number }> {
      return http.post('/admin/dict/types/refresh-families').then((r) => r.data)
    }
  },
  // ===== P2.2: OEM 3 =====
  oemNo3s: {
    list(q?: string, includeDeleted = false, limit?: number): Promise<{ total: number; count: number; items: OemNo3Item[] }> {
      const params: Record<string, any> = {}
      if (q) params.q = q
      if (includeDeleted) params.includeDeleted = true
      if (limit) params.limit = limit
      return http.get('/admin/dict/oem-no3s', { params }).then((r) => r.data)
    },
    typeahead(q?: string, limit = 20): Promise<{ count: number; items: OemNo3TypeaheadItem[] }> {
      const params: Record<string, any> = { limit }
      if (q) params.q = q
      return http.get('/admin/dict/oem-no3s/typeahead', { params }).then((r) => r.data)
    },
    exportCsv(): Promise<string> {
      return http.get('/admin/dict/oem-no3s/export', { responseType: 'text' }).then((r) => r.data)
    },
    exportXlsx(): Promise<Blob> {
      return http.get('/admin/dict/oem-no3s/export-xlsx', { responseType: 'blob' }).then((r) => r.data)
    },
    importCsv(csv: string): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      return http.post('/admin/dict/oem-no3s/import', { csv }).then((r) => r.data)
    },
    importXlsx(file: File): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      const fd = new FormData()
      fd.append('file', file)
      return http.post('/admin/dict/oem-no3s/import-xlsx', fd).then((r) => r.data)
    },
    create(oemNo3: string, sortOrder?: number): Promise<OemNo3Item> {
      return http.post('/admin/dict/oem-no3s', { oemNo3, sortOrder }).then((r) => r.data)
    },
    update(id: number, body: { oemNo3?: string; sortOrder?: number }): Promise<OemNo3Item> {
      return http.put(`/admin/dict/oem-no3s/${id}`, body).then((r) => r.data)
    },
    delete(id: number): Promise<void> {
      return http.delete(`/admin/dict/oem-no3s/${id}`).then((r) => r.data)
    },
    restore(id: number): Promise<OemNo3Item> {
      return http.post(`/admin/dict/oem-no3s/${id}/restore`).then((r) => r.data)
    },
    reorder(items: OemNo3ReorderItem[]): Promise<{ updated: number }> {
      return http.post('/admin/dict/oem-no3s/reorder', { items }).then((r) => r.data)
    }
  },
  // ===== P2.2: Media (2 字段: media_name + media_model) =====
  medias: {
    list(q?: string, includeDeleted = false, limit?: number): Promise<{ total: number; count: number; items: MediaItem[] }> {
      const params: Record<string, any> = {}
      if (q) params.q = q
      if (includeDeleted) params.includeDeleted = true
      if (limit) params.limit = limit
      return http.get('/admin/dict/medias', { params }).then((r) => r.data)
    },
    typeahead(q?: string, limit = 20): Promise<{ count: number; items: MediaTypeaheadItem[] }> {
      const params: Record<string, any> = { limit }
      if (q) params.q = q
      return http.get('/admin/dict/medias/typeahead', { params }).then((r) => r.data)
    },
    exportCsv(): Promise<string> {
      return http.get('/admin/dict/medias/export', { responseType: 'text' }).then((r) => r.data)
    },
    exportXlsx(): Promise<Blob> {
      return http.get('/admin/dict/medias/export-xlsx', { responseType: 'blob' }).then((r) => r.data)
    },
    importCsv(csv: string): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      return http.post('/admin/dict/medias/import', { csv }).then((r) => r.data)
    },
    importXlsx(file: File): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      const fd = new FormData()
      fd.append('file', file)
      return http.post('/admin/dict/medias/import-xlsx', fd).then((r) => r.data)
    },
    create(mediaName: string, mediaModel?: string, sortOrder?: number): Promise<MediaItem> {
      return http.post('/admin/dict/medias', { mediaName, mediaModel, sortOrder }).then((r) => r.data)
    },
    update(id: number, body: { mediaName?: string; mediaModel?: string; sortOrder?: number }): Promise<MediaItem> {
      return http.put(`/admin/dict/medias/${id}`, body).then((r) => r.data)
    },
    delete(id: number): Promise<void> {
      return http.delete(`/admin/dict/medias/${id}`).then((r) => r.data)
    },
    restore(id: number): Promise<MediaItem> {
      return http.post(`/admin/dict/medias/${id}/restore`).then((r) => r.data)
    },
    reorder(items: MediaReorderItem[]): Promise<{ updated: number }> {
      return http.post('/admin/dict/medias/reorder', { items }).then((r) => r.data)
    }
  },
  // ===== P2.2: Machine (3 字段: machine_brand + machine_model + machine_name) =====
  machines: {
    list(
      q?: string,
      includeDeleted = false,
      limit?: number,
      includeDisabled = true
    ): Promise<{ total: number; count: number; items: MachineItem[] }> {
      const params: Record<string, any> = {}
      if (q) params.q = q
      if (includeDeleted) params.includeDeleted = true
      if (limit) params.limit = limit
      // 阶段 4: 管理列表默认包含停用项 (可查看/恢复); 传 false 只看启用项
      if (!includeDisabled) params.includeDisabled = false
      return http.get('/admin/dict/machines', { params }).then((r) => r.data)
    },
    // 阶段 4: 正式 OEM 机型启停 (可逆, 停用记录保留)
    //   停用后公开机型树/联想/目录立即不再展示 (后端清缓存)
    setOemEnabled(id: number, enabled: boolean): Promise<MachineItem> {
      const action = enabled ? 'enable' : 'disable'
      return http.post(`/admin/dict/machines/${id}/${action}`).then((r) => r.data)
    },
    typeahead(q?: string, limit = 20): Promise<{ count: number; items: MachineTypeaheadItem[] }> {
      const params: Record<string, any> = { limit }
      if (q) params.q = q
      return http.get('/admin/dict/machines/typeahead', { params }).then((r) => r.data)
    },
    // 🔧 fix(审查): 机型字典批量导入导出 (CSV 6 列: brand,model,name,category,sortOrder,deleted)
    exportCsv(): Promise<string> {
      return http.get('/admin/dict/machines/export', { responseType: 'text' }).then((r) => r.data)
    },
    exportXlsx(): Promise<Blob> {
      return http.get('/admin/dict/machines/export-xlsx', { responseType: 'blob' }).then((r) => r.data)
    },
    importCsv(csv: string): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      return http.post('/admin/dict/machines/import', { csv }).then((r) => r.data)
    },
    importXlsx(file: File): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      const fd = new FormData()
      fd.append('file', file)
      return http.post('/admin/dict/machines/import-xlsx', fd).then((r) => r.data)
    },
    // Day 11 Phase 1 BUG FIX B: 补 machineCategory 参数 (之前 create 漏传, update 有)
    create(machineBrand: string, machineModel?: string, machineName?: string, sortOrder?: number, machineCategory?: string): Promise<MachineItem> {
      return http.post('/admin/dict/machines', { machineBrand, machineModel, machineName, sortOrder, machineCategory }).then((r) => r.data)
    },
    update(id: number, body: { machineBrand?: string; machineModel?: string; machineName?: string; machineCategory?: 'Agriculture' | 'Commercial' | 'Construction' | 'others'; sortOrder?: number }): Promise<MachineItem> {
      return http.put(`/admin/dict/machines/${id}`, body).then((r) => r.data)
    },
    delete(id: number): Promise<void> {
      return http.delete(`/admin/dict/machines/${id}`).then((r) => r.data)
    },
    restore(id: number): Promise<MachineItem> {
      return http.post(`/admin/dict/machines/${id}/restore`).then((r) => r.data)
    },
    reorder(items: MachineReorderItem[]): Promise<{ updated: number }> {
      return http.post('/admin/dict/machines/reorder', { items }).then((r) => r.data)
    }
  },
  // ===== P2.2: Engine (2 字段: engine_brand + engine_type) =====
  engines: {
    list(q?: string, includeDeleted = false, limit?: number): Promise<{ total: number; count: number; items: EngineItem[] }> {
      const params: Record<string, any> = {}
      if (q) params.q = q
      if (includeDeleted) params.includeDeleted = true
      if (limit) params.limit = limit
      return http.get('/admin/dict/engines', { params }).then((r) => r.data)
    },
    typeahead(q?: string, limit = 20): Promise<{ count: number; items: EngineTypeaheadItem[] }> {
      const params: Record<string, any> = { limit }
      if (q) params.q = q
      return http.get('/admin/dict/engines/typeahead', { params }).then((r) => r.data)
    },
    exportCsv(): Promise<string> {
      return http.get('/admin/dict/engines/export', { responseType: 'text' }).then((r) => r.data)
    },
    exportXlsx(): Promise<Blob> {
      return http.get('/admin/dict/engines/export-xlsx', { responseType: 'blob' }).then((r) => r.data)
    },
    importCsv(csv: string): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      return http.post('/admin/dict/engines/import', { csv }).then((r) => r.data)
    },
    importXlsx(file: File): Promise<{ created: number; updated: number; deleted: number; skipped: number; errors: string[] }> {
      const fd = new FormData()
      fd.append('file', file)
      return http.post('/admin/dict/engines/import-xlsx', fd).then((r) => r.data)
    },
    create(engineBrand: string, engineType?: string, sortOrder?: number): Promise<EngineItem> {
      return http.post('/admin/dict/engines', { engineBrand, engineType, sortOrder }).then((r) => r.data)
    },
    update(id: number, body: { engineBrand?: string; engineType?: string; sortOrder?: number }): Promise<EngineItem> {
      return http.put(`/admin/dict/engines/${id}`, body).then((r) => r.data)
    },
    delete(id: number): Promise<void> {
      return http.delete(`/admin/dict/engines/${id}`).then((r) => r.data)
    },
    restore(id: number): Promise<EngineItem> {
      return http.post(`/admin/dict/engines/${id}/restore`).then((r) => r.data)
    },
    reorder(items: EngineReorderItem[]): Promise<{ updated: number }> {
      return http.post('/admin/dict/engines/reorder', { items }).then((r) => r.data)
    }
  }
}

// ===== P1 Task 3: 后台机型三级树 + MR.1 批量绑定 API (admin 角色) =====
//   getTree:    GET   /api/admin/machine-tree            → MachineTreeNode[] (category → brand → model)
//   batchBind:  POST  /api/admin/machine-apps/batch-bind  → BatchBindResponse (200 全成功 / 207 部分成功)
//   鉴权: http 拦截器自动注入 Authorization Bearer / X-Admin-Token
//   错误码: 400 BATCH_BIND_LIMIT_EXCEEDED / 404 MACHINE_NOT_FOUND / 400 MR1_FORMAT_INVALID
export const machineApi = {
  getTree(): Promise<MachineTreeNode[]> {
    return http.get('/admin/machine-tree').then((r) => r.data)
  },
  batchBind(req: BatchBindRequest): Promise<BatchBindResponse> {
    return http.post('/admin/machine-apps/batch-bind', req).then((r) => r.data)
  }
}

// P1 Task 3: re-export 类型, 供调用方 `import { type MachineTreeNode } from '@/api'` 使用
//   (与 generated-types re-export 模式一致, 见 types.ts 文件末尾)
export type { MachineTreeNode, BatchBindRequest, BatchBindResponse } from './types'

// ===== V25: 孤儿机型管理 API =====
export const orphanApi = {
  list(page = 1, pageSize = 20, keyword?: string): Promise<OrphanAppPage> {
    const params: Record<string, any> = { page, pageSize }
    if (keyword) params.keyword = keyword
    return http.get('/admin/apps/orphans', { params }).then((r) => r.data)
  },
  link(id: number, productId: number): Promise<{ linked: boolean; orphanId: number; productId: number; mr1: string }> {
    return http.patch(`/admin/apps/orphan/${id}/link`, { productId }).then((r) => r.data)
  }
}
export type { OrphanApp, OrphanAppPage, LinkOrphanRequest } from './types'


// ===== SiteContent: 站点内容维护 (about/contact/news/站点名/logo) =====
//   get:  GET /api/admin/site-content           → SiteContent (后台维护页加载)
//   put:  PUT /api/admin/site-content           → { ok: true } (保存全部)
//   publicGet: GET /api/public/site-content     → SiteContent (前台 About/News/Contact 页)
export const siteContentApi = {
  get(): Promise<SiteContent> {
    return http.get('/admin/site-content').then((r) => r.data)
  },
  put(data: SiteContent): Promise<{ ok: boolean }> {
    return http.put('/admin/site-content', data).then((r) => r.data)
  },
  publicGet(): Promise<SiteContent> {
    return http.get('/public/site-content').then((r) => r.data)
  }
}

// ===== OEM 目录 (catalog 只读查询 + MR.1 映射) =====
export const oemCatalogApi = {
  summary(): Promise<OemCatalogSummary> {
    return http.get('/admin/oem-catalog/summary').then((r) => r.data)
  },
  /** 产品管理「快捷添加」：直接写入正式目录 catalog（主列表/批量查询/公开搜索同源可见） */
  create(form: any, by: string): Promise<{ id: number; oemNoDisplay: string; oemNo1: string; productName1?: string; type?: string; mr1?: string }> {
    // 409 重复创建由 AdminProductFormView 统一展示单条友好提示，避免拦截器与表单双弹窗
    return http.post('/admin/oem-catalog/products', form, {
      headers: { 'X-User': by }, suppressConflictToast: true
    }).then((r) => r.data)
  },
  list(params: { q?: string; page: number; pageSize: number }): Promise<OemCatalogProductPage> {
    return http.get('/admin/oem-catalog/products', { params }).then((r) => r.data)
  },
  productManagement(params: OemCatalogManagementRequest, signal?: AbortSignal): Promise<OemCatalogManagementPage> {
    return http.get('/admin/oem-catalog/product-management', { params, signal }).then((r) => r.data)
  },
  productManagementTypeahead(field: 'oemNo1' | 'productName1' | 'productName2' | 'oemBrand' | 'oemNo3' | 'machineBrand' | 'machineModel' | 'modelName' | 'engineBrand' | 'engineType' | 'media' | 'mediaModel' | 'sealingMaterial' | 'efficiency1' | 'd7Thread' | 'd8Thread', q: string, signal?: AbortSignal): Promise<{ items: string[] }> {
    return http.get('/admin/oem-catalog/product-management/typeahead', { params: { field, q }, signal }).then((r) => r.data)
  },
  /** 批量粘贴/搜索逐行明细：按输入顺序展开每个 OEM 命中的全部「品牌↔号码」配对 + 完整规格 */
  batchLookup(oems: string[], signal?: AbortSignal, timeoutMs?: number): Promise<import('./types').BatchLookupResponse> {
    // 大批量 OEM 单批上限 80 个，单批给 60s 超时，避免全局 30s 误报「登录过期」
    return http.post('/admin/oem-catalog/batch-lookup', { oems }, { signal, timeout: timeoutMs ?? 60000 }).then((r) => r.data)
  },
  compare(oemNo1: string[]): Promise<import('./types').OemCatalogCompareResponse> {
    return http.post('/admin/oem-catalog/products/compare', { oemNo1 }).then((r) => r.data)
  },
  detail(oemNo1: string): Promise<OemCatalogProductDetail> {
    return http.get(`/admin/oem-catalog/products/${encodeURIComponent(oemNo1)}`).then((r) => r.data)
  },
  xrefs(oemNo1: string, params: { page: number; pageSize: number }): Promise<OemCatalogCrossReferencePage> {
    return http.get(`/admin/oem-catalog/products/xrefs/${encodeURIComponent(oemNo1)}`, { params }).then((r) => r.data)
  },
  applications(oemNo1: string, params: { page: number; pageSize: number }): Promise<OemCatalogApplicationPage> {
    return http.get(`/admin/oem-catalog/products/applications/${encodeURIComponent(oemNo1)}`, { params }).then((r) => r.data)
  },
  setMr1(oemNo1: string, data: { mr1: string | null; changeReason?: string | null }): Promise<void> {
    return http.put(`/admin/oem-catalog/products/mr1/${encodeURIComponent(oemNo1)}`, data).then(() => undefined)
  },
  updateOverride(oemNo1: string, data: { values: Record<string, string | null>; rowVersion?: string | null; changeReason?: string | null }): Promise<{ oemNo1: string; rowVersion: string; values: Record<string, unknown> }> {
    // 409 并发冲突由目录编辑抽屉展示单条业务提示（cat_override_conflict），
    // 抑制拦截器通用弹窗，避免同一次冲突弹出「资源已存在 (冲突)」+「目录已被其他用户修改」两条。
    return http.put(`/admin/oem-catalog/products/override/${encodeURIComponent(oemNo1)}`, data, { suppressConflictToast: true }).then((r) => r.data)
  },
  listImages(oemNo1: string): Promise<import('./types').OemCatalogImage[]> {
    return http.get(`/admin/oem-catalog/products/images/${encodeURIComponent(oemNo1)}`).then((r) => r.data)
  },
  uploadImage(oemNo1: string, slot: number, file: File): Promise<import('./types').OemCatalogImage> {
    const fd = new FormData()
    fd.append('file', file)
    return http.post(`/admin/oem-catalog/products/images/${encodeURIComponent(oemNo1)}`, fd, {
      params: { slot }, headers: { 'Content-Type': 'multipart/form-data' }, suppressErrorToast: true
    }).then((r) => r.data)
  },
  removeImage(oemNo1: string, slot: number): Promise<void> {
    return http.delete(`/admin/oem-catalog/products/images/${encodeURIComponent(oemNo1)}`, {
      params: { slot }, suppressErrorToast: true
    }).then(() => undefined)
  },
  conflicts(params: { batchId?: number; classification?: string; page: number; pageSize: number }) {
    return http.get('/admin/oem-catalog/quality/conflicts', { params }).then((r) => r.data)
  },
  missingOem(params: { batchId?: number; sourceKind?: string; page: number; pageSize: number }) {
    return http.get('/admin/oem-catalog/quality/missing-oem', { params }).then((r) => r.data)
  }
}

export type { SiteContent, NewsItem } from './types'


// ===== V3(2026-08-25) 数据备份 (运维中心"数据备份" tab) =====
//   list:        GET /api/admin/backup/list       列出 /backups 目录下的 .dump 文件
//   scriptInfo:  GET /api/admin/backup/script-info 返回主机执行 backup-db.sh 的命令 (实际执行需在主机)
export interface BackupFile {
  name: string
  sizeBytes: number
  sizeHuman: string
  createdAt: string
}

export const backupApi = {
  list(): Promise<{ dir: string; exists: boolean; count: number; files: BackupFile[] }> {
    return http.get('/admin/backup/list').then((r) => r.data)
  },
  scriptInfo(): Promise<{ hostCommand: string; note: string }> {
    return http.get('/admin/backup/script-info').then((r) => r.data)
  }
}
