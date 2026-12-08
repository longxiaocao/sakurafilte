import { createI18n } from 'vue-i18n'
import zhCN from '@/i18n/locales/zh-CN'

/**
 * 组件测试专用 i18n：注入真实 zh-CN 字典。
 * WHY: 空 messages 会让 t('pub.xxx') 回落成 key 本身, 基于中文文案的断言全部失效。
 */
export function createTestI18n() {
  return createI18n({
    legacy: false,
    locale: 'zh-CN',
    messages: { 'zh-CN': zhCN, zh: zhCN, en: zhCN },
  })
}
