# -*- coding: utf-8 -*-
"""公开页残留 script 中文 -> i18n (PublicSearchView + AggregateSearchView)

涉及两处"模块级常量数组"需改 computed: 否则语言切换后 placeholder 不更新。
"""
import io

BASE = r"F:\sakurafilter-real\frontend\src\views\public"
PS = BASE + r"\PublicSearchView.vue"
AG = BASE + r"\AggregateSearchView.vue"

# ============ PublicSearchView ============
ps_reps = [
    # fields 常量 -> computed (placeholder 走 i18n)
    (
        "const fields = [\n"
        "  { key: 'oemBrand',     label: 'OEM Brand',      placeholder: 'e.g. MANN, Bosch, CAT',  typeaheadField: 'oem-brand' },\n"
        "  { key: 'oemNo3',       label: 'OEM 3 NO.',      placeholder: 'e.g. 207-60... (交叉引用)', typeaheadField: 'oem-no3' },\n"
        "  { key: 'machineBrand', label: 'Machine Brand',  placeholder: 'e.g. Caterpillar, JCB',  typeaheadField: 'machine-brand' },\n"
        "  { key: 'machineModel', label: 'Machine Model',  placeholder: '机型',                   typeaheadField: 'machine-model' },\n"
        "  { key: 'modelName',    label: 'Model Name',     placeholder: '型号名',                 typeaheadField: 'model-name' },\n"
        "  { key: 'engineBrand',  label: 'Engine Brand',   placeholder: '发动机品牌',             typeaheadField: 'engine-brand' },\n"
        "  { key: 'engineType',   label: 'Engine Type',    placeholder: '发动机型号',             typeaheadField: 'engine-type' }\n"
        "] as const",
        "// placeholder 走 i18n: 用 computed 保证语言切换后即时更新 (模块级常量会冻结)\n"
        "const fields = computed(() => [\n"
        "  { key: 'oemBrand',     label: 'OEM Brand',      placeholder: 'e.g. MANN, Bosch, CAT',  typeaheadField: 'oem-brand' },\n"
        "  { key: 'oemNo3',       label: 'OEM 3 NO.',      placeholder: t('pub.phOemNo3'),        typeaheadField: 'oem-no3' },\n"
        "  { key: 'machineBrand', label: 'Machine Brand',  placeholder: 'e.g. Caterpillar, JCB',  typeaheadField: 'machine-brand' },\n"
        "  { key: 'machineModel', label: 'Machine Model',  placeholder: t('pub.phMachineModel'),  typeaheadField: 'machine-model' },\n"
        "  { key: 'modelName',    label: 'Model Name',     placeholder: t('pub.phModelName'),     typeaheadField: 'model-name' },\n"
        "  { key: 'engineBrand',  label: 'Engine Brand',   placeholder: t('pub.phEngineBrand'),   typeaheadField: 'engine-brand' },\n"
        "  { key: 'engineType',   label: 'Engine Type',    placeholder: t('pub.phEngineType'),    typeaheadField: 'engine-type' }\n"
        "] as const)",
    ),
    # script 内访问需 .value
    ("const filled = fields.find(f => form[f.key])",
     "const filled = fields.value.find(f => form[f.key])"),
    ("  fields.reduce((acc, f) => acc + (form[f.key] ? 1 : 0), 0)",
     "  fields.value.reduce((acc, f) => acc + (form[f.key] ? 1 : 0), 0)"),
    ("  for (const f of fields) {", "  for (const f of fields.value) {"),
    ("  for (const f of fields) form[f.key] = ''",
     "  for (const f of fields.value) form[f.key] = ''"),
    ("  const filled = fields.filter(f => form[f.key])",
     "  const filled = fields.value.filter(f => form[f.key])"),
    # 错误文案
    ("|| e?.message || '搜索失败'", "|| e?.message || t('pub.searchFailed')"),
    # SEO
    (
        "  const title = filled\n"
        "    ? `搜索: ${filled.slice(0, 60)} - SakuraFilter`\n"
        "    : '产品搜索 - SakuraFilter'",
        "  const title = filled\n"
        "    ? t('pub.seoTitleWithKeyword', { keyword: filled.slice(0, 60) })\n"
        "    : t('pub.seoTitleDefault')",
    ),
    (
        "  ensureMeta('description', filled\n"
        "    ? `共 ${total.value} 条结果 (${elapsedMs.value}ms). ${filled}`\n"
        "    : '多字段模糊搜索滤芯产品')",
        "  ensureMeta('description', filled\n"
        "    ? t('pub.seoDescWithTotal', { total: total.value, ms: elapsedMs.value, filled })\n"
        "    : t('pub.seoDescDefault'))",
    ),
]

# ============ AggregateSearchView ============
ag_reps = [
    (
        "const EIGHT_FIELDS: ReadonlyArray<{ key: EightFieldKey; label: string; placeholder: string }> = [\n"
        "  { key: 'oemBrand',     label: 'OEM Brand',     placeholder: 'e.g. MANN, Bosch, CAT' },\n"
        "  { key: 'oemNo2',       label: 'OEM 2 NO.',     placeholder: '产品自身 OEM 2 编号' },\n"
        "  { key: 'oemNo3',       label: 'OEM 3 NO.',     placeholder: 'e.g. 207-60... (交叉引用)' },\n"
        "  { key: 'machineBrand', label: 'Machine Brand', placeholder: 'e.g. Caterpillar, JCB' },\n"
        "  { key: 'machineModel', label: 'Machine Model', placeholder: '机型' },\n"
        "  { key: 'modelName',    label: 'Model Name',    placeholder: '型号名' },\n"
        "  { key: 'engineBrand',  label: 'Engine Brand',  placeholder: '发动机品牌' },\n"
        "  { key: 'engineType',   label: 'Engine Type',   placeholder: '发动机型号' }\n"
        "]",
        "// placeholder 走 i18n: 用 computed 保证语言切换后即时更新 (模块级常量会冻结)\n"
        "const EIGHT_FIELDS = computed<ReadonlyArray<{ key: EightFieldKey; label: string; placeholder: string }>>(() => [\n"
        "  { key: 'oemBrand',     label: 'OEM Brand',     placeholder: 'e.g. MANN, Bosch, CAT' },\n"
        "  { key: 'oemNo2',       label: 'OEM 2 NO.',     placeholder: t('pub.phOemNo2') },\n"
        "  { key: 'oemNo3',       label: 'OEM 3 NO.',     placeholder: t('pub.phOemNo3') },\n"
        "  { key: 'machineBrand', label: 'Machine Brand', placeholder: 'e.g. Caterpillar, JCB' },\n"
        "  { key: 'machineModel', label: 'Machine Model', placeholder: t('pub.phMachineModel') },\n"
        "  { key: 'modelName',    label: 'Model Name',    placeholder: t('pub.phModelName') },\n"
        "  { key: 'engineBrand',  label: 'Engine Brand',  placeholder: t('pub.phEngineBrand') },\n"
        "  { key: 'engineType',   label: 'Engine Type',   placeholder: t('pub.phEngineType') }\n"
        "])",
    ),
    ("const hasEightField = computed(() => EIGHT_FIELDS.some((f) => !!advancedForm[f.key].trim()))",
     "const hasEightField = computed(() => EIGHT_FIELDS.value.some((f) => !!advancedForm[f.key].trim()))"),
    ("  for (const f of EIGHT_FIELDS) {", "  for (const f of EIGHT_FIELDS.value) {"),
    ("  for (const f of EIGHT_FIELDS) advancedForm[f.key] = ''",
     "  for (const f of EIGHT_FIELDS.value) advancedForm[f.key] = ''"),
    # ElMessage
    ("ElMessage.warning('请粘贴 OEM 编号')",
     "ElMessage.warning(t('pub.batchPasteRequired'))"),
    ("ElMessage.error(`最多 500 个 OEM, 当前 ${oems.length}`)",
     "ElMessage.error(t('pub.batchTooMany', { count: oems.length }))"),
    ("batchError.value = e?.message || '批量查询失败'",
     "batchError.value = e?.message || t('pub.batchQueryFailed')"),
    ("ElMessage.warning('快捷添加需要管理员登录, 正在跳转登录页')",
     "ElMessage.warning(t('pub.quickAddNeedLogin'))"),
    ("|| e?.message || '搜索失败'", "|| e?.message || t('pub.searchFailed')"),
    (
        "ElMessage.warning('聚合搜索 API 暂不可用,已降级到基础搜索 (不展示 OEM 交叉引用详情)')",
        "ElMessage.warning(t('pub.aggDegraded'))",
    ),
]


def apply(path, reps):
    s = io.open(path, encoding="utf-8").read()
    fails = []
    for old, new in reps:
        if s.count(old) == 0:
            fails.append(old.split("\n")[0][:70])
            continue
        s = s.replace(old, new)
    io.open(path, "w", encoding="utf-8", newline="").write(s)
    print(path.split("\\")[-1], "未命中:", len(fails))
    for f in fails:
        print("   -", f)


apply(PS, ps_reps)
apply(AG, ag_reps)
