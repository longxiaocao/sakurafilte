/**
 * ADR #76: 对比 store 业务 toast 的语言感知守卫
 *
 * 测试目标:
 *   1. compare.toast 命名空间在 en-US 下整体无 CJK
 *   2. zh-CN 下 compare.toast 12 个键齐全, 与 en-US 键集合完全一致
 *   3. 含占位符的文案在两种语言下都必须真的被插值 —— 不得出现空占位残留
 *      (如 "Added to comparison (/)")
 *   4. useCompareStore.ts 内不得出现「直接传给 ElMessage.* 的中文字面量」
 *      (t/tWithParams 的第二参是 i18n 未就绪时的兜底, 允许含中文)
 *   5. 源码级守卫: 禁止把「带占位符的字符串」当作 t() 的第二参传给 vue-i18n
 *      (vue-i18n 9 会把第二参当具名插值上下文, 占位符被替换成空串)
 *
 * WHY 需要守卫:
 *   - 页面级 CJK 审计 (i18n-cjk-leak-audit.spec.ts) 只扫正文, 扫不到 toast 文本,
 *     因此「英文模式弹出中文 toast」不会让任何现有 CI 变红。
 *   - ADR #76 实施时实测发现: vue-i18n 9 的 t(key, '含 {占位符} 的字符串')
 *     会把该字符串当作具名插值上下文, 导致占位符被替换为空 ——
 *     "Added to comparison ({n}/{max})" 变成 "Added to comparison (/)"。
 *     这类缺陷必须由守卫钉死, 否则任何「用字符串兜底 + 事后 replace」的写法都会静默丢占位符。
 */
import { describe, it, expect, afterAll } from 'vitest'
import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import i18n from '@/i18n'
import zhCN from '@/i18n/locales/zh-CN'
import enUS from '@/i18n/locales/en-US'

const CJK = /[\u4e00-\u9fff]/
const storeSrc = readFileSync(join(process.cwd(), 'src/composables/useCompareStore.ts'), 'utf-8')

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

const zhToast = (zhCN as any).compare.toast as Record<string, string>
const enToast = (enUS as any).compare.toast as Record<string, string>

/** compare.toast 的 12 个必需键 */
const REQUIRED_KEYS = [
  'load_failed',
  'catalog_load_failed',
  'already_added',
  'max_reached',
  'added',
  'missing_oem_no1',
  'catalog_already_added',
  'catalog_max_reached',
  'catalog_added',
  'cleared',
  'pick_first',
  'pick_catalog_first'
] as const

afterAll(() => {
  i18n.global.locale.value = 'zh-CN'
})

describe('ADR #76: compare.toast 字典完整性', () => {
  it('zh-CN 下 12 个必需键齐全', () => {
    for (const key of REQUIRED_KEYS) {
      expect(typeof zhToast?.[key]).toBe('string')
      expect(zhToast[key].length).toBeGreaterThan(0)
    }
  })

  it('两语言 compare.toast 键集合完全一致', () => {
    const zh = leafPaths(zhToast)
    const en = leafPaths(enToast)
    expect([...zh].sort()).toEqual([...en].sort())
    expect(zh.size).toBe(REQUIRED_KEYS.length)
  })

  it('en-US 下 compare.toast 整体不含 CJK', () => {
    for (const [key, value] of Object.entries(enToast)) {
      expect(CJK.test(value), `en-US compare.toast.${key} 含中文: ${value}`).toBe(false)
    }
  })

  it('zh-CN 下 compare.toast 整体含中文', () => {
    for (const [key, value] of Object.entries(zhToast)) {
      expect(CJK.test(value), `zh-CN compare.toast.${key} 应含中文`).toBe(true)
    }
  })
})

describe('ADR #76: 占位符插值行为', () => {
  it('zh-CN 下带占位符的文案插值后不残留 {占位符}', () => {
    i18n.global.locale.value = 'zh-CN'
    const rendered = [
      i18n.global.t('compare.toast.added', { n: 2, max: 6 }),
      i18n.global.t('compare.toast.catalog_added', { n: 1, max: 6 }),
      i18n.global.t('compare.toast.max_reached', { max: 6 }),
      i18n.global.t('compare.toast.catalog_max_reached', { max: 6 })
    ]
    for (const text of rendered) {
      expect(text).not.toMatch(/\{[a-z_]+\}/i)
      expect(text).not.toContain('(/')
      expect(text).not.toContain('( )')
    }
    expect(rendered[0]).toContain('2/6')
    expect(rendered[1]).toContain('1/6')
  })

  it('en-US 下带占位符的文案插值后不残留 {占位符}', () => {
    i18n.global.locale.value = 'en-US'
    const rendered = [
      i18n.global.t('compare.toast.added', { n: 3, max: 6 }),
      i18n.global.t('compare.toast.catalog_added', { n: 4, max: 6 }),
      i18n.global.t('compare.toast.max_reached', { max: 6 }),
      i18n.global.t('compare.toast.catalog_max_reached', { max: 6 })
    ]
    for (const text of rendered) {
      expect(text).not.toMatch(/\{[a-z_]+\}/i)
      expect(text).not.toContain('(/')
    }
    expect(rendered[0]).toContain('3/6')
    expect(rendered[1]).toContain('4/6')
    expect(CJK.test(rendered.join(''))).toBe(false)
  })

  it('vue-i18n 把 t() 第二参当插值上下文 —— 传字符串会丢占位符 (回归防线)', () => {
    // WHY 这条用例看起来「反直觉」: 它固化的是 vue-i18n 9 的真实行为。
    //   t(key, '含 {n} 的字符串') 会把字符串当具名插值上下文, 占位符被替换成空串。
    //   本仓库必须改用 t(key, { n }) 或自建 tWithParams, 否则文案会出现 "(/)"。
    i18n.global.locale.value = 'en-US'
    const bad = i18n.global.t('compare.toast.added', '已加入对比 ({n}/{max})') as string
    expect(bad).toContain('(/)')
    expect(bad).not.toContain('{n}')
  })
})

describe('ADR #76: useCompareStore 源码级守卫', () => {
  it('不得把中文字面量直接作为 ElMessage.* 的第一个实参', () => {
    // 剥离注释后再扫: WHY 注释会引用中文原文 (如 "已加入对比"), 那是说明不是文案。
    const codeOnly = storeSrc
      .split('\n')
      .map((line) => line.replace(/\/\/.*$/, ''))
      .join('\n')
    const callRe = /\bElMessage\.(?:error|warning|success|info)\s*\(\s*([`'"(])/g
    const hits: string[] = []
    let m: RegExpExecArray | null
    while ((m = callRe.exec(codeOnly)) !== null) {
      const literal = codeOnly.slice(m.index, m.index + 120)
      // 允许 t()/tWithParams() 作为第一个实参 (其内部含中文兜底属允许范围)
      if (/ElMessage\.\w+\(\s*(?:t|tWithParams)\s*\(/.test(literal)) continue
      if (CJK.test(literal)) hits.push(literal.replace(/\s+/g, ' ').slice(0, 100))
    }
    expect(hits, `useCompareStore.ts 存在硬编码中文 toast:\n${hits.join('\n')}`).toEqual([])
  })

  it('不得用「字符串兜底 + 事后 replace」处理带占位符的文案', () => {
    // WHY: 事后 replace 链式写法一旦漏改字典键就会静默显示占位符原文;
    //   统一走 tWithParams(key, params, fallback), 由实现保证占位符被替换。
    const chained = storeSrc.match(/\.replace\(\s*'\{/g) ?? []
    expect(chained, 'useCompareStore.ts 不应出现链式 replace 占位符').toEqual([])
  })

  it('所有含占位符的 toast 必须走 tWithParams', () => {
    const placeholderCalls = storeSrc.match(/t\(\s*'compare\.toast\.[a-z_]+'\s*,\s*'[^']*\{/g) ?? []
    expect(
      placeholderCalls,
      `以下调用把带占位符的字符串当第二参传给 t(), 会丢占位符:\n${placeholderCalls.join('\n')}`
    ).toEqual([])
  })

  it('store 内必须以 i18n.global.t 取文案 (而非 useI18n)', () => {
    expect(storeSrc).toContain("import i18n from '@/i18n'")
    // 剥离行注释后再匹配: WHY 注释里会解释 "为什么不用 useI18n()",
    // 那段说明文本不应被误判为真实调用。
    const codeOnly = storeSrc
      .split('\n')
      .map((line) => line.replace(/\/\/.*$/, ''))
      .join('\n')
    expect(codeOnly).not.toMatch(/useI18n\s*\(/)
  })
})
