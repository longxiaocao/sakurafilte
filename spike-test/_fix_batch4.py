# -*- coding: utf-8 -*-
"""AdminTypesView / AdminOemQualityView / AdminProductFormView / AdminEtlView 模板残留"""
import io

B = r"F:\sakurafilter-real\frontend\src\views\admin"
T = B + r"\AdminTypesView.vue"
Q = B + r"\AdminOemQualityView.vue"
F = B + r"\AdminProductFormView.vue"
E = B + r"\AdminEtlView.vue"

TK = "admin.typesview.string"

T_reps = [
    ('<span class="text-gray-500">待裁决原因:</span>',
     '<span class="text-gray-500">{{ t(\'%s.unclassified_reason_label\') }}</span>' % TK),
    # 长说明段 (保留原排版, 整段走一个 key)
    ("""          产品族按「名称表（717 条人工裁决）→ 正则兜底 → OEM 前缀家族共识（前缀 ≥90% 一致且样本 ≥30）」三级派生。
          下面这些产品三级链路都没给出结论，因此保持「其他」，不做强行归类。
          <br />
          已核对源文件：它们的共同特征是<strong>类型证据为零</strong>——名称只有 Filter / Complete Filter，
          无规格、无机型适配；这不是"源表混入竞品编号"（自引用、无 HIFI 品牌在正常数据里同样普遍）。
          要归类只需按「源表行号」在 <code>OEM NUMBER0827.xlsx</code> 补齐名称或手工指定分类，重跑派生即可自动归位。""",
     """          {{ t('%s.basis_paragraph1') }}
          <br />
          {{ t('%s.basis_paragraph2a') }}<strong>{{ t('%s.basis_paragraph2b') }}</strong>{{ t('%s.basis_paragraph2c') }}
          {{ t('%s.basis_paragraph3') }}""" % (TK, TK, TK, TK, TK)),
    ('            导出待裁决清单 (CSV)', '            {{ t(\'%s.export_csv\') }}' % TK),
    ('            重跑分类派生', '            {{ t(\'%s.refresh_families\') }}' % TK),
    ('            补录名称或在产品管理里改过名字后点这里，未归类会自动归位',
     '            {{ t(\'%s.refresh_families_hint\') }}' % TK),
    ('prop="oemNo" label="OEM 号" width="170"', 'prop="oemNo" :label="t(\'%s.col_oem\')" width="170"' % TK),
    ('<el-table-column label="产品名" min-width="130">',
     '<el-table-column :label="t(\'%s.col_product_name\')" min-width="130">' % TK),
    ("{{ row.productName || '(无名称)' }}", "{{ row.productName || t('%s.no_name') }}" % TK),
    ('<el-table-column label="缺失原因" width="140"',
     '<el-table-column :label="t(\'%s.col_reason\')" width="140"' % TK),
    ('<el-table-column label="源表行号" width="100" align="right">',
     '<el-table-column :label="t(\'%s.col_source_row\')" width="100" align="right">' % TK),
    ('prop="brands" label="涉及品牌" min-width="150"',
     'prop="brands" :label="t(\'%s.col_brands\')" min-width="150"' % TK),
    ('prop="brandCount" label="品牌数" width="80"',
     'prop="brandCount" :label="t(\'%s.col_brand_count\')" width="80"' % TK),
    ('prop="xrefRows" label="交叉引用" width="90"',
     'prop="xrefRows" :label="t(\'%s.col_xref_rows\')" width="90"' % TK),
    ('prop="appRows" label="机型适配" width="90"',
     'prop="appRows" :label="t(\'%s.col_app_rows\')" width="90"' % TK),
    ('<el-table-column label="规格" width="70" align="center">',
     '<el-table-column :label="t(\'%s.col_spec\')" width="70" align="center">' % TK),
    ("{{ row.specMissing ? '缺失' : '有' }}",
     "{{ row.specMissing ? t('%s.spec_missing') : t('%s.spec_present') }}" % (TK, TK)),
    ("""          仅展示前 200 条（共 {{ summary?.unclassified ?? 0 }} 条）。来源视图 catalog.unclassified_products；
          源表行号已核对 OEM NUMBER0827.xlsx 可精确定位。""",
     """          {{ t('%s.footer_hint', { total: summary?.unclassified ?? 0 }) }}""" % TK),
]

QK = "admin.oemqualityview"
Q_reps = [
    ('        OEM 数据质量', '        {{ t(\'%s.title\') }}' % QK),
    ('        只读查看导入异常，不自动补全 OEM NO 1。', '        {{ t(\'%s.subtitle\') }}' % QK),
    ('label="OEM 交叉号"', ':label="t(\'%s.tab_xref\')"' % QK),
    ('label="产品规格"', ':label="t(\'%s.tab_spec\')"' % QK),
    ('label="车型应用"', ':label="t(\'%s.tab_app\')"' % QK),
    ('placeholder="来源"', ':placeholder="t(\'%s.filter_source\')"' % QK),
    ('          应用', '          {{ t(\'%s.apply\') }}' % QK),
    ('label="候选值"', ':label="t(\'%s.col_candidates\')"' % QK),
    ('label="分类"', ':label="t(\'%s.col_category\')"' % QK),
    ('label="字段"', ':label="t(\'%s.col_field\')"' % QK),
    ('label="来源行"', ':label="t(\'%s.col_source_row\')"' % QK),
    ('label="规格冲突"', ':label="t(\'%s.col_spec_conflict\')"' % QK),
    ("row.classification === 'format_only' ? '仅格式差异' : '真实值冲突'",
     "row.classification === 'format_only' ? t('%s.only_format_diff') : t('%s.real_conflict')" % (QK, QK)),
    ('共 {{ conflictTotal }} 条，保留全部候选值。',
     '{{ t(\'%s.conflict_total\', { total: conflictTotal }) }}' % QK),
    ('label="原始数据"', ':label="t(\'%s.col_raw\')"' % QK),
    ('label="时间"', ':label="t(\'%s.col_time\')"' % QK),
    ('label="来源"', ':label="t(\'%s.col_source\')"' % QK),
    ('label="缺失 OEM NO 1"', ':label="t(\'%s.col_missing_oem\')"' % QK),
    ('label="问题"', ':label="t(\'%s.col_issue\')"' % QK),
    ('共 {{ missingTotal }} 条，需人工确认后才能回填。',
     '{{ t(\'%s.missing_total\', { total: missingTotal }) }}' % QK),
]

FK = "admin.productformview"
F_reps = [
    ("""placeholder="embedded && !isEdit ? '待客户定义，当前流程不填写' : '可选，1-10 位字母+数字'\"""",
     """:placeholder="embedded && !isEdit ? t('%s.mr1_pending') : t('%s.mr1_optional')\"""" % (FK, FK)),
    ('placeholder="原始值，如 1/2"', ':placeholder="t(\'%s.raw_hint_ratio\')"' % FK),
    ('placeholder="原始值，如 N/A"', ':placeholder="t(\'%s.raw_hint_na\')"' % FK),
    ('placeholder="原始值，如 1.2 bar"', ':placeholder="t(\'%s.raw_hint_bar\')"' % FK),
    ('        主图 (按 OEM 3 命名, slot=1)', '        {{ t(\'%s.main_image_title\') }}' % FK),
    ('        关联 OEM 3:', '        {{ t(\'%s.linked_oem3\') }}' % FK),
    ('placeholder="选择 OEM 3"', ':placeholder="t(\'%s.select_oem3\')"' % FK),
    ('          叠加尺寸标注线 (D1 × H1)', '          {{ t(\'%s.overlay_dimension\') }}' % FK),
    ('          删除主图', '          {{ t(\'%s.delete_main_image\') }}' % FK),
    ('        详情图 (按产品锚点共享, slot 2-6)', '        {{ t(\'%s.detail_image_title\') }}' % FK),
    ('                    标注线', '                    {{ t(\'%s.dimension_line\') }}' % FK),
]

EK = "admin.etlview"
E_reps = [
    ('        跳过/错误细分 (实时)', '        {{ t(\'%s.skip_breakdown\') }}' % EK),
    ('        跳过总数', '        {{ t(\'%s.skip_total\') }}' % EK),
    ('        OEM 缺失', '        {{ t(\'%s.skip_oem_missing\') }}' % EK),
    ('        MR.1 缺失', '        {{ t(\'%s.skip_mr1_missing\') }}' % EK),
    ('        字段为空', '        {{ t(\'%s.skip_empty_field\') }}' % EK),
    ('        重复去重', '        {{ t(\'%s.skip_duplicate\') }}' % EK),
    ('        类型不匹配', '        {{ t(\'%s.skip_type_mismatch\') }}' % EK),
    ('        错误数', '        {{ t(\'%s.skip_errors\') }}' % EK),
    ('        索引待同步', '        {{ t(\'%s.skip_index_pending\') }}' % EK),
    ('        cascade (清空关联表)', '        {{ t(\'%s.cascade_mode\') }}' % EK),
    ('        ETL 任务进行中, 全量重建不可用', '        {{ t(\'%s.reindex_disabled_busy\') }}' % EK),
]


def apply(path, reps, name):
    s = io.open(path, encoding="utf-8").read()
    fails = []
    for old, new in reps:
        if s.count(old) == 0:
            fails.append(old.split("\n")[0][:72])
            continue
        s = s.replace(old, new)
    io.open(path, "w", encoding="utf-8", newline="").write(s)
    print("%-24s 未命中 %d" % (name, len(fails)))
    for f in fails:
        print("     -", f)


apply(T, T_reps, "AdminTypesView")
apply(Q, Q_reps, "AdminOemQualityView")
apply(F, F_reps, "AdminProductFormView")
apply(E, E_reps, "AdminEtlView")
