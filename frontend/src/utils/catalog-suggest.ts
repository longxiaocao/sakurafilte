// 目录字段联想的统一入口：所有高级筛选项共用同一套门槛、取消与错误兜底。
// WHY: 各字段各自实现 debounce/取消时，快速输入会出现旧响应覆盖新建议；统一入口保证只有最后一次请求能写回。

export interface SuggestOption {
  value: string
}

export type SuggestFetch = (field: string, query: string, signal: AbortSignal) => Promise<string[]>

export interface CatalogSuggesterOptions {
  minSearchableChars?: number
  onError?: () => void
}

const SEARCHABLE_CHAR = /[\p{L}\p{N}]/u

// 与后端 NormalizeManagementSearch 对齐：只统计字母与数字，空格、斜杠、通配符不构成有效输入。
export function countSearchableChars(value: string): number {
  let count = 0
  for (const char of value) {
    if (SEARCHABLE_CHAR.test(char)) count += 1
  }
  return count
}

export function createCatalogSuggester(
  fetchItems: SuggestFetch,
  options: CatalogSuggesterOptions = {}
): (field: string) => (query: string, callback: (items: SuggestOption[]) => void) => Promise<void> {
  const minSearchableChars = options.minSearchableChars ?? 2
  const latestSequence = new Map<string, number>()
  const controllers = new Map<string, AbortController>()

  return (field: string) => async (rawQuery: string, callback: (items: SuggestOption[]) => void) => {
    const query = rawQuery.trim()
    if (countSearchableChars(query) < minSearchableChars) {
      callback([])
      return
    }

    controllers.get(field)?.abort()
    const controller = new AbortController()
    controllers.set(field, controller)
    const sequence = (latestSequence.get(field) ?? 0) + 1
    latestSequence.set(field, sequence)

    let request: Promise<string[]>
    try {
      request = fetchItems(field, query, controller.signal)
    } catch {
      callback([])
      options.onError?.()
      return
    }

    try {
      const items = await request
      if (latestSequence.get(field) === sequence) {
        callback(items.map((value) => ({ value })))
      }
    } catch {
      // 被新输入取消的请求不回调，也不提示错误，避免快速输入时连续弹出提示。
      if (controller.signal.aborted) return
      if (latestSequence.get(field) === sequence) {
        callback([])
        options.onError?.()
      }
    }
  }
}
