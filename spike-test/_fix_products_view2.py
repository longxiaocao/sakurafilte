# -*- coding: utf-8 -*-
"""AdminProductsView 模板残留 (扫描器修正后新暴露) -> i18n"""
import io

P = r"F:\sakurafilter-real\frontend\src\views\admin\AdminProductsView.vue"
K = "admin.productsview.string"

reps = [
    (""":title="row.oem2 ? '' : '本次三份导入文件均未提供 OEM 2'" """.strip(),
     """:title="row.oem2 ? '' : t('%s.no_oem2_hint')" """ % K .strip()),
    (""":title="row.mediaModel ? '' : '原始三张表均未提供 MediaModel，仅可通过目录编辑补充'" """.strip(),
     """:title="row.mediaModel ? '' : t('%s.no_media_model_hint')" """ % K .strip()),
    ('title="编辑 OEM 目录覆盖值"', ':title="t(\'%s.edit_override_title\')"' % K),
    ('title="OEM NO 1 是唯一锚点，只读；MR.1 尚未定义，保持为空且不可编辑。"',
     ':title="t(\'%s.anchor_readonly_hint\')"' % K),
    ('<el-descriptions-item label="MR.1">MR.1 当前为空且不可编辑</el-descriptions-item>',
     '<el-descriptions-item label="MR.1">{{ t(\'%s.mr1_readonly\') }}</el-descriptions-item>' % K),
    ('<el-tab-pane label="基础信息" name="basic">',
     '<el-tab-pane :label="t(\'%s.tab_basic\')" name="basic">' % K),
    ('<el-form-item label="产品名 1">',
     '<el-form-item :label="t(\'%s.product_name_1\')">' % K),
    ('<el-tab-pane label="尺寸" name="dimensions">',
     '<el-tab-pane :label="t(\'%s.tab_dimensions\')" name="dimensions">' % K),
    ('<el-tab-pane label="性能" name="performance">',
     '<el-tab-pane :label="t(\'%s.tab_performance\')" name="performance">' % K),
    ('<el-form-item label="备注">', '<el-form-item :label="t(\'%s.remark\')">' % K),
    ('<el-tab-pane label="图片" name="images">',
     '<el-tab-pane :label="t(\'%s.tab_images\')" name="images">' % K),
    ('<div class="text-xs text-muted mb-1">图片 {{ slot }}</div>',
     '<div class="text-xs text-muted mb-1">{{ t(\'%s.image_slot\', { slot }) }}</div>' % K),
    ('mb-2">暂无图片</div>', 'mb-2">{{ t(\'%s.no_image\') }}</div>' % K),
    ('@click="removeCatalogImage(slot)">删除</el-button>',
     '@click="removeCatalogImage(slot)">{{ t(\'common.delete\') }}</el-button>'),
    ('<el-form-item label="保存原因">',
     '<el-form-item :label="t(\'%s.save_reason\')">' % K),
    ('placeholder="请说明本次人工覆盖原因"',
     ':placeholder="t(\'%s.save_reason_placeholder\')"' % K),
    ('<el-button @click="catalogEditOpen = false">取消</el-button>',
     '<el-button @click="catalogEditOpen = false">{{ t(\'common.cancel\') }}</el-button>'),
    ('@click="saveCatalogEdit">保存覆盖值</el-button>',
     '@click="saveCatalogEdit">{{ t(\'%s.save_override\') }}</el-button>' % K),
    # 历史抽屉
    ('<div class="text-xs text-muted mb-1">类型</div>',
     '<div class="text-xs text-muted mb-1">{{ t(\'%s.col_type\') }}</div>' % K),
    ('<div class="text-xs text-muted mb-1">开始</div>',
     '<div class="text-xs text-muted mb-1">{{ t(\'%s.history_start\') }}</div>' % K),
    ('<div class="text-xs text-muted mb-1">结束</div>',
     '<div class="text-xs text-muted mb-1">{{ t(\'%s.history_end\') }}</div>' % K),
    ('<div class="text-xs text-muted mb-1">条数</div>',
     '<div class="text-xs text-muted mb-1">{{ t(\'%s.history_count\') }}</div>' % K),
    ('          <span>共 <b class="text-fg">{{ historyTotal }}</b> 条\n'
     '            <span v-if="historyTotal > historyItems.length" class="text-muted">(本页 {{ historyItems.length }} / 限制 {{ historyFilter.limit }})</span>\n'
     '          </span>',
     '          <span>{{ t(\'%s.history_total\', { total: historyTotal }) }}\n'
     '            <span v-if="historyTotal > historyItems.length" class="text-muted">{{ t(\'%s.history_page_hint\', { shown: historyItems.length, limit: historyFilter.limit }) }}</span>\n'
     '          </span>' % (K, K)),
    ('<span v-if="historyLoading">加载中...</span>',
     '<span v-if="historyLoading">{{ t(\'%s.loading_dots\') }}</span>' % K),
    ('@click="resetHistoryFilter">重置</el-button>',
     '@click="resetHistoryFilter">{{ t(\'%s.reset\') }}</el-button>' % K),
    ('py-8">暂无历史</div>', 'py-8">{{ t(\'%s.no_history\') }}</div>' % K),
    ('<div v-else class="text-xs text-muted">无字段级变更</div>',
     '<div v-else class="text-xs text-muted">{{ t(\'%s.no_field_change\') }}</div>' % K),
    ('@click="loadMoreHistory">加载更多</el-button>',
     '@click="loadMoreHistory">{{ t(\'%s.load_more\') }}</el-button>' % K),
    ('mt-3">已到底</div>', 'mt-3">{{ t(\'%s.all_loaded\') }}</div>' % K),
]

s = io.open(P, encoding="utf-8").read()
fails = []
for old, new in reps:
    if s.count(old) == 0:
        fails.append(old[:74])
        continue
    s = s.replace(old, new)
io.open(P, "w", encoding="utf-8", newline="").write(s)
print("未命中", len(fails))
for f in fails:
    print("  -", f)
