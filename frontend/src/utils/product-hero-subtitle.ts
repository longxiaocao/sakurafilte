// 详情页副标题拼装 (2026-12-15)
//
// WHY 独立成纯函数: 原实现内联在组件 computed 里，`oem2` 为空时直接拼成 `— · 000312000`，
//   生产页面上客户看到前置破折号会以为字段渲染失败（12-14 用户走查实测命中）。
//   把「取哪些段、怎么拼」抽出来后可被单测覆盖，避免以后再加字段时又拼出空段/重复段。
export interface HeroSubtitleInput {
  productName1?: string | null
  oem2?: string | null
  type?: string | null
  oemNoDisplay?: string | null
}

const EMPTY = '—'

/** 参与拼装的段: 有产品名时只拼品牌 + OEM 编号；无产品名时补上类型（标题已用编号兜底）。 */
function pickSegments(d: HeroSubtitleInput): Array<string | null | undefined> {
  return d.productName1 ? [d.oem2, d.oemNoDisplay] : [d.oem2, d.type, d.oemNoDisplay]
}

/**
 * 拼装副标题：空白段直接丢弃、相邻重复段去重、全部为空返回 `—`。
 * 不返回 `— · xxx` 这类残缺形态 —— 分隔符只出现在两个真实值之间。
 */
export function buildHeroSubtitle(d: HeroSubtitleInput | null | undefined): string {
  if (!d) return EMPTY
  const parts = pickSegments(d)
    .map((v) => (v ?? '').replace(/\s+/g, ' ').trim())
    .filter((v) => v.length > 0)
  const deduped = parts.filter((v, i) => i === 0 || v !== parts[i - 1])
  return deduped.length > 0 ? deduped.join(' · ') : EMPTY
}
