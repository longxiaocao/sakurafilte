# -*- coding: utf-8 -*-
"""AdminOemCatalogView 剩余 30 处 -> i18n"""
import io

P = r"F:\sakurafilter-real\frontend\src\views\admin\AdminOemCatalogView.vue"
K = "admin.oemcatalogview"

reps = [
    # 顶部
    ('<div><h1 class="text-lg font-medium">产品管理</h1><p class="text-sm text-[var(--color-text-muted)]">以 OEM NO 1 为唯一锚点；当前正式数据只读，MR.1 尚未定义。</p></div>',
     '<div><h1 class="text-lg font-medium">{{ t(\'%s.title\') }}</h1>'
     '<p class="text-sm text-[var(--color-text-muted)]">{{ t(\'%s.subtitle\') }}</p></div>' % (K, K)),
    # 汇总卡片数组
    ("['有规格', summary.productWithSpecCount], ['交叉号', summary.crossReferenceCount], "
     "['机型适配', summary.machineApplicationCount], ['MR.1 映射', summary.activeMr1MappingCount], "
     "['发布批次', summary.lastPublishedBatchId ?? '-']",
     "[t('%s.sum_spec'), summary.productWithSpecCount], [t('%s.sum_xref'), summary.crossReferenceCount], "
     "[t('%s.sum_machine'), summary.machineApplicationCount], [t('%s.sum_mr1'), summary.activeMr1MappingCount], "
     "[t('%s.sum_batch'), summary.lastPublishedBatchId ?? '-']" % (K, K, K, K, K)),
    # 搜索按钮
    ('@click="search">搜索</el-button>', '@click="search">{{ t(\'pub.search\') }}</el-button>'),
    # 列表列
    ('label="交叉号" width="90" align="right"', ':label="t(\'%s.col_xref\')" width="90" align="right"' % K),
    ('label="机型" width="90" align="right"', ':label="t(\'%s.col_machine\')" width="90" align="right"' % K),
    ('<span v-if="!row.activeMr1">MR.1 当前为空</span>',
     '<span v-if="!row.activeMr1">{{ t(\'%s.mr1_empty\') }}</span>' % K),
    ('label="冲突" width="75" align="right"', ':label="t(\'%s.col_conflict\')" width="75" align="right"' % K),
    # 抽屉
    ('title="OEM 目录详情"', ':title="t(\'%s.detail_title\')"' % K),
    ('<div>交叉号<br><b>{{ detail.crossReferenceCount }}</b></div>',
     '<div>{{ t(\'%s.col_xref\') }}<br><b>{{ detail.crossReferenceCount }}</b></div>' % K),
    ('<div>机型<br><b>{{ detail.machineApplicationCount }}</b></div>',
     '<div>{{ t(\'%s.col_machine\') }}<br><b>{{ detail.machineApplicationCount }}</b></div>' % K),
    ("<b>{{ detail.activeMr1 || '当前为空' }}</b>",
     "<b>{{ detail.activeMr1 || t('%s.currently_empty') }}</b>" % K),
    ('title="当前产品管理以 OEM NO 1 为锚点，只读展示；MR.1 待客户定义后再补录。"',
     ':title="t(\'%s.readonly_alert\')"' % K),
    (':title="`存在 ${detail.specConflictFieldCount} 个规格字段冲突，需保留来源核验。`"',
     ':title="t(\'%s.spec_conflict_alert\', { count: detail.specConflictFieldCount })"' % K),
    ('<el-tab-pane label="交叉号" name="xrefs">',
     '<el-tab-pane :label="t(\'%s.col_xref\')" name="xrefs">' % K),
    ('<el-tab-pane label="机型适配" name="applications">',
     '<el-tab-pane :label="t(\'%s.tab_machine\')" name="applications">' % K),
    # xref 表格列
    ('label="产品名" min-width="150"', ':label="t(\'%s.col_product_name\')" min-width="150"' % K),
    ('label="OEM 品牌" min-width="110"', ':label="t(\'%s.col_oem_brand\')" min-width="110"' % K),
    ('label="来源行" min-width="100"', ':label="t(\'%s.col_source_row\')" min-width="100"' % K),
    ('label="合并行数" width="90" align="right"', ':label="t(\'%s.col_merged_rows\')" width="90" align="right"' % K),
    # 机型表格列
    ('label="机器品牌" min-width="110"', ':label="t(\'%s.col_machine_brand\')" min-width="110"' % K),
    ('label="机器型号" min-width="120"', ':label="t(\'%s.col_machine_model\')" min-width="120"' % K),
    ('label="车型名" min-width="120"', ':label="t(\'%s.col_model_name\')" min-width="120"' % K),
    ('label="发动机品牌" min-width="110"', ':label="t(\'%s.col_engine_brand\')" min-width="110"' % K),
    ('label="发动机型号" min-width="120"', ':label="t(\'%s.col_engine_model\')" min-width="120"' % K),
    ('label="生产日期" min-width="100"', ':label="t(\'%s.col_production_date\')" min-width="100"' % K),
    ('label="功率" min-width="80"', ':label="t(\'%s.col_power\')" min-width="80"' % K),
    ('label="来源行" width="80" align="right"', ':label="t(\'%s.col_source_row\')" width="80" align="right"' % K),
    # 规格
    ('<el-descriptions title="规格"', '<el-descriptions :title="t(\'%s.spec_title\')"' % K),
    ('label="规格">暂无</el-descriptions-item>',
     ':label="t(\'%s.spec_title\')">{{ t(\'%s.currently_empty\') }}</el-descriptions-item>' % (K, K)),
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
