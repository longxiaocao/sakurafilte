import { afterEach, describe, expect, it } from 'vitest'
import { consumeAdminProductListState, saveAdminProductListState } from '../../src/utils/admin-product-list-state'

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
})
