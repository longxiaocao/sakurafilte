# -*- coding: utf-8 -*-
"""批4 未命中补齐: 按纯中文文本替换 (不依赖缩进)"""
import io

B = r"F:\sakurafilter-real\frontend\src\views\admin"
Q = B + r"\AdminOemQualityView.vue"
F = B + r"\AdminProductFormView.vue"
E = B + r"\AdminEtlView.vue"

QK = "admin.oemqualityview"
FK = "admin.productformview"
EK = "admin.etlview"

Q_reps = [
    ("OEM 数据质量", "{{ t('%s.title') }}" % QK),
    ("只读查看导入异常，不自动补全 OEM NO 1。", "{{ t('%s.subtitle') }}" % QK),
    ("          应用", "          {{ t('%s.apply') }}" % QK),
]

F_reps = [
    ("主图 (按 OEM 3 命名, slot=1)", "{{ t('%s.main_image_title') }}" % FK),
    ("关联 OEM 3:", "{{ t('%s.linked_oem3') }}" % FK),
    ("叠加尺寸标注线 (D1 × H1)", "{{ t('%s.overlay_dimension') }}" % FK),
    ("删除主图", "{{ t('%s.delete_main_image') }}" % FK),
    ("详情图 (按产品锚点共享, slot 2-6)", "{{ t('%s.detail_image_title') }}" % FK),
]

E_reps = [
    ("跳过/错误细分 (实时)", "{{ t('%s.skip_breakdown') }}" % EK),
    ("跳过总数", "{{ t('%s.skip_total') }}" % EK),
    ("OEM 缺失", "{{ t('%s.skip_oem_missing') }}" % EK),
    ("MR.1 缺失", "{{ t('%s.skip_mr1_missing') }}" % EK),
    ("字段为空", "{{ t('%s.skip_empty_field') }}" % EK),
    ("重复去重", "{{ t('%s.skip_duplicate') }}" % EK),
    ("类型不匹配", "{{ t('%s.skip_type_mismatch') }}" % EK),
    ("错误数", "{{ t('%s.skip_errors') }}" % EK),
    ("索引待同步", "{{ t('%s.skip_index_pending') }}" % EK),
    ("cascade (清空关联表)", "{{ t('%s.cascade_mode') }}" % EK),
]


def apply(path, reps, name):
    s = io.open(path, encoding="utf-8").read()
    fails = []
    for old, new in reps:
        c = s.count(old)
        if c == 0:
            fails.append(old[:60])
            continue
        if c > 1:
            fails.append("AMBIG(%d) %s" % (c, old[:50]))
            continue
        s = s.replace(old, new)
    io.open(path, "w", encoding="utf-8", newline="").write(s)
    print("%-24s 未命中 %d" % (name, len(fails)))
    for f in fails:
        print("     -", f)


apply(Q, Q_reps, "AdminOemQualityView")
apply(F, F_reps, "AdminProductFormView")
apply(E, E_reps, "AdminEtlView")
