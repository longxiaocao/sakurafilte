/**
 * ADR #73: 前端错误提示语言感知守卫
 *
 * 测试目标:
 *   1. HTTP 状态码兜底文案在 en-US 下返回英文, 不含任何 CJK 字符
 *   2. zh-CN 下状态码文案与 ERROR_CODE_MAP 中文快照逐字一致 (防两处漂移)
 *   3. en-US 字典 common.httpError 命名空间整体无 CJK
 *   4. 两语言 common.httpError 键集合完全一致
 *   5. http.ts 内不得出现「直接传给 ElMessage / notifyError 的中文字面量」
 *      (safeT/safeTWithParams 的第二参是 i18n 未就绪时的兜底, 允许含中文)
 *
 * WHY 需要守卫:
 *   - 页面级 CJK 审计 (i18n-cjk-leak-audit.spec.ts) 只扫正文, 扫不到 toast 文本,
 *     因此「英文模式弹出中文错误提示」这一类缺陷不会让任何现有 CI 变红。
 *   - ADR #73 把状态码兜底从硬编码中文改为 i18n 优先后, 若有人后续再加回硬编码,
 *     必须由本守卫拦下, 否则缺陷会静默回归。
 */
import { describe, it, expect, afterAll } from 'vitest'
import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import i18n from '@/i18n'
import zhCN from '@/i18n/locales/zh-CN'
import enUS from '@/i18n/locales/en-US'
import {
  ERROR_CODE_MAP,
  resolveErrorMessage,
  resolveHttpStatusMessage,
  resolveRequestFailedMessage
} from '@/utils/http'

const CJK = /[\u4e00-\u9fff]/
const httpErrorSrc = readFileSync(join(process.cwd(), 'src/utils/http.ts'), 'utf-8')

/** 递归收集叶子 key 的点路径 (与 i18n-keys-contract.test.ts 同法) */
function leafPaths(obj: unknown, prefix = '', out = new Set<string>()): Set<string> {
  if (!obj || typeof obj !== 'object' || Array.isArray(obj)) return out
  for (const [key, value] of Object.entries(obj as Record<string, unknown>)) {
    const path = prefix ? `${prefix}.${key}` : key
    if (value && typeof value === 'object' && !Array.isArray(value)) leafPaths(value, path, out)
    else out.add(path)
  }
  return out
}

const zhHttpError = (zhCN as any).common.httpError as Record<string, string>
const enHttpError = (enUS as any).common.httpError as Record<string, string>

afterAll(() => {
  // 还原默认 locale, 避免影响同文件后续用例
  i18n.global.locale.value = 'zh-CN'
})

describe('ADR #73 状态码兜底的语言感知', () => {
  it('en-US 下状态码兜底返回英文, 不含 CJK', () => {
    i18n.global.locale.value = 'en-US'
    for (const status of Object.keys(ERROR_CODE_MAP).map(Number)) {
      const msg = resolveHttpStatusMessage(status)
      expect(msg, `status ${status} 兜底为空`).toBeTruthy()
      expect(msg, `status ${status} 在 en-US 下仍含中文: ${msg}`).not.toMatch(CJK)
    }
  })

  it('zh-CN 下状态码兜底与 ERROR_CODE_MAP 中文快照逐字一致 (防漂移)', () => {
    i18n.global.locale.value = 'zh-CN'
    for (const [status, zh] of Object.entries(ERROR_CODE_MAP)) {
      expect(resolveHttpStatusMessage(Number(status)), `status ${status} 两处文案不一致`)
        .toBe(zh)
      expect(zhHttpError[`status_${status}`], `zh 字典缺 status_${status}`)
        .toBe(zh)
    }
  })

  it('未登记的状态码返回空字符串 (交由 data.title / fallback 兜底)', () => {
    i18n.global.locale.value = 'zh-CN'
    expect(resolveHttpStatusMessage(418)).toBe('')
    expect(resolveHttpStatusMessage(undefined)).toBe('')
  })

  it('resolveRequestFailedMessage 跟随当前语言', () => {
    i18n.global.locale.value = 'en-US'
    const en = resolveRequestFailedMessage(404)
    expect(en).not.toMatch(CJK)
    expect(en).toContain('404')

    i18n.global.locale.value = 'zh-CN'
    expect(resolveRequestFailedMessage(404)).toBe('请求失败 (404)')
    // status 未知时不得出现 "请求失败 (undefined)" 这类未插值原文
    expect(resolveRequestFailedMessage(undefined)).toBe('请求失败')
  })

  it('resolveErrorMessage 在 en-US 下无 errorCode 的 4xx 返回英文', () => {
    i18n.global.locale.value = 'en-US'
    const msg = resolveErrorMessage(undefined, 404, undefined, resolveRequestFailedMessage(404))
    expect(msg).not.toMatch(CJK)
    expect(msg).toBeTruthy()

    const msg403 = resolveErrorMessage(undefined, 403, undefined, resolveRequestFailedMessage(403))
    expect(msg403).not.toMatch(CJK)
  })

  it('resolveErrorMessage 在 en-US 下带 errorCode 的 4xx 返回英文', () => {
    i18n.global.locale.value = 'en-US'
    const msg = resolveErrorMessage('ERR_AUTH_FAILED', 401, undefined, resolveRequestFailedMessage(401))
    expect(msg).not.toMatch(CJK)
    expect(msg).toBeTruthy()
  })
})

describe('ADR #73 httpError 字典契约', () => {
  it('两语言 common.httpError 键集合完全一致', () => {
    const zhKeys = [...leafPaths(zhCN)].filter((k) => k.startsWith('common.httpError.')).sort()
    const enKeys = [...leafPaths(enUS)].filter((k) => k.startsWith('common.httpError.')).sort()
    expect(zhKeys.length, 'zh 字典缺 common.httpError 命名空间').toBeGreaterThan(0)
    expect(enKeys, 'en-US 缺 common.httpError 键').toEqual(zhKeys)
  })

  it('en-US 的 httpError 文案整体不含 CJK', () => {
    for (const [key, msg] of Object.entries(enHttpError)) {
      expect(typeof msg, `${key} 非字符串`).toBe('string')
      expect(msg.trim().length, `${key} 为空`).toBeGreaterThan(0)
      expect(msg, `en-US 的 ${key} 含中文: ${msg}`).not.toMatch(CJK)
    }
  })

  it('zh-CN 的 httpError 文案整体含中文 (证明不是占位英文)', () => {
    for (const [key, msg] of Object.entries(zhHttpError)) {
      expect(msg, `zh-CN 的 ${key} 缺中文: ${msg}`).toMatch(CJK)
    }
  })

  it('httpError 必含拦截器内部提示所需的所有键', () => {
    const required = [
      'status_400', 'status_401', 'status_403', 'status_404',
      'status_409', 'status_422', 'status_429',
      'server_busy', 'network_failed', 'network_unknown',
      'rate_limited', 'request_failed', 'request_failed_generic'
    ]
    for (const key of required) {
      expect(zhHttpError, `zh 字典缺 ${key}`).toHaveProperty(key)
      expect(enHttpError, `en 字典缺 ${key}`).toHaveProperty(key)
    }
  })

  it('参数化文案含 vue-i18n 具名插值占位符', () => {
    expect(zhHttpError.server_busy).toContain('{status}')
    expect(zhHttpError.network_unknown).toContain('{message}')
    expect(zhHttpError.rate_limited).toContain('{seconds}')
    expect(zhHttpError.request_failed).toContain('{status}')
  })
})

describe('ADR #73 http.ts 源码硬编码守卫', () => {
  /**
   * 扫描「直接把中文字面量传给 ElMessage / notifyError」的调用。
   * 形参是表达式 (如 safeT(...)、i18n.global.t(...)) 的调用不在此列 ——
   * 它们的第一个参数是 i18n key, 第二参数才是兜底语料。
   */
  function findHardcodedChineseCalls(src: string): string[] {
    const hits: string[] = []
    const callRe = /\b(?:ElMessage\.(?:error|warning|success|info)|notifyError)\s*\(\s*([`'\"])/g
    let m: RegExpExecArray | null
    while ((m = callRe.exec(src)) !== null) {
      // 取该字面量的完整片段用于报错
      const quote = m[1]
      const rest = src.slice(m.index)
      const endIdx = rest.indexOf(quote, quote.length)
      const literal = rest.slice(0, endIdx > 0 ? endIdx : 120)
      if (CJK.test(literal)) {
        hits.push(`${m[0]}...${literal.replace(/\s+/g, ' ').slice(0, 90)}`)
      }
    }
    return hits
  }

  it('http.ts 内不得直接把中文字面量传给 toast/notifyError', () => {
    const hits = findHardcodedChineseCalls(httpErrorSrc)
    expect(hits, `发现 ${hits.length} 处硬编码中文提示:\n${hits.join('\n')}`).toEqual([])
  })

  it('http.ts 的状态码兜底必须经由 i18n (resolveHttpStatusMessage)', () => {
    // 旧实现直接返回 ERROR_CODE_MAP[status]; 改造后必须先查 i18n 字典
    expect(httpErrorSrc).toContain('resolveHttpStatusMessage')
    expect(httpErrorSrc).toContain('common.httpError.status_')
    // ERROR_CODE_MAP 降级为「中文快照兜底」, 不再是运行时唯一来源
    const mapIdx = httpErrorSrc.indexOf('export const ERROR_CODE_MAP')
    expect(mapIdx).toBeGreaterThan(-1)
    expect(httpErrorSrc.slice(mapIdx, mapIdx + 400)).toContain('ERROR_CODE_MAP')
  })
})
