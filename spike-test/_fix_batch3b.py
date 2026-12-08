# -*- coding: utf-8 -*-
"""批3 未命中补齐"""
import io

BASE = r"F:\sakurafilter-real\frontend\src\views\admin"
OCC = BASE + r"\AdminOemCatalogCompareView.vue"
ALERT = BASE + r"\AdminAlertsView.vue"
QUAL = BASE + r"\AdminOemQualityView.vue"
CAT = BASE + r"\AdminOemCatalogView.vue"
CMP = BASE + r"\AdminCompareView.vue"
EB = r"F:\sakurafilter-real\frontend\src\components\ErrorBoundary.vue"

OCC_reps = [
    ("['type', '类型']", "['type', t('pub.field.type')]"),
    ("@click=\"router.push('/admin/products')\">返回产品管理</el-button>",
     "@click=\"router.push('/admin/products')\">{{ t('admin.oemcatalogcompareview.back_to_products') }}</el-button>"),
    ('<h1 class="text-lg font-medium">OEM 目录批量对比</h1>',
     '<h1 class="text-lg font-medium">{{ t(\'admin.oemcatalogcompareview.title\') }}</h1>'),
    ('<div v-else-if="loading" class="hairline p-4 text-muted">加载中…</div>',
     '<div v-else-if="loading" class="hairline p-4 text-muted">{{ t(\'pub.loading\') }}</div>'),
    ('<div v-else-if="oemNo1.length < 2" class="hairline p-4 text-muted">至少需要选择 2 个 OEM 目录记录才能开始对比。</div>',
     '<div v-else-if="oemNo1.length < 2" class="hairline p-4 text-muted">{{ t(\'admin.oemcatalogcompareview.need_two\') }}</div>'),
]

ALERT_reps = [
    ("ElMessage.warning('告警统计加载失败, 不影响主表')",
     "ElMessage.warning(t('admin.alertsview.stats_load_failed'))"),
]

QUAL_reps = [
    ('        OEM 数据质量', '        {{ t(\'admin.oemqualityview.title\') }}'),
    ('        只读查看导入异常，不自动补全 OEM NO 1。',
     '        {{ t(\'admin.oemqualityview.subtitle\') }}'),
]

CAT_reps = [
    ('        产品管理', '        {{ t(\'admin.oemcatalogview.title\') }}'),
    ('        以 OEM NO 1 为唯一锚点；当前正式数据只读，MR.1 尚未定义。',
     '        {{ t(\'admin.oemcatalogview.subtitle\') }}'),
]

CMP_reps = [
    ('          最多 {{ MAX_COMPARE }} 个',
     '          {{ t(\'admin.compareview.max_hint\', { max: MAX_COMPARE }) }}'),
    ('>加入</el-button>', '>{{ t(\'pub.addCompare\') }}</el-button>'),
    ('          暂无对比产品', '          {{ t(\'admin.compareview.empty\') }}'),
    ('          从产品列表勾选 2-6 个 → 批量对比, 或在 URL 加',
     '          {{ t(\'admin.compareview.empty_hint\') }}'),
]

EB_reps = [
    ("`[SakuraFilter Error]\\n时间: ${error.value.timestamp}\\nURL: ${error.value.url}\\n消息: ${error.value.message}`",
     "t('error.clipboardReport', { time: error.value.timestamp, url: error.value.url, message: error.value.message })"),
]


def apply(path, reps, name):
    s = io.open(path, encoding="utf-8").read()
    fails = []
    for old, new in reps:
        if s.count(old) == 0:
            fails.append(old[:72])
            continue
        s = s.replace(old, new)
    io.open(path, "w", encoding="utf-8", newline="").write(s)
    print("%-28s 未命中 %d" % (name, len(fails)))
    for f in fails:
        print("     -", f)


for p, r, n in [
    (OCC, OCC_reps, "AdminOemCatalogCompareView"), (ALERT, ALERT_reps, "AdminAlertsView"),
    (QUAL, QUAL_reps, "AdminOemQualityView"), (CAT, CAT_reps, "AdminOemCatalogView"),
    (CMP, CMP_reps, "AdminCompareView"), (EB, EB_reps, "ErrorBoundary"),
]:
    apply(p, r, n)
