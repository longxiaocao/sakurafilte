# -*- coding: utf-8 -*-
"""PublicComparePanel: 组名/字段标签 -> t('pub.field.*')"""
import io
import re

P = r"F:\sakurafilter-real\frontend\src\components\PublicComparePanel.vue"
s = io.open(P, encoding="utf-8").read()

group_map = {
    "name: '基础',": "name: t('pub.field.basic'),",
    "name: '尺寸 (mm)',": "name: t('pub.field.sizeMm'),",
    "name: '性能',": "name: t('pub.field.performance'),",
    "name: '包装',": "name: t('pub.field.packaging'),",
    "name: 'CrossRef / 车型',": "name: t('pub.field.crossRef'),",
}

label_map = {
    "OEM 编号": "oemNo",
    "OEM 2": "oem2",
    "产品名 1": "productName1",
    "产品名 2": "productName2",
    "类型": "type",
    "D7 螺纹": "d7Thread",
    "D8 螺纹": "d8Thread",
    "单向阀数": "noCheckValves",
    "旁通阀数": "noBypassValves",
    "旁通 LR": "bypassLr",
    "旁通 HR": "bypassHr",
    "效率 1": "efficiency1",
    "效率 2": "efficiency2",
    "旁通压力": "bypassPressure",
    "耐压 (bar)": "collapsePressureBar",
    "密封材料": "sealingMaterial",
    "温度范围": "tempRange",
    "介质": "media",
    "介质型号": "mediaModel",
    "箱/件": "qtyPerCarton",
    "重量 (kg)": "weightKgs",
    "箱长 (mm)": "cartonLengthMm",
    "箱宽 (mm)": "cartonWidthMm",
    "箱高 (mm)": "cartonHeightMm",
    "箱体积 (m³)": "volumePerCartonM3",
    "OEM 交叉引用": "xref",
    "适配车型": "machineApps",
}

n = 0
for k, v in group_map.items():
    if k in s:
        s = s.replace(k, v)
        n += 1

missed = []


def repl(m):
    global n
    val = m.group(1)
    if val in label_map:
        n += 1
        return "label: t('pub.field.%s')" % label_map[val]
    if re.search(r"[\u4e00-\u9fa5]", val):
        missed.append(val)
    return m.group(0)


s = re.sub(r"label: '([^']*)'", repl, s)
io.open(P, "w", encoding="utf-8", newline="").write(s)
print("replaced:", n)
print("missed (中文但无映射):", missed)
