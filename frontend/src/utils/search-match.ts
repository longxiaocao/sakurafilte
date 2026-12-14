// 搜索命中依据 (2026-12-14 用户体验修复)
//
// WHY:
//   客户按 PIUSI 搜索时，结果卡片只显示产品名，命中的 PIUSI 只藏在详情页底部的
//   “替代 OEM” 表格里 → 客户判定「这站没收录 PIUSI」，直接离开，不会往下滚。
//   搜索结果必须能回答一句话：**「你为什么给我看这条」**。
//
// 设计原则:
//   - 产品身份（Product Name / Type）回答“这是什么”，命中依据回答“你为什么看到它”，
//     两者分开表达，不把命中的品牌塞进标题（同一产品被 7 个品牌搜到会让标题漂移）。
//   - 归一化口径与后端 PublicOemCatalogEndpoints.NormalizeLoose 完全一致：
//       列值 / 输入值都去掉一切非字母数字并小写后再比较。
//     与 SQL 的 regexp_replace(lower(col),'[^[:alnum:]]','','g') LIKE '%'||@param||'%' 等价。
//     口径不一致会让“联想有、搜索无”这类问题反复出现。
//   - 后端已回填 matches（/api/public/oem-catalog/search）；本地匹配只用于
//     详情页（后端不接收查询上下文）和旧 API 降级模式。

export interface SearchMatch {
  /** 与 8 字段搜索框 key 同名；命中产品名时为 productName1 / oemNo1 */
  field: string
  label: string
  /** 命中列的原值，保留大小写与符号，供客户逐字核对 */
  value: string
  /** 客户输入的原始文本 */
  query: string
}

export interface SearchQueryContext {
  q?: string
  oemBrand?: string
  oemNo3?: string
  machineBrand?: string
  machineModel?: string
  modelName?: string
  engineBrand?: string
  engineType?: string
}

/** 上下文里参与匹配的字段（顺序即展示优先级） */
const CONTEXT_FIELDS: ReadonlyArray<{ key: keyof SearchQueryContext; label: string }> = [
  { key: 'oemBrand', label: 'OEM Brand' },
  { key: 'oemNo3', label: 'OEM 3' },
  { key: 'machineBrand', label: 'Machine Brand' },
  { key: 'machineModel', label: 'Machine Model' },
  { key: 'modelName', label: 'Model Name' },
  { key: 'engineBrand', label: 'Engine Brand' },
  { key: 'engineType', label: 'Engine Type' }
]

const CROSS_FIELDS = [
  { key: 'oemBrand', label: 'OEM Brand' },
  { key: 'oemNo3', label: 'OEM 3' }
] as const

const MACHINE_FIELDS = [
  { key: 'machineBrand', label: 'Machine Brand' },
  { key: 'machineModel', label: 'Machine Model' },
  { key: 'modelName', label: 'Model Name' },
  { key: 'engineBrand', label: 'Engine Brand' },
  { key: 'engineType', label: 'Engine Type' }
] as const

/**
 * 与后端同口径归一化：去空格/连字符/点号等一切非字母数字并小写。
 * 中文等 Unicode 字母数字保留（与 PG [:alnum:]、C# char.IsLetterOrDigit 一致）。
 */
export function normalizeLoose(value?: string | null): string {
  if (!value) return ''
  return value.toLowerCase().replace(/[^\p{L}\p{N}]/gu, '')
}

function readString(source: Record<string, unknown>, key: string): string | undefined {
  const raw = source[key]
  if (typeof raw === 'string') {
    const trimmed = raw.trim()
    return trimmed.length > 0 ? trimmed : undefined
  }
  if (Array.isArray(raw)) {
    // vue-router 允许 query 同名多值，取第一个非空（_=1&q= 这类空值要跳过）
    for (const item of raw) {
      const value = readString({ value: item }, 'value')
      if (value) return value
    }
    return undefined
  }
  return undefined
}

/** 从路由 query 提取搜索上下文（只保留非空值） */
export function normalizeQueryContext(raw?: Record<string, unknown> | null): SearchQueryContext {
  const context: SearchQueryContext = {}
  if (!raw) return context
  const q = readString(raw, 'q')
  if (q) context.q = q
  for (const field of CONTEXT_FIELDS) {
    const value = readString(raw, field.key)
    if (value) context[field.key] = value
  }
  return context
}

/** 上下文是否为空 —— 空上下文不应渲染任何“命中”提示 */
export function hasQueryContext(context?: SearchQueryContext | null): boolean {
  if (!context) return false
  return Boolean(context.q) || CONTEXT_FIELDS.some(field => Boolean(context[field.key]))
}

/** 人类可读的查询描述：优先全局关键词，否则列出字段筛选 */
export function describeQueryContext(context?: SearchQueryContext | null): string {
  if (!context) return ''
  if (context.q) return context.q
  return CONTEXT_FIELDS
    .filter(field => Boolean(context[field.key]))
    .map(field => `${field.label}: ${context[field.key]}`)
    .join(' · ')
}

/** 命中判定：字段筛选为包含匹配，语义与后端 LIKE '%param%' 一致 */
function matchesField(column: string | null | undefined, expected: string | undefined): boolean {
  const needle = normalizeLoose(expected)
  if (!needle) return false
  return normalizeLoose(column).includes(needle)
}

/**
 * 单条交叉引用是否被本次查询命中。
 * 显式字段（OEM Brand / OEM 3）优先，其次全局关键词。
 */
export function matchCrossReference(
  context: SearchQueryContext | null | undefined,
  target: { oemBrand?: string | null; oemNo3?: string | null }
): SearchMatch | null {
  if (!context) return null
  for (const field of CROSS_FIELDS) {
    const expected = context[field.key]
    if (!matchesField(target[field.key], expected)) continue
    return { field: field.key, label: field.label, value: String(target[field.key]), query: expected ?? '' }
  }
  if (context.q) {
    for (const field of CROSS_FIELDS) {
      if (!matchesField(target[field.key], context.q)) continue
      return { field: field.key, label: field.label, value: String(target[field.key]), query: context.q }
    }
  }
  return null
}

/** 单条机型应用是否被本次查询命中（机型/发动机/关键词） */
export function matchMachineApplication(
  context: SearchQueryContext | null | undefined,
  target: Partial<Record<(typeof MACHINE_FIELDS)[number]['key'], string | null | undefined>>
): SearchMatch | null {
  if (!context) return null
  for (const field of MACHINE_FIELDS) {
    const expected = context[field.key]
    if (!matchesField(target[field.key], expected)) continue
    return { field: field.key, label: field.label, value: String(target[field.key]), query: expected ?? '' }
  }
  if (context.q) {
    for (const field of MACHINE_FIELDS) {
      if (!matchesField(target[field.key], context.q)) continue
      return { field: field.key, label: field.label, value: String(target[field.key]), query: context.q }
    }
  }
  return null
}

interface LocalMatchMachine {
  machineBrand?: string | null
  machineModel?: string | null
  modelName?: string | null
  engineBrand?: string | null
  engineType?: string | null
}

interface LocalMatchSource {
  oemNo1Display?: string | null
  productName1?: string | null
  oemList?: ReadonlyArray<{ oemBrand?: string | null; oemNo3?: string | null }> | null
  machineList?: ReadonlyArray<LocalMatchMachine> | null
}

/**
 * 本地兜底：后端未回填 matches 时（旧 API 降级 / 历史缓存）按同一规则现算。
 * 返回最多 3 条，与后端 BuildMatches 同序：字段筛选 → 全局关键词。
 */
export function collectLocalMatches(
  context: SearchQueryContext | null | undefined,
  hit: LocalMatchSource
): SearchMatch[] {
  if (!hasQueryContext(context)) return []
  const matches: SearchMatch[] = []
  const push = (match: SearchMatch | null) => {
    if (!match || matches.length >= 3) return
    if (matches.some(item => item.field === match.field && item.value === match.value)) return
    matches.push(match)
  }

  for (const field of CROSS_FIELDS) {
    const expected = context![field.key]
    if (!expected) continue
    for (const cross of hit.oemList ?? []) {
      if (!matchesField(cross[field.key], expected)) continue
      push({ field: field.key, label: field.label, value: String(cross[field.key]), query: expected })
    }
  }

  for (const field of MACHINE_FIELDS) {
    const expected = context![field.key]
    if (!expected) continue
    for (const machine of hit.machineList ?? []) {
      if (!matchesField(machine[field.key] as string | null, expected)) continue
      push({ field: field.key, label: field.label, value: String(machine[field.key]), query: expected })
    }
  }

  if (context!.q) {
    if (matchesField(hit.oemNo1Display, context!.q)) {
      push({ field: 'oemNo1', label: 'OEM NO.1', value: String(hit.oemNo1Display), query: context!.q })
    }
    if (matchesField(hit.productName1, context!.q)) {
      push({ field: 'productName1', label: 'Product Name 1', value: String(hit.productName1), query: context!.q })
    }
    for (const cross of hit.oemList ?? []) {
      push(matchCrossReference({ q: context!.q }, cross))
    }
    for (const machine of hit.machineList ?? []) {
      for (const field of MACHINE_FIELDS) {
        if (!matchesField(machine[field.key] as string | null, context!.q)) continue
        push({ field: field.key, label: field.label, value: String(machine[field.key]), query: context!.q })
      }
    }
  }
  return matches
}

/**
 * 跳详情页时携带的 query 参数 —— 只放非空值，避免 URL 噪音。
 * 详情页据此回显“你的查询命中本条交叉引用”，并且刷新/分享后仍可复现。
 */
export function toQueryParams(context: SearchQueryContext | null | undefined): Record<string, string> {
  if (!context) return {}
  const params: Record<string, string> = {}
  if (context.q) params.q = context.q
  for (const field of CONTEXT_FIELDS) {
    const value = context[field.key]
    if (value) params[field.key] = value
  }
  return params
}
