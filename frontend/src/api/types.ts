// ===== Day 9: API 类型契约 (OpenAPI 风格) =====
//   这些 DTO 与后端 SakuraFilter.Core DTOs 一一对应
//   后续可用 openapi-typescript 自动生成, 暂手写

// 命中依据结构只有一处定义（search-match 无运行时依赖，类型导入不产生耦合）
import type { SearchMatch } from '@/utils/search-match'

// ===== JWT 鉴权 (commit aff3ac3 后端 JWT 体系) =====
export interface LoginRequest {
  username: string
  password: string
}

// 角色字面量与后端 UserRole enum 一致
export type UserRole = 'admin' | 'operator' | 'viewer'

export interface AuthUser {
  id: number
  username: string
  role: UserRole
  email?: string
  fullName?: string
}

export interface LoginResponse {
  accessToken: string
  refreshToken: string
  expiresIn: number  // 秒
  user: AuthUser
}

// 后台用户管理列表项 (admin 视角)
export interface UserListItem extends AuthUser {
  isActive: boolean
  lastLoginAt?: string
  createdAt: string
}

export interface UserListResp {
  total: number
  page: number
  pageSize: number
  items: UserListItem[]
}

export interface UserCreateRequest {
  username: string
  password: string
  role: UserRole
  email?: string
  fullName?: string
}

export interface UserUpdateRequest {
  role?: UserRole
  email?: string
  fullName?: string
  isActive?: boolean
}

export interface ResetPasswordRequest {
  newPassword: string
}

export interface ChangePasswordRequest {
  oldPassword: string
  newPassword: string
}

export interface RefreshRequest {
  refreshToken: string
}

export interface LogoutRequest {
  refreshToken: string
}

// 登录审计日志 (login_audit_logs 表)
export interface LoginAuditLog {
  id: number
  userId?: number
  username: string
  loginAt: string
  ip?: string
  userAgent?: string
  success: boolean
  failureReason?: string
}

export interface LoginAuditResp {
  total: number
  page: number
  pageSize: number
  items: LoginAuditLog[]
}

// ===== 通用 =====
export interface PageResp<T> {
  total: number
  countMode?: string
  countModeUsed?: string
  pagingMode?: string
  hasMore?: boolean
  nextCursor?: string | null
  page?: number
  pageSize?: number
  items: T[]
}

// ===== OEM 目录 (catalog 只读查询) =====
export interface OemCatalogSummary {
  lastPublishedBatchId: number | null
  oemProductCount: number
  productWithSpecCount: number
  crossReferenceCount: number
  machineApplicationCount: number
  activeMr1MappingCount: number
}

export interface OemCatalogProduct {
  oemNo1: string
  oemNo1Display: string
  productNameCandidates: unknown
  specConflictFieldCount: number
  sourceBatchId: number
  updatedAt: string
  crossReferenceCount: number
  machineApplicationCount: number
  activeMr1: string | null
}

export interface OemCatalogProductDetail extends OemCatalogProduct {
  specPayload: Record<string, unknown>
  createdAt: string
  overrideValues: Record<string, unknown> | null
  overrideRowVersion: string | null
  overrideUpdatedAt: string | null
}

export interface OemCatalogOverrideRequest {
  values: Record<string, string | null>
  rowVersion?: string | null
  changeReason?: string | null
}

export interface OemCatalogImage {
  slot: number
  imageKey: string
  imageUrl: string
  contentType: string
  sizeBytes: number
  uploadedBy: string | null
  uploadedAt: string
}

export interface OemCatalogProductPage {
  page: number
  pageSize: number
  total: number
  items: OemCatalogProduct[]
}

export interface OemCatalogManagementRequest {
  q?: string
  productName1?: string
  productName2?: string
  oemBrand?: string
  oemNo3?: string
  machineBrand?: string
  machineModel?: string
  modelName?: string
  engineBrand?: string
  engineType?: string
  media?: string
  mediaModel?: string
  sealingMaterial?: string
  efficiency1?: string
  d7Thread?: string
  d8Thread?: string
  type?: string
  sizeTolerance?: number
  d1Min?: number; d1Max?: number
  d2Min?: number; d2Max?: number
  d3Min?: number; d3Max?: number
  d4Min?: number; d4Max?: number
  h1Min?: number; h1Max?: number
  h2Min?: number; h2Max?: number
  h3Min?: number; h3Max?: number
  h4Min?: number; h4Max?: number
  page: number
  pageSize: number
}

export interface OemCatalogManagementItem {
  id: number
  oemNoDisplay: string
  oemBrand: string | null
  oemNo3: string | null
  productName1: string | null
  type: string | null
  mr1: null
  oem2: null
  d1Mm: number | null; d2Mm: number | null; d3Mm: number | null; d4Mm: number | null
  h1Mm: number | null; h2Mm: number | null; h3Mm: number | null; h4Mm: number | null
  d7Thread: string | null
  d8Thread: string | null
  media: string | null
  mediaModel: string | null
  updatedAt: string
  isCatalog: true
}

export interface OemCatalogManagementPage extends PageResp<OemCatalogManagementItem> {
  page: number
  pageSize: number
}

export interface OemCatalogCompareItem {
  oemNo1: string
  oemNo1Display: string
  oemBrand: string | null
  oemNo3: string | null
  productName1: string | null
  type: string | null
  mr1: null
  oem2: null
  d1Mm: number | null; d2Mm: number | null; d3Mm: number | null; d4Mm: number | null
  h1Mm: number | null; h2Mm: number | null; h3Mm: number | null; h4Mm: number | null
  d7Thread: string | null
  d8Thread: string | null
  media: string | null
  mediaModel: string | null
  crossReferences: OemCatalogCrossReference[]
  machineApplications: OemCatalogApplication[]
}

export interface OemCatalogCompareResponse {
  count: number
  items: OemCatalogCompareItem[]
}

export interface PublicOemCatalogCompareItem extends OemCatalogCompareItem {
  catalogId: number
  images: PublicProductImageInfo[]
  sealingMaterial?: string | null
  efficiency1?: string | null
  efficiency2?: string | null
}

export interface PublicOemCatalogCompareResponse {
  count: number
  items: PublicOemCatalogCompareItem[]
}

export interface OemCatalogCrossReference {
  productName1: string | null
  oemBrand: string | null
  oemNo3: string | null
  sourceRowNos: number[]
  mergedSourceRowCount: number
}

export interface OemCatalogApplication {
  machineBrand: string | null
  machineModel: string | null
  modelName: string | null
  engineBrand: string | null
  engineModel: string | null
  productionDate: string | null
  power: string | null
  sourceRowNo: number
}

export interface OemCatalogCrossReferencePage {
  page: number
  pageSize: number
  total: number
  items: OemCatalogCrossReference[]
}

export interface OemCatalogApplicationPage {
  page: number
  pageSize: number
  total: number
  items: OemCatalogApplication[]
}

export interface OemQualityConflict {
  id: number
  batchId: number
  oemNo1: string
  fieldName: string
  candidateValues: string[]
  sourceRowCount: number
  classification: 'format_only' | 'value_conflict'
}

export interface OemQualityMissingOem {
  id: number
  batchId: number
  sourceKind: string
  sourceRowNo: number | null
  issueCode: string
  issueMessage: string
  rawPayload: Record<string, unknown> | null
  createdAt: string
}

export interface OemQualityPage<T> {
  page: number
  pageSize: number
  total: number
  items: T[]
}

// ===== 搜索 =====
// Day 9.2: 字段名改 PascalCase 匹配后端 (C# record 默认 System.Text.Json PascalCase 序列化)
//   之前用 snake_case,导致 result.hits undefined + 表格列 prop 找不到值
//   错误堆栈: SearchView.vue Proxy._sfc_render TypeError: Cannot read properties of undefined (reading 'length')
export interface SearchRequest {
  q?: string
  type?: string
  d1?: number
  d2?: number
  d3?: number
  h1?: number
  h2?: number
  h3?: number
  // v24 修复: D7/D8 螺纹规格改为文本字段 (与后端 SearchRequest.D7Thread/D8Thread 对齐)
  d7Thread?: string
  d8Thread?: string
  tolerance?: number
  includeDiscontinued?: boolean
  page?: number
  pageSize?: number
}

export interface SearchResult {
  total: number
  page: number
  pageSize: number
  totalPages: number
  elapsedMs: number
  // Day 9.2: 后端字段是 Items (PascalCase), 不是 hits
  items: SearchHit[]
  // 兼容老字段 (万一旧前端代码混用)
  hits?: SearchHit[]
}

export interface SearchHit {
  id: number
  oemNoDisplay: string
  remark?: string
  type: string
  d1Mm?: number
  d2Mm?: number
  h1Mm?: number
  imageKey?: string
  isDiscontinued: boolean
  // Day 9.2: 兼容老 snake_case 字段 (前几版 SearchView 用了这些列名)
  oem_no_display?: string
  product_name_1?: string
  mr_1?: string
  d1_mm?: number
  d2_mm?: number
  d3_mm?: number
  h1_mm?: number
  d7_thread?: string
  d8_thread?: string
  media?: string
  media_model?: string
  updated_at?: string
}

// ===== 产品 =====
export interface ProductListItem {
  id: number
  isCatalog?: boolean
  oemNoDisplay: string
  oemBrand?: string
  oemNo3?: string
  // 与本次搜索词命中的「品牌↔号码」配对（客户输入一个 OEM 号时只显示对应的一对）
  oemRefs?: Array<{ oemBrand?: string | null; oemNo3?: string | null }>
  productName1?: string
  productName2?: string
  mr1?: string
  oem2?: string
  type?: string
  d1Mm?: number
  d2Mm?: number
  d3Mm?: number
  d4Mm?: number
  h1Mm?: number
  h2Mm?: number
  h3Mm?: number
  h4Mm?: number
  d7Thread?: string
  d8Thread?: string
  media?: string
  mediaModel?: string
  remark?: string
  qtyPerCarton?: number
  weightKgs?: number
  cartonLengthMm?: number
  cartonWidthMm?: number
  cartonHeightMm?: number
  volumePerCartonM3?: number
  isPublished?: boolean
  isDiscontinued?: boolean
  updatedAt?: string
}

export interface ProductDetail {
  id: number
  oemNoDisplay: string
  oem2?: string
  mr1?: string
  productName1?: string
  productName2?: string
  type?: string
  isPublished: boolean
  remark?: string
  // E2E BD.3 修复 v2: 乐观锁并发令牌 (PG xmin), PUT 时带回实现跨请求冲突检测
  rowVersion: number
  d1Mm?: number
  d2Mm?: number
  d3Mm?: number
  d4Mm?: number
  h1Mm?: number
  h2Mm?: number
  h3Mm?: number
  h4Mm?: number
  d7Thread?: string
  d8Thread?: string
  noCheckValves?: number
  noBypassValves?: number
  noCheckValvesRaw?: string
  noBypassValvesRaw?: string
  media?: string
  mediaModel?: string
  bypassValveLr?: number
  bypassValveHr?: number
  efficiency1?: string
  efficiency2?: string
  bypassPressure?: number
  collapsePressureBar?: number
  bypassValveLrRaw?: string
  bypassValveHrRaw?: string
  bypassPressureRaw?: string
  collapsePressureBarRaw?: string
  sealingMaterial?: string
  tempRange?: string
  qtyPerCarton?: number
  weightKgs?: number
  cartonLengthMm?: number
  cartonWidthMm?: number
  cartonHeightMm?: number
  masterBoxQty?: number
  masterBoxWeightKgs?: number
  masterBoxLengthMm?: number
  masterBoxWidthMm?: number
  masterBoxHeightMm?: number
  volumePerCartonM3?: number
  isDiscontinued: boolean
  createdAt: string
  updatedAt: string
  crossReferences: XrefInfo[]
  machineApplications: MachineAppInfo[]
  machineApplicationCount: number
  images: ProductImageInfo[]
}

/** 客户公开详情契约：内部聚合和后台运营字段不向浏览器传递。 */
export type PublicProductDetail = Omit<
  ProductDetail,
  'mr1' | 'isPublished' | 'rowVersion' | 'isDiscontinued' | 'createdAt' | 'updatedAt' | 'crossReferences' | 'images'
> & {
  crossReferences: PublicXrefInfo[]
  images: PublicProductImageInfo[]
}

export interface PublicXrefInfo {
  productName1?: string
  oemBrand?: string
  oemNo3?: string
  oem2?: string
  machineType?: string
}

export interface PublicProductImageInfo {
  slot: number
  imageKey: string
  imageUrl: string
  isPrimary: boolean
  oemNo3?: string
  imageRole?: string
  // V2(2026-08-24): 是否叠加尺寸标注线 (D1 x H1), 管理后台逐图配置
  showDimension?: boolean
}

export interface XrefInfo {
  id: number
  productName1?: string
  oemBrand?: string
  oemNo3?: string
}

export interface MachineAppInfo {
  id: number
  machineBrand?: string
  machineModel?: string
  modelName?: string
  engineBrand?: string
  engineType?: string
  engineEnergy?: string
  productionDateStart?: string
  productionDateEnd?: string
  power?: string
  serialNumberFrom?: string
  serialNumberTo?: string
  carBodyType?: string
  series?: string
  co2EmissionStandard?: string
  transmissionType?: string
  engineDisplacement?: string
  numberOfCylinders?: number
  gvwr?: string
  tonnage?: string
  geographicArea?: string
  chassisType?: string
  engineModel?: string
  cabinType?: string
  capacity?: string
  engineSerialNumber?: string
}

export interface MachineApplicationsPage {
  page: number
  pageSize: number
  total: number
  items: MachineAppInfo[]
}

export interface ProductImageInfo {
  slot: number
  imageKey: string
  imageUrl: string
  contentType: string
  sizeBytes: number
  width?: number
  height?: number
  oemNo3?: string
  imageRole?: string
  isPrimary?: boolean
  // V2(2026-08-24): 是否叠加尺寸标注线
  showDimension?: boolean
}

export interface ProductHistoryItem {
  id: number
  productId: number
  changeType: string
  changedBy?: string
  changedAt: string
  changedFields?: string
}

// Day 9.3: 历史分页响应 (含 total, 反映筛选后真实条数)
//   Day 9.4: 加 nextCursor, keyset 分页用 (前端存这个字符串翻下一页)
export interface ProductHistoryPage {
  total: number
  limit: number
  changeType?: string
  since?: string
  until?: string
  items: ProductHistoryItem[]
  nextCursor?: string | null
}

// ===== 高级搜索请求 (Day 8.2 DTO) =====
export interface AdminSearchRequest {
  page?: number
  pageSize?: number
  includeDiscontinued?: boolean
  isPublished?: boolean
  productName1?: string
  productName2?: string
  type?: string
  mr1?: string
  oem2?: string
  oemBrand?: string
  mediaName?: string
  mediaModel?: string
  sealingMaterial?: string
  efficiency1?: string
  oem2Batch?: string
  oem3Batch?: string
  // 统一「单值 ± sizeTolerance」模型，不再区分 MIN/MAX
  d1?: number
  d2?: number
  d3?: number
  d4?: number
  h1?: number
  h2?: number
  h3?: number
  h4?: number
  d7Thread?: string
  d8Thread?: string
  sizeTolerance?: number
  machineBrand?: string
  machineModel?: string
  modelName?: string
  engineBrand?: string
  engineType?: string
  sortBy?: string
  sortDesc?: boolean
  countMode?: 'exact' | 'estimated' | 'none'
  pagingMode?: 'offset' | 'cursor'
  cursor?: string
}

// ===== ETL =====
// Day 11 Phase 1 BUG FIX: 补 entityType 字段 (之前 UI 有选择器但 API 类型缺失, 后端硬编码 products)
export interface EtlTriggerRequest {
  jsonlPath: string
  mode?: 'full-load' | 'insert-only' | 'upsert'
  entityType?: 'products' | 'xrefs' | 'apps'  // 不传默认 products
  cascade?: boolean  // 仅 products + full-load 生效, 默认 true
  dryRun?: boolean
}

export interface EtlProgress {
  status: string
  currentFile?: string
  read: number
  inserted: number
  updated: number
  skipped: number
  skippedMissingOem?: number
  skippedNullField?: number
  skippedDuplicate?: number
  errors: number
  indexed: number
  indexPending: number
  elapsedSec?: number
  startedAt?: string
  finishedAt?: string
  lastError?: string
  recentErrors?: { at: string; message: string }[]
  // V3(2026-08-25): P2 行级错误明细
  rowErrors?: { lineNo: number; field: string; reason: string }[]
}

export interface EtlActiveTaskInfo {
  inProgress: boolean
  activeTask?: {
    status: string
    entityType: 'products' | 'xrefs' | 'apps' | string
    currentFile?: string
    stage: string
    read: number
    inserted: number
    updated: number
    skipped: number
    // 🔧 fix: 补全 skipped 细分字段, 与后端 GetActiveTaskInfo() 对齐 (SSE 实时推送)
    skippedMissingOem?: number
    skippedMissingMr1?: number
    skippedNullField?: number
    skippedDuplicate?: number
    typeMismatches?: number
    errors: number
    indexed: number
    indexPending: number
    rowsProcessed: number
    rowsTotal: number | null
    progressPct: number | null
    startedAt?: string
    elapsedSec?: number
    lastError?: string
  }
}

// V2 Task V17-3.1: 全量重建结果 (POST /api/admin/etl/reindex-all)
//   与后端 SakuraFilter.Core.DTOs.ReindexResult 对齐
export interface ReindexResult {
  message: string
  direct: number
  queued: number
  elapsedMs: number
  error?: string | null
}

// Day 9.1: dry-run 返回的样本行 (最多 5 行原始 JSON)
export interface EtlDryRunResult {
  dryRun: boolean
  file: string
  mode: string
  lines: number
  sizeBytes: number
  samples: string[]
}

// Day 9.8: ETL 历史日志条目 (来自 /api/admin/etl/history)
export interface EtlHistoryItem {
  id: number
  entityType: string
  mode: string
  status: string
  reasonCode?: string | null
  cancelReason?: string | null
  cancelledAt?: string | null
  readCount: number
  insertedCount: number
  updatedCount: number
  skippedCount: number
  skippedMissingOem: number
  skippedNullField: number
  skippedDuplicate: number
  errorCount: number
  indexedCount: number
  indexPendingCount: number
  lastError?: string | null
  startedAt: string
  finishedAt: string
  durationSec: number
}

// Day 9.8: reason_code 聚合数据 (来自 /api/admin/etl/history/aggregate)
export interface EtlReasonCodeBreakdown {
  code: string
  count: number
  pct: number
}

export interface EtlReasonCodeAggregate {
  total: number
  breakdown: EtlReasonCodeBreakdown[]
}

// ===== P2-1 告警系统 (来自 /api/admin/alerts/*) =====
export interface AlertHistoryItem {
  id: number
  type: string
  severity: string
  title: string
  channel: string
  status: string
  sentAt: string
  correlationId?: string
  error?: string | null
}

export interface AlertHistoryResp {
  total: number
  limit: number
  offset: number
  items: AlertHistoryItem[]
}

export interface AlertHistoryDetail {
  id: number
  type: string
  severity: string
  title: string
  channel: string
  status: string
  sentAt: string
  correlationId?: string
  content: string         // 完整 JSON
  recipients?: string     // JSON 数组
  response?: string | null
  error?: string | null
}

export interface AlertStats {
  total: number
  sent: number
  failed: number
  suppressed: number
  p0: number
  p1: number
  p2: number
  warn: number
  info: number
}

export interface AlertRuleItem {
  id: number
  type: string
  enabled: boolean
  severity: string
  channels: string         // JSON 数组
  conditions?: string      // JSON 对象
  recipients?: string      // JSON 数组
  description?: string
  createdAt: string
  updatedAt: string
}

export interface AlertTestRequest {
  type?: string
  severity?: string
  title?: string
  markdown?: string
}

export interface AlertTestResult {
  success: boolean
  disabled?: boolean
  noChannel?: boolean
  suppressed?: boolean
  correlationId?: string
  sentCount: number
  failedCount: number
  results: { channel: string; success: boolean; error?: string; response?: string }[]
}

// ===== P3.2 (Task 10): 批量 OEM 查询 (公开) =====
export interface BatchOemRequest {
  oems: string[]
}

export interface BatchOemResult {
  oem: string
  hit: boolean
  productId?: number | null
  oemBrand?: string | null
  productName1?: string | null
  oem2?: string | null
}

export interface BatchOemResponse {
  total: number
  hits: number
  miss: number
  results: BatchOemResult[]
}

// ===== 产品管理批量粘贴/搜索逐行明细（后台 admin 端点，与公开 batch-oem 隔离）=====
export interface BatchLookupRow {
  order: number
  firstOfOrder: boolean
  inputOem: string
  hit: boolean
  fuzzy: boolean
  oemNo1?: string | null
  oemBrand?: string | null
  mr1?: string | null
  oemNo3?: string | null
  productName1?: string | null
  type?: string | null
  updatedAt?: string | null
  d1Mm?: number | null
  d2Mm?: number | null
  d3Mm?: number | null
  d4Mm?: number | null
  h1Mm?: number | null
  h2Mm?: number | null
  h3Mm?: number | null
  h4Mm?: number | null
  d7Thread?: string | null
  d8Thread?: string | null
  media?: string | null
  mediaModel?: string | null
  isCatalog: boolean
  /** 粘贴序列中再次出现的重复 OEM：按原顺序保留并在结果表中标红 */
  duplicate?: boolean
  /** 该 OEM 命中的配对总数；表格仅展示前 30 行时用于提示截断 */
  totalPairs?: number
}

export interface BatchLookupResponse {
  total: number
  hits: number
  miss: number
  rows: BatchLookupRow[]
}

// ===== P3.4 (Task 11.5): 公开搜索 8 字段多框 =====
export interface PublicEightRequest {
  oemBrand?: string
  oemNo2?: string
  oemNo3?: string
  machineBrand?: string
  machineModel?: string
  modelName?: string
  engineBrand?: string
  engineType?: string
  // 🔧 fix(2026-08-23 走查): 融合搜索 — 不区分字段, 全部字段 OR 匹配
  fuzzy?: string
  page?: number
  pageSize?: number
}

export interface PublicSearchHit {
  id: number
  oemNoDisplay: string
  oem2?: string | null
  // 🔧 fix(2026-08-23 走查): 新增 3 列 — 用户能确认结果是否目标
  oemBrand?: string | null
  machineBrand?: string | null
  // 🔧 fix(对比/字段展示): 补齐 3 字段, 结果表格展示用户填的全部 8 个搜索字段
  machineModel?: string | null
  modelName?: string | null
  engineBrand?: string | null
  engineType?: string | null
  productName1?: string | null
  type?: string | null
  d1Mm?: string | null
  h1Mm?: string | null
}

export interface PublicEightResponse {
  total: number
  page: number
  pageSize: number
  totalPages: number
  elapsedMs: number
  countMode: string  // 'exact' | 'estimated' | 'truncated'(fuzzy 候选超 5000 上限)
  items: PublicSearchHit[]
}

// ===== 项目规划V2: 公开三级机型目录 =====
//   count 字段 (2026-12-07 走查): 后端只返回有数据的分类, 并给出品牌/机型数量,
//   前台据此显示"分类(品牌数)"与"品牌(机型数)", 避免用户点进空目录。
export interface MachineCatalogBrand {
  brand: string
  models: string[]
  modelCount?: number
}

// 🔧 fix(2026-12-07 走查): 目录二级导航改成真实机型类型 (machine_name, 生产库 450 种)。
//   原来只有「分类 → 品牌」两层, Industrial 一类 1,516 个品牌, 用户要滚 3,960 个品牌才能找到东西。
export interface MachineCatalogType {
  name: string
  brandCount: number
  modelCount: number
  /** 该类型下适配的 OEM 产品数之和, 后端按此降序 (热门类型靠前) */
  productCount: number
  /** 类型下的头部品牌快捷入口 (后端只给前几个) */
  brands: MachineCatalogBrand[]
}

export interface MachineCatalogCategory {
  category: string
  /** 每类只含头部 80 个品牌 (控制 JSON 体积), 全量检索走 machine-catalog/search */
  brands: MachineCatalogBrand[]
  brandCount?: number
  modelCount?: number
  types?: MachineCatalogType[]
}

export interface MachineCatalogResponse {
  categories: MachineCatalogCategory[]
  typeCount?: number
}

/** 目录内搜索: 一次同时命中品牌与机型类型 (后端全量, 不受头部截断影响) */
export interface MachineCatalogSearchBrand {
  brand: string
  category: string
  modelCount: number
}

export interface MachineCatalogSearchType {
  name: string
  category: string
  brandCount: number
  modelCount: number
  productCount: number
}

export interface MachineCatalogSearchResponse {
  brands: MachineCatalogSearchBrand[]
  types: MachineCatalogSearchType[]
}

// ===== P1 Task 3: 后台机型三级树 + MR.1 批量绑定 (admin 端点) =====
//   GET  /api/admin/machine-tree          → MachineTreeNode[]
//   POST /api/admin/machine-apps/batch-bind → BatchBindResponse
//   字段命名遵循项目惯例 (camelCase, 与后端 System.Text.Json camelCase 序列化一致)
export interface MachineModelNode {
  machine_id: number
  model_name: string
}
export interface MachineBrandNode {
  brand: string
  models: MachineModelNode[]
}
export interface MachineTreeNode {
  category: string
  brands: MachineBrandNode[]
}
export interface BatchBindRequest {
  machineId: number
  mr1List: string[]
  replace: boolean
}
export interface BatchBindResponse {
  bound: number
  skipped: number
  removed: number
  notFound: string[]
}

// ===== V2 Task 1.3: 聚合搜索入参 (页面 /search/aggregate 使用) =====
//   文档级返回: 公开键 + OEM3 嵌套数组 + _formatted 高亮
//   ⚠️ 2026-12-08 校正: 本类型名沿用 V2 初期, 但 searchApi.aggregate 实际请求的是
//     POST /api/public/oem-catalog/search (后端 DTO = CatalogSearchRequest),
//     不是 POST /api/public/search/aggregate。那个旧端点仍在服务端保留(兼容),
//     但 UI 已不走它 —— 所以这里列出的 machineName/d4/h4 是 oem-catalog 端点支持的字段。
//     若不是服务端生成的 (generated-types.ts 才是), 改字段前务必先看 api/index.ts 里的 URL。
export interface AggregateSearchRequest {
  q?: string
  page?: number
  pageSize?: number
  tolerance?: number
  includeDiscontinued?: boolean
  machineCategory?: string  // agriculture/commercial/construction/industrial/others
  // 12-07: 真实机型类型 (machine_name, 450 种) - 目录二级导航
  machineName?: string
  type?: string  // hydraulic/air/fuel/oil/cabin/separator/breather/process/accessory/others
  d1?: number
  d2?: number
  d3?: number
  d4?: number
  h1?: number
  h2?: number
  h3?: number
  h4?: number
  // W4 (2026-10-01): 8 字段多框条件并入聚合搜索
  //   语义与 GET /api/public/search 一致 (各字段 AND 收窄, 空字段不参与)
  //   后端注意: 这 8 字段不在 Meili filterableAttributes 中, 任一非空时控制器改走 PG 精确过滤
  oemBrand?: string
  oemNo2?: string
  oemNo3?: string
  machineBrand?: string
  machineModel?: string
  modelName?: string
  engineBrand?: string
  engineType?: string
}

export interface AggregateOemItem {
  oemBrand?: string | null
  oemNo3?: string | null
  oem2?: string | null
  sortOrder: number
  machineType?: string | null
  isPublished: boolean
  brandSortOrder?: number | null
}

export interface AggregateMachineItem {
  machineBrand?: string | null
  machineModel?: string | null
  modelName?: string | null
  engineBrand?: string | null
  engineType?: string | null
  machineCategory?: string | null
}

export interface AggregateSearchHit {
  key: string
  /** 正式目录的公开锚点；当前 OEM NO.1。 */
  oemNo1Display?: string
  /** 后端索引内部身份；MR.1 为空时仍可稳定标识产品 */
  productId?: number
  productName1?: string | null
  productName2?: string | null
  oem2?: string | null
  type: string
  remark?: string | null
  media?: string | null
  // 🔧 fix(2026-08-24): 搜索卡片主图 (R2 经后端代理) — 优先于旧 /oem2/{oem3}.jpg 静态路径
  primaryImageKey?: string | null
  primaryImageUrl?: string | null
  d1Mm?: string | null
  h1Mm?: string | null
  oemList: AggregateOemItem[]
  machineList: AggregateMachineItem[]
  // 2026-12-14: 命中依据 —— 本次查询命中了哪个字段的哪个原值。
  //   WHY: 客户按 PIUSI 搜索时，若卡片上没有任何 PIUSI 字样，会判定站点没收录而离开。
  //   后端 /oem-catalog/search 已回填；旧 API 降级时前端用 search-match 本地兜底。
  matches?: SearchMatch[] | null
  /** 交叉引用总数（卡片显示“共 N 条”，让客户知道还有多少替代号） */
  crossReferenceCount?: number | null
  // _formatted 高亮字段 (后端已做 XSS 防御, 前端 sanitizeFormatted 双保险)
  formatted?: Record<string, unknown> | null
  rankingScore?: number | null
}

export interface AggregateSearchResponse {
  total: number
  page: number
  pageSize: number
  totalPages: number
  elapsedMs?: number
  countMode?: string
  hits: AggregateSearchHit[]
}

// ===== V2 Task 2.2: OEM 3 排序管理 (POST /api/admin/xrefs/reorder) =====
export interface XrefBrandItem {
  // 🔧 fix(2026-12-07 走查): 品牌列表支持拖拽调序, 重排按字典 id 定位 (brand 名历史上不唯一)
  id?: number
  brand: string
  sortOrder: number
  oem3Count: number
  // 🔧 fix(2026-12-07 走查): 该品牌全部 OEM 3 条数 (白名单为空时区分"没数据"和"未加白名单")
  totalCount?: number
}

export interface XrefOem3Item {
  id: number  // 🔧 fix: cross_references 表主键 (联调发现 oemNo3 不唯一, 必须用 Id 定位 UPDATE)
  // 🔧 fix(2026-12-07 走查): 添加白名单弹窗从"本品牌已有产品"里选时需要带出 productId
  productId?: number
  oemNo3: string
  sortOrder: number
  mr1: string | null
  isPublished: boolean
  // 🔧 fix(2026-12-07 走查): 添加弹窗展示"该品牌有什么"时, 标记哪些已在白名单
  isWhitelisted?: boolean
  rowVersion: number  // xmin 乐观锁令牌 (uint, JSON 序列化为 number)
}

export interface XrefReorderItem {
  id: number  // 🔧 fix: cross_references 表主键 (与 GET 返回的 id 对应, 用于 UPDATE WHERE)
  oemNo3: string
  sortOrder: number
  rowVersion: number
}

export interface XrefReorderRequest {
  oemBrand: string
  items: XrefReorderItem[]
}

// ===== V24-F86: OEM 3 单条 CRUD (分页 + 增删改查) =====
//   GET /items/{id} 返回详情 (编辑回填用, 字段比列表更全)
export interface XrefOem3Detail {
  id: number
  productId: number
  productName1: string | null
  oemBrand: string | null
  oemNo3: string | null
  oem2: string | null
  sortOrder: number
  machineType: string | null
  isPublished: boolean
  isDiscontinued: boolean
  mr1: string | null
  rowVersion: number
}

//   POST /items 新增请求体
export interface XrefOem3CreatePayload {
  productId: number
  oemBrand: string
  oemNo3: string
  oem2?: string | null
  machineType?: string | null
  isPublished: boolean
}

//   PUT /items/{id} 编辑请求体 (含 rowVersion 乐观锁令牌)
export interface XrefOem3UpdatePayload {
  oemNo3: string
  machineType: string | null
  isPublished: boolean
  rowVersion: number
}

//   GET /?oemBrand=BOSCH 分页返回 (含 total/page/pageSize/totalPages 元数据)
export interface XrefOem3Page {
  oemBrand: string
  brandSortOrder: number | null
  items: XrefOem3Item[]
  total: number
  page: number
  pageSize: number
  totalPages: number
}

// ===== V2 Task 2.3.5: 同 MR.1 其他 OEM 3 列表 (前台详情页推荐区块) =====
export interface SiblingOem3Item {
  oemBrand: string | null
  oemNo3: string | null
  oem2: string | null
  sortOrder: number
  machineType: string | null
  brandSortOrder: number | null  // null 表示品牌已软删除, 排末尾
}

// ===== V2 Task 3.3.4: 产品图片 (含 oemNo3 / imageRole 分层字段) =====
export interface ProductImageV2 {
  id: number
  productId: number
  slot: number  // primary=1, detail=2-6
  imageKey: string
  imageUrl: string
  sizeBytes: number | null
  contentType: string | null
  width: number | null
  height: number | null
  isPrimary: boolean
  uploadedAt: string
  uploadedBy: string | null
  oemNo3: string | null  // V2: 主图关联的 OEM 3 (detail 为 null)
  imageRole: string  // V2: "primary" / "detail"
  showDimension: boolean  // V2(2026-08-24): 是否叠加尺寸标注线
}

// ===== Day 11 改进 1: 自动生成的 Request DTO (re-export) =====
// WHY: 手工 types.ts 历史遗漏 38 个 Request/Reorder/Input DTO,
//   导致前端调用 dictApi.machines.create() 等接口时参数无类型保护 (BUG B 根因).
//   现从 generated-types.ts re-export, 与后端 Swagger 契约保持自动同步.
//   重名的 interface (如 EtlTriggerRequest) 保留手工版 (含精确字面量类型,
//   如 mode: 'full-load' | 'insert-only' | 'upsert', 比生成的 string 更严格).
//   开发者新增 DTO 时, 优先在 generated-types.ts 检查是否已自动生成.
export type {
  CancelRequest,
  CompareRequest,
  EngineCreateRequest,
  EngineReorderItem,
  EngineReorderRequest,
  EngineUpdateRequest,
  ImportRequest,
  MachineAppInput,
  MachineCreateRequest,
  MachineReorderItem,
  MachineReorderRequest,
  MachineUpdateRequest,
  MediaCreateRequest,
  MediaReorderItem,
  MediaReorderRequest,
  MediaUpdateRequest,
  OemBrandCreateRequest,
  OemBrandReorderItem,
  OemBrandReorderRequest,
  OemBrandUpdateRequest,
  OemNo3CreateRequest,
  OemNo3ReorderItem,
  OemNo3ReorderRequest,
  OemNo3UpdateRequest,
  ProductFormDto,
  ProductName1CreateRequest,
  ProductName1ReorderItem,
  ProductName1ReorderRequest,
  ProductName1UpdateRequest,
  ProductName2CreateRequest,
  ProductName2ReorderItem,
  ProductName2ReorderRequest,
  ProductName2UpdateRequest,
  TypeCreateRequest,
  TypeReorderItem,
  TypeReorderRequest,
  TypeUpdateRequest,
  XrefInput
} from './generated-types'


// ===== SiteContent: 站点内容 (about/contact/news/站点名/logo) =====
export interface SiteContent {
  'site.name'?: string | null
  'site.logo_url'?: string | null
  'site.about'?: string | null
  'site.contact'?: string | null
  'site.news'?: string | null  // JSON 数组 [{id,title,body,publishedAt}]
}

export interface NewsItem {
  id: string
  title: string
  body: string
  publishedAt: string
}

// V25: 孤儿机型记录 (product_id=NULL, 待客户手动关联到产品)
export interface OrphanApp {
  id: number
  machineBrand?: string | null
  machineModel?: string | null
  modelName?: string | null
  machineCategory?: string | null
  createdAt: string
}

export interface OrphanAppPage {
  total: number
  page: number
  pageSize: number
  items: OrphanApp[]
}

export interface LinkOrphanRequest {
  productId: number
}

// ===== 正式 OEM 目录导入 (staging -> clean -> catalog，ADR #68) =====
export type OemImportKind = 'specs' | 'oem-numbers' | 'applications'

export interface OemImportUpload {
  uploadId: string
  kind: OemImportKind
  fileName: string
  sizeBytes: number
}

export interface OemImportStageSource {
  sourceKind: string
  sourceRows: number
  stagedRows: number
  duplicateRows: number
  blankOemRows: number
  issueRows: number
}

export interface OemImportStage {
  batchId: number
  sources: OemImportStageSource[]
  totalIssues: number
}

export interface OemImportClean {
  batchId: number
  status: string
  productSpecsRows: number
  productSpecConflictRows: number
  oemNumbersRows: number
  oemNumbersMergedRows: number
  applicationsRows: number
}

export interface OemImportPublish {
  batchId: number
  status: string
  oemProductRows: number
  crossReferenceRows: number
  machineApplicationRows: number
}

export interface OemImportJobFile {
  kind: OemImportKind
  fileName: string
  sizeBytes: number
}

export interface OemImportJob {
  jobId: string
  status: 'queued' | 'running' | 'succeeded' | 'failed'
  currentStep: string | null
  createdAt: string
  startedAt: string | null
  finishedAt: string | null
  error: string | null
  batchId: number | null
  stage: OemImportStage | null
  clean: OemImportClean | null
  publish: OemImportPublish | null
  files: OemImportJobFile[]
}

export interface OemImportJobRequest {
  specsUploadId: string
  oemNumbersUploadId: string
  applicationsUploadId: string
}
