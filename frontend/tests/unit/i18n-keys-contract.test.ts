import { describe, expect, it } from 'vitest'
import { existsSync, readdirSync, readFileSync } from 'node:fs'
import { join, relative } from 'node:path'
import zhCN from '@/i18n/locales/zh-CN'
import enUS from '@/i18n/locales/en-US'
import { ERROR_CODE_I18N } from '@/utils/http'

/**
 * i18n 契约守卫：组件里静态写的 t('a.b.c') 必须在两语言字典里真实存在。
 *
 * 设计要点（避免历史误报）：
 *  1. 字典用运行时 import 拿真实对象，递归收集叶子路径 —— 不自己解析 TS 源码缩进/内联对象。
 *  2. 只扫描 t()/safeT()/$t() 的纯字符串字面量，含 ${} 的模板字符串与拼接一律跳过
 *     （动态错误码是合法降级路径，不能当成缺失）。
 *  3. 双向校验 zh/en 叶子集合，防止一碗水端不平。
 */

const SRC_DIR = join(process.cwd(), 'src')

function walk(dir: string, out: string[] = []): string[] {
  for (const entry of readdirSync(dir, { withFileTypes: true })) {
    const full = join(dir, entry.name)
    if (entry.isDirectory()) walk(full, out)
    else if (/\.(vue|ts|tsx)$/.test(entry.name)) out.push(full)
  }
  return out
}

/** 递归收集叶子 key 的完整点路径（对象容器本身不算叶子） */
function leafPaths(obj: unknown, prefix = '', out = new Set<string>()): Set<string> {
  if (!obj || typeof obj !== 'object' || Array.isArray(obj)) return out
  for (const [key, value] of Object.entries(obj as Record<string, unknown>)) {
    const path = prefix ? `${prefix}.${key}` : key
    if (value && typeof value === 'object' && !Array.isArray(value)) leafPaths(value, path, out)
    else out.add(path)
  }
  return out
}

/** 纯字面量调用：t('x') / t("x", ...) / safeT('x') / $t('x')；动态模板与拼接不匹配 */
const STATIC_T_CALL = /\b(?:safeT|\$t|t)\(\s*(['"])([A-Za-z0-9_.\-]+)\1\s*[,)]/g

function collectUsedKeys(): Map<string, string[]> {
  const used = new Map<string, string[]>()
  for (const file of walk(SRC_DIR)) {
    const source = readFileSync(file, 'utf-8')
    for (const match of source.matchAll(STATIC_T_CALL)) {
      const key = match[2]
      if (!used.has(key)) used.set(key, [])
      used.get(key)!.push(relative(SRC_DIR, file).replace(/\\/g, '/'))
    }
  }
  return used
}

const zhKeys = leafPaths(zhCN)
const enKeys = leafPaths(enUS)
const usedKeys = collectUsedKeys()
const format = (keys: string[]) => keys.slice(0, 20).join(', ') + (keys.length > 20 ? ` …(+${keys.length - 20})` : '')

describe('i18n 字典契约', () => {
  it('zh-CN 与 en-US 的叶子 key 集合完全一致', () => {
    const zhOnly = [...zhKeys].filter((k) => !enKeys.has(k)).sort()
    const enOnly = [...enKeys].filter((k) => !zhKeys.has(k)).sort()
    expect({ zhOnly, enOnly }, `zh 独有: ${format(zhOnly)}; en 独有: ${format(enOnly)}`)
      .toEqual({ zhOnly: [], enOnly: [] })
  })

  it('组件中静态引用的 t() key 必须在两语言字典都有定义', () => {
    const missing = [...usedKeys.keys()]
      .filter((k) => !zhKeys.has(k) || !enKeys.has(k))
      .map((k) => `${k} ← ${format(usedKeys.get(k)!)}`)
      .sort()
    expect(missing, `缺失 ${missing.length} 个: ${format(missing)}`).toEqual([])
  })

  it('白名单删除按钮文案不得回退成原始 i18n key', () => {
    const key = 'admin.xrefreorder.remove_brand'
    for (const [locale, dict] of [['zh-CN', zhKeys], ['en-US', enKeys]] as const) {
      expect(dict.has(key), `${locale} 缺失 ${key}`).toBe(true)
    }
    const value = (zhCN as Record<string, any>).admin.xrefreorder.remove_brand
    expect(value).toBeTruthy()
    expect(value).not.toBe(key)
    expect(value).not.toContain('xrefreorder')
  })
})

/**
 * 错误码跨端契约：后端可能返回的 errorCode 必须在前端有文案。
 *
 * WHY: 动态 key 是 `common.error.${errorCode}`, 静态扫描抓不到; 后端新增一个码而前端漏加,
 *      用户只能看到 HTTP 状态兜底 ("请求失败 (400)"), 丢失具体原因。
 *      这里直接读 C# 常量定义, 把"漏加码"变成 CI 红灯。
 */
describe('错误码跨端契约', () => {
  const dictCodes = new Set(
    [...zhKeys].filter((k) => k.startsWith('common.error.')).map((k) => k.slice('common.error.'.length))
  )
  const problemFactory = join(process.cwd(), '../backend/src/SakuraFilter.Api/Services/ProblemDetailsFactory.cs')

  it('静态映射表 ERROR_CODE_I18N 与 zh 字典 common.error 键集合一致', () => {
    expect([...Object.keys(ERROR_CODE_I18N)].sort(), '两边必须同步增删, 否则英文环境会掉回中文兜底')
      .toEqual([...dictCodes].sort())
  })

  it.skipIf(!existsSync(problemFactory))('后端 ProblemDetailsFactory 的错误码在前端都有文案', () => {
    const cs = readFileSync(problemFactory, 'utf-8')
    const backendCodes = new Set(
      [...cs.matchAll(/(?:public|private)\s+const\s+string\s+\w+\s*=\s*"([A-Z][A-Z0-9_]+)"/g)].map((m) => m[1])
    )
    expect(backendCodes.size, '未解析到后端错误码, 正则可能已失效').toBeGreaterThan(10)
    const missing = [...backendCodes].filter((c) => !dictCodes.has(c) && !(c in ERROR_CODE_I18N)).sort()
    expect(missing, `后端有但前端无文案: ${missing.join(', ')}`).toEqual([])
  })
})
