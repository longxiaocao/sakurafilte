import { describe, it, expect, afterEach } from 'vitest'
import { resolveBatchRenderLimit, DEFAULT_BATCH_RENDER_LIMIT } from '@/config/runtime'

describe('resolveBatchRenderLimit', () => {
  afterEach(() => {
    delete (window as any).__SAKURA_CONFIG__
  })

  it('默认上限为 1000', () => {
    expect(DEFAULT_BATCH_RENDER_LIMIT).toBe(1000)
    expect(resolveBatchRenderLimit()).toBe(1000)
  })

  it('运行时配置优先于构建变量', () => {
    ;(window as any).__SAKURA_CONFIG__ = { batchRenderLimit: 500 }
    expect(resolveBatchRenderLimit()).toBe(500)
  })

  it('支持字符串数字并向下取整', () => {
    ;(window as any).__SAKURA_CONFIG__ = { batchRenderLimit: '250.9' }
    expect(resolveBatchRenderLimit()).toBe(250)
  })

  it('非法值回退默认 1000', () => {
    for (const bad of [0, -1, 'abc', null, undefined, NaN]) {
      ;(window as any).__SAKURA_CONFIG__ = { batchRenderLimit: bad as any }
      expect(resolveBatchRenderLimit()).toBe(1000)
    }
  })
})
