// ADR #105: 保证入口 CSS（含 Tailwind utilities）在产物 HTML 中排在 Element Plus 样式之后。
//   WHY: 两个入口 (main / product-detail-client) 同时引用 element-plus 后，Rollup 把 Element Plus
//     样式抽成独立共享 chunk 资源 (css-vars-*.css)，由 Vite 注入到 index.html 时排在入口 main-*.css
//     之后。两者选择器优先级相同 (.el-autocomplete vs .w-60 / .hidden)，后加载者胜出 →
//     Element Plus 的 width:100% / display:inline-block 会覆盖 Tailwind 工具类
//     (页头搜索框被拉满挤掉导航、hidden 失效等)。开发态 (import 顺序) 与 1.0.115 之前
//     的单文件产物里 Element Plus 在前、Tailwind 在后，故未暴露。
//   本插件在产物 HTML 上把入口 main-*.css 的 <link> 移到最后一个 stylesheet，恢复正确级联顺序。
import type { Plugin } from 'vite'

const STYLESHEET_LINK_RE = /<link[^>]*rel="stylesheet"[^>]*>/g
// 入口 main 的 CSS 资源名由 Vite 按 input key ("main") 生成: assets/main-<hash>.css
const APP_ENTRY_CSS_RE = /href="\/assets\/main-[^"]+\.css"/

export function reorderAppCssLinks(html: string): string {
  const links = html.match(STYLESHEET_LINK_RE)
  if (!links || links.length < 2) return html
  const appLinks = links.filter((link) => APP_ENTRY_CSS_RE.test(link))
  if (appLinks.length === 0) return html
  const otherLinks = links.filter((link) => !APP_ENTRY_CSS_RE.test(link))
  if (otherLinks.length === 0) return html
  // 入口 CSS 已在最后一位 → 已是目标顺序，直接返回（幂等）
  if (APP_ENTRY_CSS_RE.test(links[links.length - 1])) return html
  const firstIndex = html.search(STYLESHEET_LINK_RE)
  if (firstIndex < 0) return html
  // 先删掉全部 stylesheet link，再在第一个 link 的原位置按新顺序插回
  const remainder = html.replace(STYLESHEET_LINK_RE, '')
  const reordered = [...otherLinks, ...appLinks].join('\n    ')
  return remainder.slice(0, firstIndex) + reordered + remainder.slice(firstIndex)
}

export function appCssOrderPlugin(): Plugin {
  return {
    name: 'sakura-app-css-last',
    enforce: 'post',
    generateBundle(_options, bundle) {
      for (const [fileName, item] of Object.entries(bundle)) {
        if (!fileName.endsWith('.html')) continue
        if (item.type !== 'asset' || typeof item.source !== 'string') continue
        item.source = reorderAppCssLinks(item.source)
      }
    }
  }
}
