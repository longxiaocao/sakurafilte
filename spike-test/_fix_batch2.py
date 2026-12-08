# -*- coding: utf-8 -*-
"""剩余组件/公开页 script 中文 -> i18n (批2)"""
import io

ROOT = r"F:\sakurafilter-real\frontend\src"
H = ROOT + r"\components\AppHeader.vue"
INQ = ROOT + r"\components\InquiryApp.vue"
SV = ROOT + r"\views\SearchView.vue"
ES = ROOT + r"\components\EmptyState.vue"
RCP = ROOT + r"\components\EtlReasonCodePie.vue"
PPV = ROOT + r"\views\public\PublicProductView.vue"
PIV = ROOT + r"\views\public\PublicInfoView.vue"
CPV = ROOT + r"\views\ChangePasswordView.vue"
APP = ROOT + r"\App.vue"
GAL = ROOT + r"\components\GalleryApp.vue"
KPI = ROOT + r"\components\EtlKpiCards.vue"
DM = ROOT + r"\components\DictManagerLayout.vue"
MED = ROOT + r"\views\admin\AdminMediasView.vue"

H_reps = [
    ("await ElMessageBox.prompt('请输入完整 OEM 编号', 'OEM 查询', {\n"
     "        inputPattern: /^.+$/,\n"
     "        inputErrorMessage: 'OEM 不能为空',\n"
     "        inputPlaceholder: '请输入完整 OEM 编号 (如 P00050000 或 11427622448)',\n"
     "        confirmButtonText: '查询',\n"
     "        cancelButtonText: '取消'\n"
     "      })",
     "await ElMessageBox.prompt(\n"
     "        t('pub.oemPromptBody'),\n"
     "        t('pub.oemPromptTitle'),\n"
     "        {\n"
     "          inputPattern: /^.+$/,\n"
     "          inputErrorMessage: t('pub.oemPromptEmpty'),\n"
     "          inputPlaceholder: t('pub.oemPromptPlaceholder'),\n"
     "          confirmButtonText: t('pub.query'),\n"
     "          cancelButtonText: t('common.cancel')\n"
     "        }\n"
     "      )"),
    ("ElMessage.warning(`未找到 OEM 编号: ${kw}`)",
     "ElMessage.warning(t('pub.oemNotFound', { kw }))"),
    ("await ElMessageBox.confirm('确定退出登录吗?', '确认', { type: 'warning' })",
     "await ElMessageBox.confirm(t('auth.logoutConfirm'), t('common.confirm'), { type: 'warning' })"),
    ("const loading = ElLoading.service({ lock: true, text: '退出中...' })",
     "const loading = ElLoading.service({ lock: true, text: t('auth.loggingOut') })"),
    ("ElMessage.success(next === 'zh-CN' ? '已切换到中文' : 'Switched to English')",
     "ElMessage.success(next === 'zh-CN' ? t('pub.switchedToZh') : t('pub.switchedToEn'))"),
    ("ElMessage.warning('请输入搜索关键词')",
     "ElMessage.warning(t('pub.enterSearchKeyword'))"),
]

INQ_reps = [
    ("'请填写联系人, 并至少提供电话或邮箱'",
     "t('pub.inquiryContactRequired')"),
    ("'询盘邮箱尚未配置, 请通过联系页获取销售联系方式'",
     "t('pub.inquiryMailNotConfigured')"),
    ("`联系人: ${form.contact}\\n` +", "t('pub.inquiryMailContact', { contact: form.contact }) +"),
    ("`电话: ${form.phone}\\n` +", "t('pub.inquiryMailPhone', { phone: form.phone }) +"),
    ("`邮箱: ${form.email}\\n` +", "t('pub.inquiryMailEmail', { email: form.email }) +"),
    ("`产品 OEM: ${props.oemNo3}\\n` +", "t('pub.inquiryMailOem', { oem: props.oemNo3 }) +"),
    ("`留言:\\n${form.message}`", "t('pub.inquiryMailMessage', { message: form.message })"),
    ("'已打开邮件客户端, 请发送询盘邮件'", "t('pub.inquiryMailOpened')"),
]

SV_reps = [
    ("`切换后命中 ${cur} 条, 较 ±${prevTolerance.value}mm 多 ${diff} 条`",
     "t('pub.toleranceMore', { cur, prev: prevTolerance.value, diff })"),
    ("`切换后命中 ${cur} 条, 较 ±${prevTolerance.value}mm 少 ${-diff} 条`",
     "t('pub.toleranceLess', { cur, prev: prevTolerance.value, diff: -diff })"),
    ("`切换后命中 ${cur} 条, 与 ±${prevTolerance.value}mm 相同`",
     "t('pub.toleranceSame', { cur, prev: prevTolerance.value })"),
    ("|| '搜索失败'", "|| t('pub.searchFailed')"),
    ("`最多 500 个 OEM, 当前 ${oems.length}`",
     "t('pub.batchTooMany', { count: oems.length })"),
    ("|| '批量查询失败'", "|| t('pub.batchQueryFailed')"),
]

ES_reps = [
    ("'当前列表为空'", "t('pub.emptyListTitle')"),
    ("'暂无数据'", "t('pub.emptyDataTitle')"),
    ("'尝试调整搜索条件或更换关键词'", "t('pub.emptyListDesc')"),
    ("'未找到匹配结果'", "t('pub.noMatch')"),
    ("'加载失败'", "t('pub.loadFailedTitle')"),
    ("'请稍后重试或联系管理员'", "t('pub.loadFailedDesc')"),
]

RCP_reps = [
    ("'用户主动'", "t('admin.etlview.reasonUserCancel')"),
    ("'管理员强制'", "t('admin.etlview.reasonAdminForce')"),
    ("'任务超时'", "t('admin.etlview.reasonTimeout')"),
    ("'系统关闭'", "t('admin.etlview.reasonSystemShutdown')"),
    ("'其他'", "t('pub.other')"),
    ("'旧数据 (无码)'", "t('admin.etlview.reasonLegacy')"),
]

PPV_reps = [
    ("|| '加载失败'", "|| t('pub.loadFailedTitle')"),
    ("|| '机型数据加载失败'", "|| t('pub.machineDataLoadFailed')"),
    ("label: '替代 OEM'", "label: t('pub.crossReference')"),
    ("label: '适配车型'", "label: t('pub.machineApps')"),
    ("label: '图片'", "label: t('pub.gallery')"),
]

PIV_reps = [
    ("'浏览产品'", "t('pub.browseProducts')"),
    ("'查看目录'", "t('pub.viewCatalog')"),
    ("'查找产品'", "t('pub.findProducts')"),
]

CPV_reps = [
    ("'请输入旧密码'", "t('pub.currentPasswordPlaceholder')"),
    ("'请输入新密码'", "t('pub.newPasswordPlaceholder')"),
    ("'新密码至少 8 个字符'", "t('pub.passwordMinPlaceholder')"),
    ("'新密码不能与旧密码相同'", "t('pub.passwordSameAsOld')"),
    ("'两次输入的新密码不一致'", "t('pub.passwordMismatch')"),
]

APP_reps = [
    ("'分页游标已过期,已重置到第 1 页'", "t('pub.cursorExpired')"),
    ("'分页游标无效,已重置到第 1 页'", "t('pub.cursorInvalid')"),
]

GAL_reps = [
    ("'产品图片'", "t('pub.productImage')"),
]

KPI_reps = [
    ("'KPI 加载失败'", "t('admin.etlview.kpiLoadFailed')"),
]

DM_reps = [
    ("'新增'", "t('common.add')"),
]

MED_reps = [
    ("可空; (name, model) 二者组成 UNIQUE 索引",
     "{{ t('admin.mediasview.uniqueHint') }}"),
]


def apply(path, reps, name):
    s = io.open(path, encoding="utf-8").read()
    fails = []
    for old, new in reps:
        if s.count(old) == 0:
            fails.append(old[:70])
            continue
        s = s.replace(old, new)
    io.open(path, "w", encoding="utf-8", newline="").write(s)
    print("%-26s 未命中 %d" % (name, len(fails)))
    for f in fails:
        print("     -", f)


for p, r, n in [
    (H, H_reps, "AppHeader"), (INQ, INQ_reps, "InquiryApp"), (SV, SV_reps, "SearchView"),
    (ES, ES_reps, "EmptyState"), (RCP, RCP_reps, "EtlReasonCodePie"),
    (PPV, PPV_reps, "PublicProductView"), (PIV, PIV_reps, "PublicInfoView"),
    (CPV, CPV_reps, "ChangePasswordView"), (APP, APP_reps, "App.vue"),
    (GAL, GAL_reps, "GalleryApp"), (KPI, KPI_reps, "EtlKpiCards"),
    (DM, DM_reps, "DictManagerLayout"), (MED, MED_reps, "AdminMediasView"),
]:
    apply(p, r, n)
