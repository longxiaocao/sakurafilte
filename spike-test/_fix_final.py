# -*- coding: utf-8 -*-
"""收尾: 最后 17 处 (除 DemoView)"""
import io

SRC = r"F:\sakurafilter-real\frontend\src"
M = SRC + r"\views\admin\AdminMachinesView.vue"
C = SRC + r"\views\admin\AdminCompareView.vue"
U = SRC + r"\views\admin\AdminUsersView.vue"
H = SRC + r"\components\AppHeader.vue"
PS = SRC + r"\views\public\PublicSearchView.vue"
PP = SRC + r"\views\public\PublicProductView.vue"
X = SRC + r"\views\admin\AdminXrefReorderView.vue"
A = SRC + r"\views\admin\AdminAlertsView.vue"
EB = SRC + r"\components\ErrorBoundary.vue"

M_reps = [
    ("      <div>品牌</div>\n      <div>型号</div>\n      <div>名称</div>\n      <div>分类</div>",
     "      <div>{{ t('admin.machinesview.col_brand') }}</div>\n"
     "      <div>{{ t('admin.machinesview.col_model') }}</div>\n"
     "      <div>{{ t('admin.machinesview.col_name') }}</div>\n"
     "      <div>{{ t('admin.machinesview.col_category') }}</div>"),
    ('<div class="text-xs text-muted mt-1">P2.3: 4 大类 (Agriculture/Commercial/Construction/others) 用于前台按场景聚合品牌</div>',
     '<div class="text-xs text-muted mt-1">{{ t(\'admin.machinesview.category_hint\') }}</div>'),
]

C_reps = [
    ('<span class="text-xs text-muted">最多 {{ MAX_COMPARE }} 个</span>',
     '<span class="text-xs text-muted">{{ t(\'admin.compareview.string.max_hint\', { max: MAX_COMPARE }) }}</span>'),
    ('<div>暂无对比产品</div>',
     '<div>{{ t(\'admin.compareview.string.empty\') }}</div>'),
    ('<div class="text-xs mt-2">从产品列表勾选 2-6 个 → 批量对比, 或在 URL 加 <code>?ids=1,2,3</code></div>',
     '<div class="text-xs mt-2">{{ t(\'admin.compareview.string.empty_hint\') }} <code>?ids=1,2,3</code></div>'),
]

U_reps = [
    ('@click="saveEdit">保存</el-button>',
     '@click="saveEdit">{{ t(\'common.save\') }}</el-button>'),
    ('@click="saveReset">确认重置</el-button>',
     '@click="saveReset">{{ t(\'admin.usersview.string.confirm_reset\') }}</el-button>'),
]

H_reps = [
    ("locale === 'zh-CN' ? '中' : 'EN'",
     "locale === 'zh-CN' ? t('pub.langShortZh') : t('pub.langShortEn')"),
    ("locale === 'zh-CN' ? 'English' : '中文'",
     "locale === 'zh-CN' ? t('pub.langNameEn') : t('pub.langNameZh')"),
]

PS_reps = [
    ("<span>共 {{", "<span>{{ t('pub.totalPrefix') }} {{"),
]

PP_reps = [
    ("R5 命名: oem2/{{ data.oemNoDisplay }}.jpg",
     "{{ t('pub.imageNamingHint', { oem: data.oemNoDisplay }) }}"),
]

X_reps = [
    ('@click="confirmOpen = false">取消</el-button>',
     '@click="confirmOpen = false">{{ t(\'common.cancel\') }}</el-button>'),
]

A_reps = [
    ("{{ loading ? '重试中…' : '重试' }}", "{{ loading ? t('pub.retrying') : t('common.retry') }}"),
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
            fails.append(old.split("\n")[0][:70])
            continue
        s = s.replace(old, new)
    io.open(path, "w", encoding="utf-8", newline="").write(s)
    print("%-26s 未命中 %d" % (name, len(fails)))
    for f in fails:
        print("     -", f)


for p, r, n in [
    (M, M_reps, "AdminMachinesView"), (C, C_reps, "AdminCompareView"),
    (U, U_reps, "AdminUsersView"), (H, H_reps, "AppHeader"),
    (PS, PS_reps, "PublicSearchView"), (PP, PP_reps, "PublicProductView"),
    (X, X_reps, "AdminXrefReorderView"), (A, A_reps, "AdminAlertsView"),
    (EB, EB_reps, "ErrorBoundary"),
]:
    apply(p, r, n)
