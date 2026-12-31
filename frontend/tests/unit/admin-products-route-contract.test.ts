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
    const api = fs.readFileSync(path.resolve(__dirname, '../../src/api/index.ts'), 'utf8')
    expect(view).toContain('oemCatalogApi.productManagement')
    expect(view).toContain('oemCatalogApi.productManagementTypeahead')
    expect(api).toContain("/products/override/")
    expect(view).toContain('MR.1')
    expect(view).not.toContain('adminProductApi.discontinue')
    expect(view).toContain('row.isCatalog')
    for (const field of [
      'productName2', 'machineBrand', 'machineModel', 'modelName', 'engineBrand', 'engineType', 'mediaName', 'mediaModel', 'sealingMaterial', 'efficiency1', 'd7Thread', 'd8Thread',
    ]) {
      expect(view, `高级筛选应保留可输入的 ${field} 字段`).toContain(`v-model="advFilter.${field}"`)
    }
    expect(view).toContain("row.oem2 || '—'")
    expect(view).toContain('OEM NO 1')
    expect(view).toContain("{{ row.mr1 || '—' }}")
    expect(view).not.toContain('<el-table-column prop="id"')
    expect(view).not.toContain('OEM 目录只读')
    expect(view).toContain("t('common.view')")
    expect(view).toContain('viewCatalogProduct(row)')
    // ADR #69：旧产品表单路由已退役，非目录行只提示只读，不再跳旧编辑路由
    expect(view).not.toContain("router.push(`/admin/products/${row.id}/edit`)")
    expect(view).toContain("t('admin.productsview.string.legacy_product_readonly')")
    expect(view).toContain('oemCatalogApi.updateOverride')
    expect(view).toContain('catalog-edit-drawer')
    expect(view).toContain('catalog-edit-tabs')
    expect(view).toContain('oemCatalogApi.listImages')
    expect(view).toContain('oemCatalogApi.uploadImage')
    expect(view).toContain('oemCatalogApi.removeImage')
    expect(api).toContain("/admin/oem-catalog/products/images/${encodeURIComponent(oemNo1)}")
    expect(view).toContain('overrideRowVersion')
    // MR.1 单独编辑入口：必须走 setMr1 映射端点，不混入覆盖值表单
    expect(view).toContain('oemCatalogApi.setMr1')
    expect(view).toContain('catalog-edit-mr1-input')
    expect(view).toContain('catalog-edit-mr1-save')
    expect(view).toContain("t('admin.productsview.string.mr1_edit_hint')")
    expect(view).not.toContain('mr1_readonly')
    for (const field of ['d7Thread', 'd8Thread', 'media', 'mediaModel']) {
      expect(view, `${field} should be visible by default`).toContain(`prop="${field}"`)
      expect(view, `${field} must not depend on the all-columns toggle`).not.toContain(`v-if="showAllColumns" prop="${field}"`)
    }
    // 主表列顺序检查限定在 :data="expandedItems" 主表格内（按品牌↔号码逐配对展开），
    // 避免与新增的批量逐行明细表列重名干扰
    const mainTableStart = view.indexOf(':data="expandedItems"')
    const mainTable = view.slice(mainTableStart, view.indexOf('</el-table>', mainTableStart))
    const columnOrder = [
      'label="OEM Brand"', 'label="OEM NO 1"', 'label="MR.1"', 'label="OEM NO 3"', 'label="OEM 2"',
      ':label="t(\'common.action.type\')"', 'label="H1"', 'label="H2"', 'label="H3"', 'label="H4"',
      'label="D1"', 'label="D2"', 'label="D3"', 'label="D4"', 'label="D7"', 'label="D8"',
      'label="Media"', 'label="MediaModel"'
    ]
    let lastColumnIndex = -1
    for (const column of columnOrder) {
      const currentColumnIndex = mainTable.indexOf(column)
      expect(currentColumnIndex, `列表列顺序应包含 ${column}`).toBeGreaterThan(lastColumnIndex)
      lastColumnIndex = currentColumnIndex
    }
    // 尺寸列统一走格式化函数：有值带 mm 单位，无值显示 '—'，不留空白单元格
    for (const field of ['d1Mm', 'd2Mm', 'd3Mm', 'd4Mm', 'h1Mm', 'h2Mm', 'h3Mm', 'h4Mm']) {
      expect(mainTable, `${field} 应使用尺寸格式化`).toContain(`formatDimensionMm(row.${field})`)
    }
    for (const field of ['d7Thread', 'd8Thread', 'media', 'mediaModel']) {
      expect(mainTable, `${field} 无值时应显示明确空状态`).toContain(`row.${field} || '—'`)
    }
  })

  it('高级筛选：联想统一、应用保活、清空重置', () => {
    // 覆盖: AC-5/AC-6/AC-7 高级筛选交互
    const view = fs.readFileSync(path.resolve(__dirname, '../../src/views/admin/AdminProductsView.vue'), 'utf8')
    const suggestFields = [
      'productName1', 'productName2', 'oemBrand', 'oemNo3', 'media', 'mediaModel', 'sealingMaterial',
      'efficiency1', 'd7Thread', 'd8Thread', 'machineBrand', 'machineModel', 'modelName', 'engineBrand', 'engineType'
    ]
    for (const field of suggestFields) {
      expect(view, `${field} 应走统一联想入口`).toContain(`catalogSuggest('${field}')`)
    }
    expect(view).toContain(':fetch-suggestions="suggestOemNo1"')
    // 联想请求统一 debounce，避免逐字符触发
    expect(view).toContain(':debounce="300"')

    const applyBlock = view.slice(view.indexOf('function applyAdv'), view.indexOf('function newProduct'))
    expect(applyBlock).not.toContain('drawerOpen.value = false')

    const clearBlock = view.slice(view.indexOf('function clearFilters'), view.indexOf('function newProduct'))
    expect(clearBlock).toContain('clearAdminProductListState()')
    expect(clearBlock).toContain('catalogOemNo3.value = \'\'')
    expect(clearBlock).toContain('page.value = 1')
    expect(view).toContain('data-testid="admin-filter-clear"')
    expect(view).toContain('data-testid="admin-filter-apply"')
    // 后端返回的可读错误优先展示
    expect(view).toContain('e?.response?.data?.detail')
    expect(view).toContain('watch(advFilter')
    expect(view).toContain('admin-products-advanced-filter-compact')
  })

  it('OEM 目录批量对比必须走目录编号，而不是旧 products id', () => {
    const view = fs.readFileSync(path.resolve(__dirname, '../../src/views/admin/AdminProductsView.vue'), 'utf8')
    const api = fs.readFileSync(path.resolve(__dirname, '../../src/api/index.ts'), 'utf8')
    const compareView = fs.readFileSync(path.resolve(__dirname, '../../src/views/admin/AdminOemCatalogCompareView.vue'), 'utf8')
    const router = fs.readFileSync(path.resolve(__dirname, '../../src/router/index.ts'), 'utf8')
    expect(view).not.toContain('batchCompareUnavailable')
    expect(router).toContain("path: '/admin/oem-compare'")
    expect(compareView).toContain('oemCatalogApi.compare')
    expect(view).toContain('oemNoDisplay')
    expect(api).toContain("/admin/oem-catalog/products/compare")
  })

  it('OEM 目录编辑：单表单跨分区、MR.1 不写入、失败与并发可恢复', () => {
    // 覆盖: 阶段 5 目录编辑器与图片服务收口
    const view = fs.readFileSync(path.resolve(__dirname, '../../src/views/admin/AdminProductsView.vue'), 'utf8')

    // 分区共享同一份表单对象；切换标签不重建草稿，避免未保存输入丢失
    const formDefinition = view.slice(view.indexOf('const catalogEditForm'), view.indexOf('const catalogEditImages'))
    expect(formDefinition).not.toContain('mr1')
    expect(view).not.toContain('@tab-change')
    for (const field of ['productName1', 'media', 'mediaModel', 'remark']) {
      expect(view).toContain(`v-model="catalogEditForm.${field}"`)
    }
    // 尺寸分区用同一表单对象的动态键渲染，切换分区不产生第二份草稿
    expect(view).toContain('v-model="catalogEditForm[key]"')

    // 目录编辑/覆盖值保存只能走 oemCatalogApi，绝不回落到旧 products 端点
    const editBlock = view.slice(view.indexOf('async function editProduct'), view.indexOf('async function viewHistory'))
    expect(editBlock).toContain('oemCatalogApi.detail')
    expect(editBlock).toContain('await loadCatalogImages()')
    expect(editBlock).toContain('oemCatalogApi.updateOverride')
    expect(editBlock).not.toContain('adminProductApi')

    // 并发冲突有独立提示，且不关闭抽屉（可重新打开恢复）；保存按钮有 loading
    //   注: 文案已 i18n 化, 断言 key 而非中文 (字典完整性由 i18n-keys-contract.test.ts 兜底)
    expect(view).toContain('CATALOG_OVERRIDE_CONFLICT')
    expect(view).toContain("t('admin.productsview.string.cat_override_conflict')")
    expect(view).toContain(':loading="catalogEditSaving"')
    expect(view).toContain(':loading="catalogEditImageSaving"')
    expect(view).toContain(':disabled="catalogEditImageSaving"')

    // 图片写操作后刷新列表，失败时保留可重试状态
    const uploadBlock = view.slice(view.indexOf('async function uploadCatalogImage'), view.indexOf('async function removeCatalogImage'))
    expect(uploadBlock).toContain('await loadCatalogImages()')
    expect(uploadBlock).toContain('finally')
    expect(uploadBlock).toContain('catalogEditImageSaving.value = false')
    const removeBlock = view.slice(view.indexOf('async function removeCatalogImage'), view.indexOf('async function editProduct'))
    expect(removeBlock).toContain('await loadCatalogImages()')
  })
})
