// ADR #105 回归守卫: 入口 main-*.css 必须排在 Element Plus 共享 chunk CSS 之后
//   WHY: 1.0.116 两个入口共享 element-plus 后，Vite 把 EP 样式抽成独立共享 chunk CSS 并在
//     index.html 中排在 main-*.css 之后，导致 .el-autocomplete 的 width:100% / display:inline-block
//     覆盖 Tailwind 的 w-60 / hidden，页头导航被挤出 (宽度 0)、移动端搜索框不再隐藏。
import { describe, expect, it } from 'vitest'
import { reorderAppCssLinks } from '../../build/appCssOrderPlugin'

const SAMPLE = `<!doctype html>
<html>
  <head>
    <link rel="stylesheet" crossorigin href="/assets/main-D6na3wy4.css">
    <link rel="stylesheet" crossorigin href="/assets/css-vars-CQKH-Kgd.css">
  </head>
</html>`

describe('appCssOrderPlugin', () => {
  it('把入口 main-*.css 移到其他 stylesheet 之后', () => {
    const out = reorderAppCssLinks(SAMPLE)
    const idxVars = out.indexOf('/assets/css-vars-CQKH-Kgd.css')
    const idxMain = out.indexOf('/assets/main-D6na3wy4.css')
    expect(idxVars).toBeGreaterThan(-1)
    expect(idxMain).toBeGreaterThan(idxVars)
    expect(out.match(/rel="stylesheet"/g)).toHaveLength(2)
    // 结构不被破坏
    expect(out).toContain('<!doctype html>')
    expect(out).toContain('</head>')
  })

  it('已是正确顺序时幂等', () => {
    const once = reorderAppCssLinks(SAMPLE)
    expect(reorderAppCssLinks(once)).toBe(once)
  })

  it('只有单个 stylesheet 或无入口 CSS 时保持不变', () => {
    const single = '<head><link rel="stylesheet" href="/assets/main-abc.css"></head>'
    expect(reorderAppCssLinks(single)).toBe(single)
    const noApp = '<head><link rel="stylesheet" href="/assets/a.css"><link rel="stylesheet" href="/assets/b.css"></head>'
    expect(reorderAppCssLinks(noApp)).toBe(noApp)
  })
})
