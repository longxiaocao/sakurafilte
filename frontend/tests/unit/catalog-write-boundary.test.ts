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

  it('客户可达的后台产品管理页全部走 catalog 写接口，不反向写 public', () => {
    // 主列表查看/编辑抽屉、批量结果快捷添加、目录图片均读/写 catalog
    expect(adminView).toContain('oemCatalogApi.detail(')
    expect(adminView).toContain('oemCatalogApi.updateOverride(')
    expect(adminView).toContain('oemCatalogApi.uploadImage(')
    expect(adminView).not.toContain('adminProductApi.create(')
    expect(adminView).not.toContain('adminProductApi.update(')
    expect(adminView).not.toContain('adminProductApi.remove(')
  })

  it('嵌入模式快捷添加写 catalog；非嵌入旧版表单保留兼容（Perf/E2E 靶子）', () => {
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
})
