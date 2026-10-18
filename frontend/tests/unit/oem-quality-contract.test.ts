import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

const root = path.resolve(__dirname, '../..')

describe('OEM 数据质量后台页面契约', () => {
  it('注册质量页面路由并提供两个只读质量查询', () => {
    const router = fs.readFileSync(path.join(root, 'src/router/index.ts'), 'utf8')
    const api = fs.readFileSync(path.join(root, 'src/api/index.ts'), 'utf8')
    const view = fs.readFileSync(path.join(root, 'src/views/admin/AdminOemQualityView.vue'), 'utf8')

    expect(router).toContain("path: '/admin/oem-quality'")
    expect(api).toContain("'/admin/oem-catalog/quality/conflicts'")
    expect(api).toContain("'/admin/oem-catalog/quality/missing-oem'")
    expect(view).toContain('规格冲突')
    expect(view).toContain('缺失 OEM NO 1')
  })
})
