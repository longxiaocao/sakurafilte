import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

const read = (relative: string) => fs.readFileSync(path.resolve(__dirname, '../..', relative), 'utf8')

describe('catalog 单一真相源写边界（收口守卫）', () => {
  const adminView = read('src/views/admin/AdminProductsView.vue')
  const formView = read('src/views/admin/AdminProductFormView.vue')
  const api = read('src/api/index.ts')
  const manualCreate = read('../backend/src/SakuraFilter.Api/Endpoints/AdminOemCatalogEndpoints.cs')
  const migration064 = read('../backend/migrations/064_catalog_manual_products.sql')
  const migration065 = read('../backend/migrations/065_catalog_override_public_sync.sql')
  const guardScript = read('../scripts/check-catalog-public-consistency.sh')
  const httpUtil = read('src/utils/http.ts')

  it('客户可达的后台产品管理页全部走 catalog 写接口，不反向写 public', () => {
    // 主列表查看/编辑抽屉、批量结果快捷添加、目录图片均读/写 catalog
    expect(adminView).toContain('oemCatalogApi.detail(')
    expect(adminView).toContain('oemCatalogApi.updateOverride(')
    expect(adminView).toContain('oemCatalogApi.uploadImage(')
    expect(adminView).not.toContain('adminProductApi.create(')
    expect(adminView).not.toContain('adminProductApi.update(')
    expect(adminView).not.toContain('adminProductApi.remove(')
  })

  it('嵌入模式快捷添加写 catalog；非嵌入旧版表单保留兼容（待退役旧写入）', () => {
    expect(formView).toContain('props.embedded')
    expect(formView).toContain('await oemCatalogApi.create(payload, \'admin\')')
    expect(formView).toContain('await adminProductApi.create(payload, \'admin\')')
    expect(formView).toContain('await adminProductApi.update(productId.value!')
    // 以界面可见的 OEM 2 作为主锚点，避免改号后仍按原粘贴值落库
    expect(formView).toContain('oemNo1: form.oem2')
    expect(api).toContain("http.post('/admin/oem-catalog/products'")
  })

  it('catalog 侧所有写入口同事务同步 public 与 Meili 派生层', () => {
    expect(migration065).toContain('CREATE OR REPLACE FUNCTION catalog.apply_oem_product_override(')
    expect(migration065).toContain('UPDATE public.products p')
    expect(migration065).toContain('INSERT INTO public.search_index_pending')
    expect(migration065).toContain('p.mr_1 IS NULL AND catalog.normalize_oem_no1(COALESCE(p.oem_no_normalized, p.oem_no_display)) = v_oem_key')
    expect(manualCreate).toContain('catalog_manual_create')
    expect(migration064).toContain('__manual_admin__')
  })

  it('一致性巡检脚本只读，不含任何写语句', () => {
    expect(guardScript).toContain('set -euo pipefail')
    expect(guardScript).toContain('FROM catalog.oem_products')
    expect(guardScript).toContain('FROM public.products')
    expect(guardScript).not.toMatch(/\b(DELETE|UPDATE|INSERT|TRUNCATE|DROP|ALTER)\b/)
  })

  it('目录编辑抽屉全字段回填（防止覆盖值被清空）且快捷添加/覆盖保存 409 只弹一条提示', () => {
    // 抽屉提交全量 catalogEditForm，未回填的键会以 null 覆盖已有 override
    const editBlock = adminView.slice(adminView.indexOf('async function editProduct'), adminView.indexOf('async function viewHistory'))
    for (const field of ['productName1', 'type', 'oemBrand', 'oemNo3', 'oem2', 'mediaModel', 'sealingMaterial', 'efficiency1', 'efficiency2', 'remark']) {
      expect(editBlock, `打开目录编辑抽屉必须回填 ${field}`).toContain(`catalogEditForm.${field} = read(`)
    }
    expect(editBlock).toContain("['d1', 'd2', 'd3', 'd4', 'h1', 'h2', 'h3', 'h4', 'd7', 'd8', 'media']")
    expect(editBlock).toContain('catalogEditForm[key] = read(key)')
    // 409 静默：catalog 创建与覆盖保存都由调用方展示业务提示，不改动 legacy 乐观锁行为
    expect(api).toContain("http.post('/admin/oem-catalog/products'")
    expect(api).toContain('suppressConflictToast: true')
    expect(api).toMatch(/updateOverride\([\s\S]*?suppressConflictToast: true/)
    expect(httpUtil).toContain('suppressConflictToast?: boolean')
    expect(httpUtil).toContain('!(status === 409 && cfg?.suppressConflictToast)')
    expect(formView).toContain("ElMessage.error(t('admin.productformview.error.product_already_exists_please'))")
    expect(adminView).toContain("error?.response?.data?.code === 'CATALOG_OVERRIDE_CONFLICT'")
  })

  it('乐观锁靶子已迁至 catalog 覆盖 rowVersion，审计用例不再访问旧产品表单路由', () => {
    const stripComments = (source: string) => source.replace(/\/\*[\s\S]*?\*\//g, '').replace(/(^|[^:])\/\/.*$/gm, '$1')
    const lockSpec = read('tests/e2e/real-optimistic-lock.spec.ts')
    const lockCode = stripComments(lockSpec)
    // 靶子必须打 catalog 覆盖接口 + overrideRowVersion 冲突码，而不是旧 public.products xmin
    expect(lockSpec).toContain('/api/admin/oem-catalog/products/override/')
    expect(lockSpec).toContain('CATALOG_OVERRIDE_CONFLICT')
    expect(lockSpec).toContain('overrideRowVersion')
    expect(lockSpec).toContain('/api/admin/oem-catalog/products/images/')
    expect(lockCode).not.toContain('/api/admin/products/')
    expect(lockCode).not.toMatch(/\/admin\/products\/\$\{[^}]+\}\/edit/)

    // CI 审计用例只允许保留产品管理主列表路由 /admin/products
    const auditedSpecs = [
      'tests/functional/full-route-audit.spec.ts',
      'tests/functional/i18n-cjk-leak-audit.spec.ts',
      'tests/functional/interaction-audit.spec.ts',
      'tests/e2e/deep-flow.spec.ts',
    ]
    for (const spec of auditedSpecs) {
      const code = stripComments(read(spec))
      expect(code, `${spec} 仍访问旧产品表单路由`).not.toMatch(/\/admin\/products\/(?:new\b|\$\{[^}]+\}\/edit|\d+\/edit)/)
      expect(code, `${spec} 仍访问旧产品写接口`).not.toMatch(/\/api\/admin\/products\/(?!search\b|compare\b)/)
    }
  })
})
