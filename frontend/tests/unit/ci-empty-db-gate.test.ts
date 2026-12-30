import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

const read = (relative: string) => fs.readFileSync(path.resolve(__dirname, '../..', relative), 'utf8')

// ADR #72 阶段 G: CI 空库 job 覆盖范围扩展的收口守卫
// WHY 需要守卫: "空库覆盖"是一个声明, 一旦有人删掉守卫步骤或把 spec 移出 CI,
//   声明就变成空话, 而 CI 不会报错 — 必须在仓库内用测试把声明钉死。
describe('CI 空库 job 覆盖范围 (ADR #72 阶段 G)', () => {
  const e2eYml = read('../.github/workflows/e2e.yml')
  const emptyDbSpec = read('tests/functional/empty-db.spec.ts')
  const decisions = read('../.ai/decisions.md')
  const gateDoc = read('../docs/ci-empty-db-gate.md')

  it('frontend-contract job 跑 smoke + ui-walkthrough + empty-db 三套空库规格', () => {
    const jobStart = e2eYml.indexOf('  frontend-contract:')
    expect(jobStart).toBeGreaterThan(-1)
    const job = e2eYml.slice(jobStart)

    expect(job).toContain('tests/functional/smoke.spec.ts')
    expect(job).toContain('tests/functional/ui-walkthrough.spec.ts')
    expect(job).toContain('tests/functional/empty-db.spec.ts')
    // 三套规格必须在同一次 playwright 调用里 (避免只跑其中一套就显示绿灯)
    const invocation = job.match(/npx playwright test[^\n]*/)?.[0] ?? ''
    expect(invocation).toContain('smoke.spec.ts')
    expect(invocation).toContain('ui-walkthrough.spec.ts')
    expect(invocation).toContain('empty-db.spec.ts')
  })

  it('空库守卫步骤存在: 5 张目录表必须为 0 行, 否则硬失败', () => {
    const jobStart = e2eYml.indexOf('  frontend-contract:')
    const job = e2eYml.slice(jobStart)
    const guardIdx = job.indexOf('Guard: assert catalog DB is empty')
    expect(guardIdx, '缺少空库守卫步骤').toBeGreaterThan(-1)
    const guard = job.slice(guardIdx, guardIdx + 2000)

    for (const tbl of [
      'public.products',
      'public.cross_references',
      'public.machine_applications',
      'catalog.oem_products',
      'catalog.oem_cross_references'
    ]) {
      expect(guard).toContain(tbl)
    }
    // 非 0 行必须 exit 1 (软警告等于没有守卫)
    expect(guard).toContain('exit 1')
    // 守卫必须排在 Playwright 之前, 否则用例跑在非空库上
    const pwIdx = job.indexOf('npx playwright test')
    expect(guardIdx).toBeLessThan(pwIdx)
  })

  it('empty-db 规格把 ADR #71 的退役事实钉住 (legacy 端点 404)', () => {
    expect(emptyDbSpec).toContain('/api/etl/status')
    expect(emptyDbSpec).toContain('/api/admin/etl/trigger')
    expect(emptyDbSpec).toContain('404')
    // 新端点契约: 401 (未授权) + 200 (带凭据)
    expect(emptyDbSpec).toContain('/api/admin/etl/reindex/status')
    expect(emptyDbSpec).toContain('401')
    // 空库数据面: total=0 / items 为空
    expect(emptyDbSpec).toContain('total')
    expect(emptyDbSpec).toContain('typeahead')
  })

  it('ADR #72 与空库门禁文档已归档', () => {
    expect(decisions).toContain('#72 阶段 G')
    expect(gateDoc).toContain('空库')
    expect(gateDoc).toContain('empty-db.spec.ts')
  })
})
