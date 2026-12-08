# -*- coding: utf-8 -*-
"""最后一批后台页 + ErrorBoundary i18n"""
import io

BASE = r"F:\sakurafilter-real\frontend\src\views\admin"
PERF = BASE + r"\AdminPerfView.vue"
OCC = BASE + r"\AdminOemCatalogCompareView.vue"
ALERT = BASE + r"\AdminAlertsView.vue"
QUAL = BASE + r"\AdminOemQualityView.vue"
CAT = BASE + r"\AdminOemCatalogView.vue"
ETL = BASE + r"\AdminEtlView.vue"
SITE = BASE + r"\AdminSiteContentView.vue"
STOR = BASE + r"\AdminStorageView.vue"
CMP = BASE + r"\AdminCompareView.vue"
EB = r"F:\sakurafilter-real\frontend\src\components\ErrorBoundary.vue"

PERF_reps = [
    ("          P5.5 后端性能埋点 — P50/P95/P99 + 错误率 + 健康探针 + Token 轮转状态\n",
     "          {{ t('admin.perfview.string.subtitle') }}\n"),
    ('<h2 class="text-base font-medium mb-3">响应时间 (最近 {{ perf?.sampleCount ?? 0 }} 条样本)</h2>',
     '<h2 class="text-base font-medium mb-3">{{ t(\'admin.perfview.string.response_time\', { count: perf?.sampleCount ?? 0 }) }}</h2>'),
    ('<div class="text-xs text-muted mb-1">P50 (中位数)</div>',
     '<div class="text-xs text-muted mb-1">{{ t(\'admin.perfview.string.p50_median\') }}</div>'),
    ('<div class="mb-2">暂无数据</div>',
     '<div class="mb-2">{{ t(\'common.noData\') }}</div>'),
    ('<div class="text-xs text-muted mb-1">错误请求</div>',
     '<div class="text-xs text-muted mb-1">{{ t(\'admin.perfview.string.error_requests\') }}</div>'),
    ('<h2 class="text-base font-medium mb-3">X-Admin-Token 轮转状态</h2>',
     '<h2 class="text-base font-medium mb-3">{{ t(\'admin.perfview.string.token_rotation\') }}</h2>'),
    ("{{ auth.currentPrefix }}…({{ auth.currentLen }} 字)",
     "{{ t('admin.perfview.string.token_preview', { prefix: auth.currentPrefix, len: auth.currentLen }) }}"),
    ("{{ auth.previousLen }} 字 (过渡期)",
     "{{ t('admin.perfview.string.previous_token_len', { len: auth.previousLen }) }}"),
    ('<span v-else class="text-green-600">无 (稳定期)</span>',
     '<span v-else class="text-green-600">{{ t(\'admin.perfview.string.no_previous_token\') }}</span>'),
    ('<div class="text-xs text-muted mb-1">上次轮转时间</div>',
     '<div class="text-xs text-muted mb-1">{{ t(\'admin.perfview.string.last_rotated\') }}</div>'),
]

OCC_reps = [
    ("  { key: 'type', label: '类型' }", "  { key: 'type', label: t('pub.field.type') }"),
    ("|| 'OEM 目录对比加载失败'", "|| t('admin.oemcatalogcompareview.load_failed')"),
    ('        返回产品管理', '        {{ t(\'admin.oemcatalogcompareview.back_to_products\') }}'),
    ('        OEM 目录批量对比', '        {{ t(\'admin.oemcatalogcompareview.title\') }}'),
    ('{{ items.length }} / {{ oemNo1.length }} 个目录记录已匹配',
     '{{ t(\'admin.oemcatalogcompareview.matched\', { matched: items.length, total: oemNo1.length }) }}'),
    ('        加载中…', '        {{ t(\'pub.loading\') }}'),
    ('        至少需要选择 2 个 OEM 目录记录才能开始对比。',
     '        {{ t(\'admin.oemcatalogcompareview.need_two\') }}'),
    ('未匹配 {{ notFound.length }} 个 OEM 编号',
     '{{ t(\'admin.oemcatalogcompareview.not_found\', { count: notFound.length }) }}'),
    ('当前只匹配到 {{ items.length }} 个目录记录，至少需要 2 个匹配项才能对比。',
     '{{ t(\'admin.oemcatalogcompareview.need_two_matched\', { count: items.length }) }}'),
]

ALERT_reps = [
    ("|| '告警历史加载失败'", "|| t('admin.alertsview.history_load_failed')"),
    ("|| '告警统计加载失败, 不影响主表'", "|| t('admin.alertsview.stats_load_failed')"),
    ("'启用' :", "t('admin.usersview.string.active') :"),
    ("'禁用'", "t('admin.usersview.string.inactive')"),
    ("'[Test] 手动测试告警'", "t('admin.alertsview.test_alert_subject')"),
    ("'告警系统未启用 (alert.enabled=false)'", "t('admin.alertsview.alert_disabled')"),
    ("'无可用渠道 (请配置 alert.webhook_url 等)'", "t('admin.alertsview.no_channel')"),
    ("`测试告警已发送: ${r.sentCount} 个渠道成功`",
     "t('admin.alertsview.test_sent', { count: r.sentCount })"),
    ("`测试告警失败: ${r.failedCount} 个渠道失败`",
     "t('admin.alertsview.test_failed', { count: r.failedCount })"),
]

QUAL_reps = [
    ("'数据质量加载失败，请稍后重试'", "t('admin.oemqualityview.load_failed')"),
    ('        OEM 数据质量', '        {{ t(\'admin.oemqualityview.title\') }}'),
    ('        只读查看导入异常，不自动补全 OEM NO 1。',
     '        {{ t(\'admin.oemqualityview.subtitle\') }}'),
    ('label="刷新"', ':label="t(\'common.refresh\')"'),
    ('placeholder="批次"', ':placeholder="t(\'admin.oemqualityview.batch\')"'),
    ('label="仅格式差异"', ':label="t(\'admin.oemqualityview.only_format_diff\')"'),
    ('label="真实值冲突"', ':label="t(\'admin.oemqualityview.real_conflict\')"'),
    ('placeholder="冲突分类"', ':placeholder="t(\'admin.oemqualityview.conflict_type\')"'),
]

CAT_reps = [
    ("'OEM 目录暂不可用'", "t('admin.oemcatalogview.unavailable')"),
    ("'加载 OEM 详情失败'", "t('admin.oemcatalogview.detail_load_failed')"),
    ("'加载交叉号失败'", "t('admin.oemcatalogview.xref_load_failed')"),
    ("'加载机型适配失败'", "t('admin.oemcatalogview.machine_load_failed')"),
    ('        产品管理', '        {{ t(\'admin.oemcatalogview.title\') }}'),
    ('        以 OEM NO 1 为唯一锚点；当前正式数据只读，MR.1 尚未定义。',
     '        {{ t(\'admin.oemcatalogview.subtitle\') }}'),
    ('label="刷新"', ':label="t(\'common.refresh\')"'),
    ('placeholder="搜索 OEM NO 1 或产品名称"',
     ':placeholder="t(\'admin.oemcatalogview.search_placeholder\')"'),
]

ETL_reps = [
    ("'全量重建将清空 Meilisearch 全部文档并从 PostgreSQL 重新同步, 期间搜索将短暂不可用。是否继续?'",
     "t('admin.etlview.reindex_confirm_body')"),
    ("'危险操作确认'", "t('admin.etlview.danger_confirm_title')"),
    ("'全量重建已被取消'", "t('admin.etlview.reindex_cancelled')"),
    ("`全量重建失败: ${r.error}`", "t('admin.etlview.reindex_failed_detail', { error: r.error })"),
    ("`全量重建完成: ${r.message}`", "t('admin.etlview.reindex_done', { message: r.message })"),
    ("'已有 ETL 任务在运行, 请等待完成后再触发全量重建'",
     "t('admin.etlview.reindex_busy')"),
    ("'未知错误'", "t('admin.etlview.unknown_error')"),
    ("'全量重建失败'", "t('admin.etlview.reindex_failed')"),
]

SITE_reps = [
    ('placeholder="https://.../logo.png (留空用默认)"',
     ':placeholder="t(\'admin.sitecontentview.logo_placeholder\')"'),
    ('placeholder="公司介绍 / 业务说明"',
     ':placeholder="t(\'admin.sitecontentview.about_placeholder\')"'),
    ('placeholder="联系方式 / 地址 / 邮箱 / 电话"',
     ':placeholder="t(\'admin.sitecontentview.contact_placeholder\')"'),
    ('placeholder="新闻标题"', ':placeholder="t(\'admin.sitecontentview.news_title_placeholder\')"'),
    ('placeholder="发布日期"', ':placeholder="t(\'admin.sitecontentview.news_date_placeholder\')"'),
    ('placeholder="新闻正文"', ':placeholder="t(\'admin.sitecontentview.news_body_placeholder\')"'),
]

STOR_reps = [
    ("'MinIO (自托管)'", "t('admin.storageview.minio')"),
    ("'阿里云 OSS'", "t('admin.storageview.oss')"),
    ("'Cloudflare R2 (推荐外贸)'", "t('admin.storageview.r2')"),
    ('placeholder="https://img.yoursite.com (可选, CDN 加速)"',
     ':placeholder="t(\'admin.storageview.cdn_placeholder\')"'),
    ('placeholder="https://pub-xxx.r2.dev (可选)"',
     ':placeholder="t(\'admin.storageview.r2_placeholder\')"'),
]

CMP_reps = [
    ('        最多 {{ MAX_COMPARE }} 个', '        {{ t(\'admin.compareview.max_hint\', { max: MAX_COMPARE }) }}'),
    ('          加入', '          {{ t(\'pub.addCompare\') }}'),
    ('          暂无对比产品', '          {{ t(\'admin.compareview.empty\') }}'),
    ('          从产品列表勾选 2-6 个 → 批量对比, 或在 URL 加',
     '          {{ t(\'admin.compareview.empty_hint\') }}'),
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
            fails.append(old[:72])
            continue
        s = s.replace(old, new)
    io.open(path, "w", encoding="utf-8", newline="").write(s)
    print("%-28s 未命中 %d" % (name, len(fails)))
    for f in fails:
        print("     -", f)


for p, r, n in [
    (PERF, PERF_reps, "AdminPerfView"), (OCC, OCC_reps, "AdminOemCatalogCompareView"),
    (ALERT, ALERT_reps, "AdminAlertsView"), (QUAL, QUAL_reps, "AdminOemQualityView"),
    (CAT, CAT_reps, "AdminOemCatalogView"), (ETL, ETL_reps, "AdminEtlView"),
    (SITE, SITE_reps, "AdminSiteContentView"), (STOR, STOR_reps, "AdminStorageView"),
    (CMP, CMP_reps, "AdminCompareView"), (EB, EB_reps, "ErrorBoundary"),
]:
    apply(p, r, n)
