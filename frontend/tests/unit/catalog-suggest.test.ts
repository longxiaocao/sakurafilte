import { describe, expect, it, vi } from 'vitest'
import { countSearchableChars, createCatalogSuggester } from '../../src/utils/catalog-suggest'

function deferred<T>() {
  let resolve!: (value: T) => void
  let reject!: (reason?: unknown) => void
  const promise = new Promise<T>((res, rej) => {
    resolve = res
    reject = rej
  })
  return { promise, resolve, reject }
}

describe('目录字段联想', () => {
  it('按字母与数字计数，空白与符号不触发请求', () => {
    // 覆盖: AC-5 特殊字符输入不触发联想请求
    expect(countSearchableChars('A / B')).toBe(2)
    expect(countSearchableChars('  %_/ - ')).toBe(0)
    expect(countSearchableChars('0H 56')).toBe(4)
  })

  it('有效字符不足 2 个时直接返回空建议且不发请求', async () => {
    const fetch = vi.fn()
    const suggest = createCatalogSuggester(fetch)
    const callback = vi.fn()

    await suggest('media')('A/', callback)

    expect(fetch).not.toHaveBeenCalled()
    expect(callback).toHaveBeenCalledWith([])
  })

  it('同一字段的旧请求被取消，过期响应不会覆盖新响应', async () => {
    // 覆盖: AC-5 快速输入时只保留最后一次联想结果
    const first = deferred<string[]>()
    const second = deferred<string[]>()
    const signals: AbortSignal[] = []
    const fetch = vi.fn((_field: string, _query: string, signal: AbortSignal) => {
      signals.push(signal)
      return signals.length === 1 ? first.promise : second.promise
    })
    const suggest = createCatalogSuggester(fetch)
    const firstCallback = vi.fn()
    const secondCallback = vi.fn()

    const runFirst = suggest('oemBrand')('MAN', firstCallback)
    const runSecond = suggest('oemBrand')('MANN', secondCallback)

    expect(signals[0].aborted).toBe(true)
    expect(signals[1].aborted).toBe(false)

    second.resolve(['MANN'])
    first.resolve(['MAN'])
    await Promise.all([runFirst, runSecond])

    expect(secondCallback).toHaveBeenCalledWith([{ value: 'MANN' }])
    expect(firstCallback).not.toHaveBeenCalled()
  })

  it('不同字段互不取消，可并行返回各自建议', async () => {
    const fetch = vi.fn((_field: string, _query: string) => Promise.resolve([_field]))
    const suggest = createCatalogSuggester(fetch)
    const brandCallback = vi.fn()
    const mediaCallback = vi.fn()

    await Promise.all([
      suggest('oemBrand')('MAN', brandCallback),
      suggest('media')('Glass', mediaCallback)
    ])

    expect(brandCallback).toHaveBeenCalledWith([{ value: 'oemBrand' }])
    expect(mediaCallback).toHaveBeenCalledWith([{ value: 'media' }])
  })

  it('请求失败时返回空建议并上报一次错误，输入框仍可继续手动筛选', async () => {
    // 覆盖: AC-5 联想失败不阻塞手输
    const onError = vi.fn()
    const fetch = vi.fn(() => Promise.reject(new Error('network')))
    const suggest = createCatalogSuggester(fetch, { onError })
    const callback = vi.fn()

    await suggest('mediaModel')('Paper', callback)

    expect(callback).toHaveBeenCalledWith([])
    expect(onError).toHaveBeenCalledTimes(1)
  })
})
