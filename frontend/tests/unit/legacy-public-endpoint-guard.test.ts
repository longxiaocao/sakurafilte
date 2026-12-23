import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

const readSrc = (relativePath: string) =>
  fs.readFileSync(path.resolve(__dirname, '../../src', relativePath), 'utf8')
const readRepo = (relativePath: string) =>
  fs.readFileSync(path.resolve(__dirname, '../../../', relativePath), 'utf8')

/** 去掉行首 // 注释（保留行内字符串 URL 如 https://），只检查真实代码 */
const stripLineComments = (src: string) =>
  src.split('\n').filter((line) => !/^\s*\/\//.test(line)).join('\n')

/**
 * 遗留公开端点收敛守卫 (2026-12-23)
 *
 * 背景: MR.1 目录重构把前台主链路切到 /api/public/oem-catalog/*, 但旧端点体系同时承担
 *   「Perf Regression 门禁压测靶子」「Meili 故障转移验证」「公开 API 契约」三项职责,
 *   不能关闭。收敛策略 = 保留 + 标注 + 防回连, 本测试把 docs/api-contract.md §3.0 的
 *   三条规则锁进 CI (ci.yml 的 vitest run tests/unit/), 防止:
 *     a) 前台主路径误回连遗留聚合/联想端点 (12-07 曾把 machineName 加错端点);
 *     b) 遗留端点被静默删除, 打断每日 Perf 门禁与多个 E2E;
 *     c) api-contract.md 的收敛标注回退。
 */
describe('遗留公开端点收敛守卫', () => {
  it('前台主路径代码不得请求遗留聚合/联想端点', () => {
    const files = [
      'api/index.ts',
      'views/public/AggregateSearchView.vue',
      'views/public/PublicSearchView.vue',
      'views/public/PublicProductView.vue',
    ]
    for (const f of files) {
      const code = stripLineComments(readSrc(f))
      expect(code, `${f} 不得请求 /public/search/aggregate`).not.toContain(
        "'/public/search/aggregate'"
      )
      expect(code, `${f} 不得请求 /public/typeahead/`).not.toContain("'/public/typeahead/")
      expect(code, `${f} 不得请求 /public/typeahead/`).not.toContain('"/public/typeahead/')
    }
  })

  it('publicSearchApi.typeahead 必须打到 /public/oem-catalog/typeahead', () => {
    const api = stripLineComments(readSrc('api/index.ts'))
    const idx = api.indexOf('  typeahead(')
    expect(idx, '找不到 publicSearchApi.typeahead 定义').toBeGreaterThan(-1)
    expect(api.slice(idx, idx + 220)).toContain("'/public/oem-catalog/typeahead'")
  })

  it('Perf 门禁压测靶子与后端遗留端点必须仍在（防止静默删除）', () => {
    const ctrl = readRepo('backend/src/SakuraFilter.Api/Controllers/PublicSearchController.cs')
    expect(ctrl).toContain('[Route("api/public/search")]')
    expect(ctrl).toContain('[HttpPost("aggregate")]')

    const ta = readRepo('backend/src/SakuraFilter.Api/Endpoints/PublicTypeaheadEndpoints.cs')
    expect(ta).toContain('MapGroup("/api/public/typeahead")')

    const benchAgg = readRepo('spike-test/_bench_aggregate.py')
    expect(benchAgg).toContain('/api/public/search/aggregate')
    const benchTa = readRepo('spike-test/_bench_typeahead.py')
    expect(benchTa).toContain('/api/public/typeahead/')
  })

  it('api-contract.md 必须保留兼容/perf 基准端点收敛标注', () => {
    const doc = readRepo('docs/api-contract.md')
    expect(doc).toContain('兼容 / Perf 基准端点')
    expect(doc).toContain('不得关闭')
    expect(doc).toContain('不得回连')
    expect(doc).toContain('legacy-public-endpoint-guard.test.ts')
  })
})
