import { describe, expect, it } from 'vitest'
import fs from 'node:fs'
import path from 'node:path'

const read = (relative: string) => fs.readFileSync(path.resolve(__dirname, '../..', relative), 'utf8')

describe('公开搜索请求去重与分页参数容错（2027-01-01 客户行程实测）', () => {
  const view = read('src/views/public/AggregateSearchView.vue')

  it('doSearch 对相同条件的在途/近期请求去重，避免单次操作重复打后端与重复弹错', () => {
    // 实测：一次回车曾触发「回车处理 + q 防抖 + URL 回写 watch」三路调用 → 3 个 POST、400 时 2 条 toast
    expect(view).toContain('SEARCH_DEDUPE_WINDOW_MS')
    expect(view).toContain('inflightSearchKey')
    expect(view).toContain('if (requestKey === inflightSearchKey) return')
    expect(view).toContain('if (requestKey === lastSearchKey && Date.now() - lastSearchAt < SEARCH_DEDUPE_WINDOW_MS) return')
    // 失败后必须清空去重记忆，否则客户无法立即重试
    expect(view).toContain('if (lastSearchKey === requestKey) lastSearchKey = \'\'')
    // 被取代的旧请求失败/返回不得覆盖新搜索状态
    expect(view).toContain('if (controller.signal.aborted) return')
  })

  it('回车与搜索按钮统一走 submitSearch（取消防抖计时器）', () => {
    expect(view).toContain('function submitSearch()')
    expect(view).toContain('@keyup.enter="submitSearch"')
    expect(view).toContain('@click="submitSearch"')
    expect(view).not.toContain('page = 1; syncUrl(); doSearch()')
  })

  it('分享链接里的非法 page（非数字/0/负数/小数）回落第 1 页', () => {
    expect(view).toContain('Number.isFinite(initialPage) && initialPage >= 1')
  })

  it('越界页码（命中总数变少/手改 URL）空页时回退第 1 页，避免客户误以为无货', () => {
    expect(view).toContain('if (!isLoadMore && page.value > 1 && resp.total > 0 && (resp.hits || []).length === 0)')
  })
})
