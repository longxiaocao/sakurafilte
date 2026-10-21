import type { AdminSearchRequest } from '@/api/types'

const STORAGE_KEY = 'sakura_admin_product_list_return_state'

export interface AdminProductListState {
  filter: AdminSearchRequest
  page: number
  pageSize: number
  drawerOpen: boolean
  catalogOemNo3: string
}

export function saveAdminProductListState(state: AdminProductListState): void {
  try {
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify(state))
  } catch {
    // WHY: 浏览器禁用或配额耗尽时，列表导航仍应正常工作，只是无法恢复上下文。
  }
}

export function consumeAdminProductListState(): AdminProductListState | null {
  try {
    const raw = sessionStorage.getItem(STORAGE_KEY)
    if (!raw) return null
    sessionStorage.removeItem(STORAGE_KEY)
    const state = JSON.parse(raw) as AdminProductListState
    if (!state || typeof state !== 'object' || !state.filter || typeof state.filter !== 'object') return null
    return {
      filter: state.filter,
      page: Number.isInteger(state.page) && state.page > 0 ? state.page : 1,
      pageSize: Number.isInteger(state.pageSize) && state.pageSize > 0 ? state.pageSize : 50,
      drawerOpen: Boolean(state.drawerOpen),
      catalogOemNo3: typeof state.catalogOemNo3 === 'string' ? state.catalogOemNo3 : ''
    }
  } catch {
    return null
  }
}

// 清空筛选时一并丢弃待恢复的返回上下文，避免之后进入列表又套用旧条件。
export function clearAdminProductListState(): void {
  try {
    sessionStorage.removeItem(STORAGE_KEY)
  } catch {
    // WHY: 存储不可用时清空本就无副作用，保持与写入一致的静默降级。
  }
}
