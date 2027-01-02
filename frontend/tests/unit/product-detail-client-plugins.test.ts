import { describe, it, expect } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

/**
 * SSR 详情页客户端入口回归守卫 (ADR #104)
 * WHY: GalleryApp/CompareApp/InquiryApp 都在 setup() 中调用 useI18n()，InquiryApp 还依赖
 *   Element Plus 组件；独立入口若忘记安装插件，三个交互模块会在运行时抛 SyntaxError 并渲染为空。
 *   组件单测默认注入 test-i18n 插件，无法暴露这个装配缺失，因此直接守住入口装配契约。
 */
describe('product-detail-client SSR 入口装配契约', () => {
  const src = fs.readFileSync(
    path.resolve(__dirname, '../../src/product-detail-client.ts'),
    'utf-8'
  )

  it('创建独立 Vue 应用时必须安装 i18n 插件', () => {
    expect(src).toMatch(/import\s+i18n\s+from\s+['"]@\/i18n['"]/)
    expect(src).toContain('app.use(i18n)')
  })

  it('创建独立 Vue 应用时必须安装 Element Plus 插件', () => {
    expect(src).toMatch(/import\s+ElementPlus\s+from\s+['"]element-plus['"]/)
    expect(src).toContain('app.use(ElementPlus)')
  })
})
