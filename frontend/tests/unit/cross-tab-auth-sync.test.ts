import { beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'

// 隔离 api 依赖 (避免拉起 http/i18n 全链路)
vi.mock('@/api', () => ({
  authApi: {
    me: vi.fn().mockResolvedValue({ username: 'admin', role: 'admin' }),
    refresh: vi.fn(),
    login: vi.fn(),
    logout: vi.fn()
  }
}))

import { useAdminAuthStore } from '@/composables/useAdminAuth'

const STORAGE_KEY = 'sakura_admin_auth'

function dispatchStorage(key: string, newValue: string | null) {
  // storage 事件只对「其他标签页」触发, 测试里手动派发同一事件
  window.dispatchEvent(new StorageEvent('storage', { key, newValue, oldValue: null, storageArea: window.localStorage }))
}

describe('跨标签页登录态同步（2027-01-01 客户行程实测 T4）', () => {
  beforeEach(() => {
    setActivePinia(createPinia())
    localStorage.clear()
  })

  it('其他标签页登出（localStorage 移除）→ 本标签页登录态同步失效，不能再写入', async () => {
    const store = useAdminAuthStore()
    store.setAuth({ accessToken: 'token-a', refreshToken: 'refresh-a', user: { username: 'admin', role: 'admin' } as any, expiresIn: 1800 })
    expect(store.isAuthenticated()).toBe(true)

    dispatchStorage(STORAGE_KEY, null)

    expect(store.token).toBe('')
    expect(store.refreshToken).toBe('')
    expect(store.isAuthenticated()).toBe(false)
  })

  it('其他标签页登录/续期 → 本标签页采用同一会话', () => {
    const store = useAdminAuthStore()
    const payload = {
      token: 'token-b',
      refreshToken: 'refresh-b',
      user: { username: 'admin', role: 'admin' },
      expiresAt: Date.now() + 30 * 60 * 1000
    }
    dispatchStorage(STORAGE_KEY, JSON.stringify(payload))

    expect(store.token).toBe('token-b')
    expect(store.refreshToken).toBe('refresh-b')
    expect(store.isAuthenticated()).toBe(true)
  })

  it('无关 key 的 storage 事件不影响本页登录态', () => {
    const store = useAdminAuthStore()
    store.setAuth({ accessToken: 'token-c', refreshToken: 'refresh-c', user: { username: 'admin', role: 'admin' } as any, expiresIn: 1800 })

    dispatchStorage('some_other_key', null)

    expect(store.token).toBe('token-c')
    expect(store.isAuthenticated()).toBe(true)
  })
})
