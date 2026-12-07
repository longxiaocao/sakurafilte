import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

const readSrc = (relativePath: string) =>
  fs.readFileSync(path.resolve(__dirname, '../../src', relativePath), 'utf8')
const readRepo = (relativePath: string) =>
  fs.readFileSync(path.resolve(__dirname, '../../../', relativePath), 'utf8')

// 迁移 060 引入的两个缺失原因 —— 与 catalog.unclassified_reason_of 的返回值一一对应。
// WHY 只有两个: 原因必须直接对应一种补录动作, 多一个"未知原因"就等于没诊断。
const REASONS = ['name_missing', 'name_generic']

describe('待裁决产品的缺失原因契约 (迁移 060)', () => {
  it('后端原因取值与前端枚举完全一致', () => {
    const api = readSrc('api/index.ts')
    for (const r of REASONS) {
      expect(api).toContain(`'${r}'`)
    }
    // 后端 CHECK 约束必须只允许这两个值, 否则前端枚举会漏渲染
    const sql = readRepo('backend/migrations/060_product_type_evidence.sql')
    const check = sql.slice(sql.indexOf('chk_oem_products_unclassified_reason'))
    for (const r of REASONS) expect(check).toContain(`'${r}'`)
  })

  it('后台待裁决表展示原因 / 源表行号, 并可按行补录', () => {
    const view = readSrc('views/admin/AdminTypesView.vue')

    // 原因标签: 缺人为红色、缺品类为橙色, 让人一眼分出紧急度
    expect(view).toContain('unclassified-reason')
    const labelStart = view.indexOf('const REASON_LABEL')
    const label = view.slice(labelStart, view.indexOf('}', labelStart))
    for (const r of REASONS) expect(label).toContain(`${r}:`)

    // 源表行号是"可执行性"的载体: 没有它, 清单只能罗列问题, 补录方仍要全表反查
    expect(view).toContain('源表行号')
    expect(view).toContain('row.sourceRow')
    expect(readSrc('api/index.ts')).toContain('sourceRow')
  })

  it('缺口原因分布与导出入口都在面板上', () => {
    const view = readSrc('views/admin/AdminTypesView.vue')
    expect(view).toContain('unclassified-reason-summary')
    expect(view).toContain('unclassified-export')

    const api = readSrc('api/index.ts')
    expect(api).toContain('/admin/dict/types/unclassified/export')
    expect(api).toContain('unclassifiedExport')
  })

  it('面板文案不得再断言"竞品编号混入"', () => {
    // 回归守卫: 该归因已被源文件 + 生产库交叉验证推翻(见迁移 060 头部),
    //   一旦回到文案里, 下一个人就会按错误判据去删目录记录。
    const view = readSrc('views/admin/AdminTypesView.vue')
    expect(view).not.toContain('竞品自有编号被当成产品建档')
    expect(view).not.toContain('多数为竞品')
    // 正确的归因必须写明: 类型证据为零
    expect(view).toContain('类型证据为零')
  })
})

describe('补录后收敛路径契约 (迁移 061)', () => {
  it('面板提供重跑入口, 且调用的是写权限接口', () => {
    const view = readSrc('views/admin/AdminTypesView.vue')
    // WHY: 派生函数 061 之前只在迁移里被调用过, 补录完没有收敛路径,
    //   待裁决队列只能等下一次发版才下降
    expect(view).toContain('refresh-families')
    expect(view).toContain('onRefreshFamilies')
    expect(readSrc('api/index.ts')).toContain("http.post('/admin/dict/types/refresh-families')")
  })

  it('ETL 发布链路上也接了派生, 导入即归类', () => {
    const publish = readRepo('backend/src/SakuraFilter.Etl/Staging/OemCatalogPublishService.cs')
    expect(publish).toContain('SELECT catalog.refresh_product_families();')
  })
})
