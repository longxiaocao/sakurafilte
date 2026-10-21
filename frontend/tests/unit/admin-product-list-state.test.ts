import { afterEach, describe, expect, it } from 'vitest'
import { clearAdminProductListState, consumeAdminProductListState, saveAdminProductListState } from '../../src/utils/admin-product-list-state'

describe('admin product list return state', () => {
  afterEach(() => sessionStorage.clear())

  it('restores the saved filters and pagination only once', () => {
    const state = {
      filter: { oem2: '6IOA 35/6', page: 1, pageSize: 50 },
      page: 3,
      pageSize: 25,
      drawerOpen: true,
      catalogOemNo3: 'HF-001'
    }

    saveAdminProductListState(state)

    expect(consumeAdminProductListState()).toEqual(state)
    expect(consumeAdminProductListState()).toBeNull()
  })

  it('ignores corrupt state and safely defaults invalid pagination', () => {
    sessionStorage.setItem('sakura_admin_product_list_return_state', '{broken')
    expect(consumeAdminProductListState()).toBeNull()

    sessionStorage.setItem('sakura_admin_product_list_return_state', JSON.stringify({
      filter: { oem2: 'SH56212' }, page: -1, pageSize: 0, drawerOpen: 0
    }))
    expect(consumeAdminProductListState()).toEqual({
      filter: { oem2: 'SH56212' }, page: 1, pageSize: 50, drawerOpen: false, catalogOemNo3: ''
    })
  })

  it('清空筛选时同时丢弃待恢复的返回上下文', () => {
    // 覆盖: AC-7 清空筛选后不得再把旧条件带回列表
    saveAdminProductListState({
      filter: { oem2: 'SH 56212', productName1: 'Hydraulic' },
      page: 3,
      pageSize: 25,
      drawerOpen: true,
      catalogOemNo3: 'HF-001'
    })

    clearAdminProductListState()

    expect(consumeAdminProductListState()).toBeNull()
  })
})
