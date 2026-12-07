import { describe, it, expect, beforeEach, vi, afterEach } from 'vitest'
import { installChunkRecovery } from '../../src/utils/chunkRecovery'

describe('chunkRecovery 部署后 chunk 失配自动恢复', () => {
  const RECOVERY_KEY = 'sakurafilter:chunk-recovery:v1'
  let reloadSpy: ReturnType<typeof vi.fn>
  let uninstall: (() => void) | null

  beforeEach(() => {
    sessionStorage.clear()
    vi.useFakeTimers()
    // jsdom 的 location.reload 不可直接 spy, 用替换 loc 的方式捕获
    reloadSpy = vi.fn()
    Object.defineProperty(window, 'location', {
      configurable: true,
      value: { ...window.location, reload: reloadSpy }
    })
  })

  afterEach(() => {
    uninstall?.()
    uninstall = null
    vi.useRealTimers()
    vi.restoreAllMocks()
  })

  function fireRejection(reason: unknown) {
    // jsdom 要求 PromiseRejectionEvent 提供 promise 字段
    const promise = Promise.reject(reason)
    promise.catch(() => {}) // 抑制未处理拒绝告警, 事件由我们手动派发
    const event = new PromiseRejectionEvent('unhandledrejection', {
      cancelable: true,
      reason,
      promise
    })
    window.dispatchEvent(event)
  }

  it('chunk 加载失败时触发一次 reload', () => {
    uninstall = installChunkRecovery()
    fireRejection(new TypeError('Failed to fetch dynamically imported module: https://localhost/assets/AggregateSearchView-OLD.js'))
    expect(reloadSpy).toHaveBeenCalledTimes(1)
    expect(sessionStorage.getItem(RECOVERY_KEY)).not.toBeNull()
  })

  it('非 chunk 错误不触发 reload', () => {
    uninstall = installChunkRecovery()
    fireRejection(new Error('网络请求失败'))
    expect(reloadSpy).not.toHaveBeenCalled()
  })

  it('冷却窗口内重复失败不二次 reload (防循环)', () => {
    uninstall = installChunkRecovery()
    fireRejection(new TypeError('Failed to fetch dynamically imported module'))
    fireRejection(new TypeError('Failed to fetch dynamically imported module'))
    expect(reloadSpy).toHaveBeenCalledTimes(1)
  })

  it('冷却窗口过期后允许再次 reload', () => {
    uninstall = installChunkRecovery()
    fireRejection(new TypeError('Loading chunk 8 failed.'))
    expect(reloadSpy).toHaveBeenCalledTimes(1)

    vi.setSystemTime(Date.now() + 31_000)
    fireRejection(new TypeError('Loading chunk 9 failed.'))
    expect(reloadSpy).toHaveBeenCalledTimes(2)
  })
})
