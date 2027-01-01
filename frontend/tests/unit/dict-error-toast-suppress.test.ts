import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

const read = (rel: string) => fs.readFileSync(path.resolve(__dirname, '../..', rel), 'utf8')

describe('字典写操作抑制拦截器通用 toast（2027-01-01 客户行程实测 D6）', () => {
  const api = read('src/api/index.ts')

  it('8 个字典 section 的增删改/恢复/排序/机型启停请求全部携带 suppressErrorToast（本地已有具体提示）', () => {
    const lines = api.split('\n').filter((l) =>
      /http\.(post|put|delete)\(.*\/admin\/dict\//.test(l) &&
      !/\/(import|import-xlsx|refresh-families)/.test(l)
    )
    // 8 section × (create + update + delete + restore + reorder) = 40, 机型启停 +1
    expect(lines.length).toBe(41)
    for (const line of lines) {
      expect(line, `缺少 suppressErrorToast: ${line.trim()}`).toContain('suppressErrorToast: true')
    }
  })

  it('useDictManager 保存失败时本地展示后端具体 detail（拦截器抑制后的唯一提示来源）', () => {
    const mgr = read('src/composables/useDictManager.ts')
    const save = mgr.slice(mgr.indexOf('async function saveDialog'), mgr.indexOf('async function softDelete'))
    expect(save).toContain("e?.response?.data?.detail")
    expect(save).toContain('createdRow')
  })

  it('品牌编辑弹窗标题 i18n 键在 zh/en 均存在且视图引用一致（D7: 不可显示原始键）', () => {
    const view = read('src/views/admin/AdminOemBrandsView.vue')
    const keyMatch = view.match(/dialog-title-edit-key="([^"]+)"/)
    expect(keyMatch).toBeTruthy()
    const key = keyMatch![1]
    const leaf = key.split('.').pop()!
    for (const locale of ['zh-CN', 'en-US']) {
      const src = read(`src/i18n/locales/${locale}.ts`)
      expect(src, `${locale} 缺少 ${leaf} 标题`).toMatch(new RegExp(`${leaf}\\s*:`))
    }
    expect(key).toBe('admin.oembrandsview.title.edit_oem_brand')
  })
})
