/**
 * P2 收口守卫: DictManagerLayout / AdminAlertsView 的 toast 模板前后缀不得中英混排
 *
 * WHY: 这两处原先以 `已${t('admin.usersview.string.active')} 规则 ${rule.type}` 和
 *   `${t('dict.bulk.import_done')}: 新增 ${...}, 更新 ${...}` 拼接，en-US 下会呈现
 *   "Import done: 新增 3, 更新 2" 之类的混排。整句改为双语键 + 具名插值后，
 *   用本测试钉死键完整性与插值行为（页面级 CJK 审计只扫正文，扫不到 toast）。
 */
import { describe, it, expect } from 'vitest'
import { readFileSync } from 'node:fs'
import { join } from 'node:path'
import i18n from '@/i18n'
import zhCN from '@/i18n/locales/zh-CN'
import enUS from '@/i18n/locales/en-US'

const CJK = /[\u4e00-\u9fff]/
const KEYS = [
  'dict.bulk.import_done_detail',
  'admin.alertsview.rule_enabled',
  'admin.alertsview.rule_disabled'
] as const

const getByPath = (obj: any, path: string): string | undefined =>
  path.split('.').reduce((acc, k) => (acc ? acc[k] : undefined), obj)

/** 剥离 // 注释后再做源码级守卫，避免注释中的中文误报 */
const stripLineComments = (src: string): string =>
  src.split('\n').filter((line) => !/^\s*\/\//.test(line)).join('\n')

describe('admin toast i18n (P2 template affixes)', () => {
  it('双语键齐全且 en-US 不含 CJK', () => {
    for (const key of KEYS) {
      const zh = getByPath(zhCN, key)
      const en = getByPath(enUS, key)
      expect(typeof zh, `zh-CN ${key}`).toBe('string')
      expect(typeof en, `en-US ${key}`).toBe('string')
      expect(zh).toMatch(CJK)
      expect(en, `en-US ${key} must not contain CJK`).not.toMatch(CJK)
    }
  })

  it('en-US 下整句插值完整，无中文残留、无空占位', () => {
    i18n.global.locale.value = 'en-US'
    const detail = i18n.global.t('dict.bulk.import_done_detail', {
      created: 3, updated: 2, deleted: 1, skipped: 0
    }) as string
    expect(detail).toContain('Created 3')
    expect(detail).toContain('updated 2')
    expect(detail).toContain('deleted 1')
    expect(detail).toContain('skipped 0')
    expect(detail).not.toMatch(CJK)
    expect(detail).not.toContain('{')

    const enabled = i18n.global.t('admin.alertsview.rule_enabled', { type: 'etl_failure' }) as string
    const disabled = i18n.global.t('admin.alertsview.rule_disabled', { type: 'etl_failure' }) as string
    expect(enabled).toContain('etl_failure')
    expect(disabled).toContain('etl_failure')
    expect(enabled).not.toMatch(CJK)
    expect(disabled).not.toMatch(CJK)
  })

  it('zh-CN 下整句插值完整', () => {
    i18n.global.locale.value = 'zh-CN'
    const detail = i18n.global.t('dict.bulk.import_done_detail', {
      created: 3, updated: 2, deleted: 1, skipped: 0
    }) as string
    expect(detail).toContain('新增 3')
    expect(detail).toContain('更新 2')
    expect(detail).not.toContain('{')

    const enabled = i18n.global.t('admin.alertsview.rule_enabled', { type: 'ETL 失败' }) as string
    expect(enabled).toContain('已启用规则 ETL 失败')
    const disabled = i18n.global.t('admin.alertsview.rule_disabled', { type: 'ETL 失败' }) as string
    expect(disabled).toContain('已停用规则 ETL 失败')
  })

  it('源码不得再用中文模板前后缀拼接 t()', () => {
    const dictSrc = stripLineComments(
      readFileSync(join(process.cwd(), 'src/components/DictManagerLayout.vue'), 'utf-8')
    )
    const alertsSrc = stripLineComments(
      readFileSync(join(process.cwd(), 'src/views/admin/AdminAlertsView.vue'), 'utf-8')
    )
    expect(dictSrc).not.toMatch(/新增\s*\$\{res\.created\}/)
    expect(alertsSrc).not.toMatch(/已\$\{rule\.enabled/)
    expect(dictSrc).toContain("t('dict.bulk.import_done_detail'")
    expect(alertsSrc).toContain("'admin.alertsview.rule_enabled'")
  })
})
