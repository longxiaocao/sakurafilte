import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

describe('产品管理路由契约', () => {
  it('产品管理使用原产品管理界面，OEM目录单独使用目录界面', () => {
    const router = fs.readFileSync(path.resolve(__dirname, '../../src/router/index.ts'), 'utf8')
    const productRoute = router.slice(router.indexOf("path: '/admin/products'"), router.indexOf("path: '/admin/products/new'"))
    const catalogRoute = router.slice(router.indexOf("path: '/admin/oem-catalog'"), router.indexOf("path: '/admin/oem-quality'"))

    expect(productRoute).toContain("import('@/views/admin/AdminProductsView.vue')")
    expect(productRoute).not.toContain('AdminOemCatalogView.vue')
    expect(catalogRoute).toContain("import('@/views/admin/AdminOemCatalogView.vue')")
    const view = fs.readFileSync(path.resolve(__dirname, '../../src/views/admin/AdminProductsView.vue'), 'utf8')
    expect(view).toContain('oemCatalogApi.productManagement')
    expect(view).toContain('oemCatalogApi.productManagementTypeahead')
    expect(view).toContain('MR.1')
    expect(view).not.toContain('adminProductApi.discontinue')
    expect(view).toContain('row.isCatalog')
    expect(view).not.toContain('advSuggest(')
    expect(view).toContain("row.oem2 || '—'")
  })
})
