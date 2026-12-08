# -*- coding: utf-8 -*-
"""后台 4 页硬编码中文 -> i18n (AdminUsers / AdminTypes / AdminProducts / AdminError)"""
import io

BASE = r"F:\sakurafilter-real\frontend\src\views\admin"
U = BASE + r"\AdminUsersView.vue"
T = BASE + r"\AdminTypesView.vue"
P = BASE + r"\AdminProductsView.vue"
E = BASE + r"\AdminErrorView.vue"

# ==================== AdminUsersView ====================
u = [
    ('<h1 class="text-lg font-medium">用户管理</h1>',
     '<h1 class="text-lg font-medium">{{ t(\'admin.userManage\') }}</h1>'),
    ('<span class="text-xs text-muted">JWT 鉴权 · 仅 admin 角色可管理</span>',
     '<span class="text-xs text-muted">{{ t(\'admin.usersview.string.jwt_admin_only\') }}</span>'),
    ('@click="openCreate">新增用户</el-button>',
     '@click="openCreate">{{ t(\'admin.usersview.title.add_user\') }}</el-button>'),
    ('<div class="cell-username">用户名</div>', '<div class="cell-username">{{ t(\'admin.usersview.string.col_username\') }}</div>'),
    ('<div class="cell-role">角色</div>', '<div class="cell-role">{{ t(\'admin.usersview.string.col_role\') }}</div>'),
    ('<div class="cell-email">邮箱</div>', '<div class="cell-email">{{ t(\'admin.usersview.string.col_email\') }}</div>'),
    ('<div class="cell-status">状态</div>', '<div class="cell-status">{{ t(\'admin.usersview.string.col_status\') }}</div>'),
    ('<div class="cell-last-login">最后登录</div>', '<div class="cell-last-login">{{ t(\'admin.usersview.string.col_last_login\') }}</div>'),
    ('<div class="cell-created">创建时间</div>', '<div class="cell-created">{{ t(\'admin.usersview.string.col_created\') }}</div>'),
    ('<div class="cell-action">操作</div>', '<div class="cell-action">{{ t(\'admin.action\') }}</div>'),
    ('size="small">启用</el-tag>', 'size="small">{{ t(\'admin.usersview.string.active\') }}</el-tag>'),
    ('size="small">禁用</el-tag>', 'size="small">{{ t(\'admin.usersview.string.inactive\') }}</el-tag>'),
    ('@click="openEdit(row)">编辑</el-button>', '@click="openEdit(row)">{{ t(\'admin.edit\') }}</el-button>'),
    ('@click="openReset(row)">重置密码</el-button>', '@click="openReset(row)">{{ t(\'admin.usersview.string.reset_password\') }}</el-button>'),
    ('              >删除</el-button>', '              >{{ t(\'admin.delete\') }}</el-button>'),
    ('            暂无用户数据\n', '            {{ t(\'admin.usersview.string.no_users\') }}\n'),
    # 审计表
    ('>用户名</th>', '>{{ t(\'admin.usersview.string.col_username\') }}</th>'),
    ('>登录时间</th>', '>{{ t(\'admin.usersview.string.col_login_time\') }}</th>'),
    ('>结果</th>', '>{{ t(\'admin.usersview.string.col_result\') }}</th>'),
    ('>失败原因</th>', '>{{ t(\'admin.usersview.string.col_fail_reason\') }}</th>'),
    ('>成功</el-tag>', '>{{ t(\'admin.usersview.string.result_success\') }}</el-tag>'),
    ('>失败</el-tag>', '>{{ t(\'admin.usersview.string.result_fail\') }}</el-tag>'),
    ('暂无审计数据', '{{ t(\'admin.usersview.string.no_audit\') }}'),
    # 弹窗按钮
    ('>取消</el-button>', '>{{ t(\'common.cancel\') }}</el-button>'),
    ('>创建</el-button>', '>{{ t(\'admin.usersview.string.create\') }}</el-button>'),
]

# ==================== AdminTypesView ====================
t_ = [
    # 常量 -> computed (标签需响应语言切换)
    ("const SOURCE_LABEL: Record<string, string> = {\n"
     "  name_table: '名称表精确命中',\n"
     "  regex: '正则兜底',\n"
     "  prefix: 'OEM 前缀家族共识',\n"
     "  unclassified: '待裁决',\n"
     "  unknown: '未知',\n"
     "}",
     "// 标签走 i18n: computed 保证语言切换后即时更新\n"
     "const SOURCE_LABEL = computed<Record<string, string>>(() => ({\n"
     "  name_table: t('admin.typesview.string.source_name_table'),\n"
     "  regex: t('admin.typesview.string.source_regex'),\n"
     "  prefix: t('admin.typesview.string.source_prefix'),\n"
     "  unclassified: t('admin.typesview.string.source_unclassified'),\n"
     "  unknown: t('admin.typesview.string.source_unknown'),\n"
     "}))"),
    ("const REASON_LABEL: Record<string, string> = {\n"
     "  name_missing: '三源皆无名称',\n"
     "  name_generic: '名称不含品类词',\n"
     "}",
     "const REASON_LABEL = computed<Record<string, string>>(() => ({\n"
     "  name_missing: t('admin.typesview.string.reason_name_missing'),\n"
     "  name_generic: t('admin.typesview.string.reason_name_generic'),\n"
     "}))"),
    ("const REASON_HINT: Record<string, string> = {\n"
     "  name_missing: '需补产品名(含品类)',\n"
     "  name_generic: '需把名称改成具体品类',\n"
     "}",
     "const REASON_HINT = computed<Record<string, string>>(() => ({\n"
     "  name_missing: t('admin.typesview.string.hint_name_missing'),\n"
     "  name_generic: t('admin.typesview.string.hint_name_generic'),\n"
     "}))"),
    ("ElMessage.error('导出失败, 请稍后重试')",
     "ElMessage.error(t('admin.typesview.string.export_failed'))"),
    ("ElMessage.success(`分类派生已重跑，本次变更 ${res.changed} 个产品`)",
     "ElMessage.success(t('admin.typesview.string.families_refreshed', { count: res.changed }))"),
    ("ElMessage.error('重跑分类派生失败, 请稍后重试')",
     "ElMessage.error(t('admin.typesview.string.families_refresh_failed'))"),
    # 模板
    ('<span class="text-sm font-medium">产品分类依据</span>',
     '<span class="text-sm font-medium">{{ t(\'admin.typesview.string.basis_title\') }}</span>'),
    ("            共 {{ summary.total.toLocaleString() }} 个产品 · 名称表 {{ (bySource.name_table ?? 0).toLocaleString() }}\n"
     "            · 正则 {{ bySource.regex ?? 0 }} · 前缀推断 {{ bySource.prefix ?? 0 }}\n"
     "            · 待裁决 {{ summary.unclassified }}",
     "            {{ t('admin.typesview.string.basis_summary', {\n"
     "              total: summary.total.toLocaleString(),\n"
     "              nameTable: (bySource.name_table ?? 0).toLocaleString(),\n"
     "              regex: bySource.regex ?? 0,\n"
     "              prefix: bySource.prefix ?? 0,\n"
     "              unclassified: summary.unclassified\n"
     "            }) }}"),
    ("{{ summaryLoading ? '统计中…' : '未取到分类统计' }}",
     "{{ summaryLoading ? t('admin.typesview.string.counting') : t('admin.typesview.string.no_summary') }}"),
    ("({{ REASON_HINT[r.reason] ?? '需人工裁决' }})",
     "({{ REASON_HINT[r.reason] ?? t('admin.typesview.string.need_manual') }})"),
]

# ==================== AdminProductsView ====================
p = [
    ("|| '产品列表加载失败'", "|| t('admin.productsview.string.load_failed')"),
    ("ElMessage.warning('联想加载失败，可继续手动输入并筛选')",
     "ElMessage.warning(t('admin.productsview.string.typeahead_failed'))"),
    ("'当前产品管理读取正式 OEM 目录；新建产品流程需以 OEM NO 1 为锚点接入后开放。'",
     "t('admin.productsview.string.oem_dir_notice')"),
    ("ElMessage.error('加载目录图片失败')",
     "ElMessage.error(t('admin.productsview.string.cat_img_load_failed'))"),
    ("ElMessage.success('目录图片已保存')",
     "ElMessage.success(t('admin.productsview.string.cat_img_saved'))"),
    ("ElMessage.error('目录图片保存失败')",
     "ElMessage.error(t('admin.productsview.string.cat_img_save_failed'))"),
    ("ElMessage.success('目录图片已删除')",
     "ElMessage.success(t('admin.productsview.string.cat_img_deleted'))"),
    ("ElMessage.error('目录图片删除失败')",
     "ElMessage.error(t('admin.productsview.string.cat_img_delete_failed'))"),
    ("ElMessage.error('加载目录编辑数据失败')",
     "ElMessage.error(t('admin.productsview.string.cat_edit_load_failed'))"),
    ("ElMessage.success('目录覆盖值已保存')",
     "ElMessage.success(t('admin.productsview.string.cat_override_saved'))"),
    ("ElMessage.warning('目录已被其他用户修改，请关闭后重新打开再保存')",
     "ElMessage.warning(t('admin.productsview.string.cat_override_conflict'))"),
    ("ElMessage.error('目录覆盖值保存失败')",
     "ElMessage.error(t('admin.productsview.string.cat_override_save_failed'))"),
    ("|| '历史加载失败'", "|| t('admin.productsview.string.history_load_failed')"),
    ("ElMessage.warning('请至少选择 2 个 OEM 目录记录进行对比')",
     "ElMessage.warning(t('admin.productsview.string.compare_min'))"),
    ("ElMessage.warning('最多只能对比 6 个 OEM 目录记录')",
     "ElMessage.warning(t('admin.productsview.string.compare_max'))"),
    # 模板
    ('placeholder="MR.1（待客户定义）"',
     ':placeholder="t(\'admin.productsview.string.placeholder_mr1\')"'),
    ('<div class="text-sm font-medium">文本字段</div>',
     '<div class="text-sm font-medium">{{ t(\'admin.productsview.string.text_fields\') }}</div>'),
    ('<div class="text-sm font-medium">尺寸范围 (mm)</div>',
     '<div class="text-sm font-medium">{{ t(\'admin.productsview.string.size_range\') }}</div>'),
    ('<span class="text-xs text-muted">容差 (mm):</span>',
     '<span class="text-xs text-muted">{{ t(\'admin.productsview.string.tolerance_mm\') }}</span>'),
    ('<div class="text-sm font-medium">车型适配</div>',
     '<div class="text-sm font-medium">{{ t(\'admin.productsview.string.machine_app\') }}</div>'),
    ('@click="clearFilters">清空</el-button>',
     '@click="clearFilters">{{ t(\'admin.productsview.string.clear\') }}</el-button>'),
    ('@click="drawerOpen = false">取消</el-button>',
     '@click="drawerOpen = false">{{ t(\'common.cancel\') }}</el-button>'),
    ('@click="applyAdv">应用</el-button>',
     '@click="applyAdv">{{ t(\'admin.productsview.string.apply\') }}</el-button>'),
    ("{{ loading ? '重试中…' : '重试' }}",
     "{{ loading ? t('pub.retrying') : t('admin.retry') }}"),
]

# ==================== AdminErrorView ====================
e = [
    ("await ElMessageBox.confirm('确认清空所有错误日志? 此操作不可恢复。', '清空确认', {\n"
     "      type: 'warning',\n"
     "      confirmButtonText: '确认清空',\n"
     "      cancelButtonText: '取消',\n"
     "    })",
     "await ElMessageBox.confirm(\n"
     "      t('admin.errorview.string.clear_confirm_body'),\n"
     "      t('admin.errorview.string.clear_confirm_title'),\n"
     "      {\n"
     "        type: 'warning',\n"
     "        confirmButtonText: t('admin.errorview.string.clear_confirm_ok'),\n"
     "        cancelButtonText: t('common.cancel'),\n"
     "      }\n"
     "    )"),
    ("          批次 6c — 前端错误监控 (离线优先, localStorage 持久化, 最多 200 条)\n",
     "          {{ t('admin.errorview.string.subtitle') }}\n"),
    ('        >触发测试错误</button>', '        >{{ t(\'admin.errorview.string.trigger_test_error\') }}</button>'),
    ('        >触发 Promise 拒绝</button>', '        >{{ t(\'admin.errorview.string.trigger_promise\') }}</button>'),
    ('        >触发消息</button>', '        >{{ t(\'admin.errorview.string.trigger_message\') }}</button>'),
    ('        >↻ 刷新</button>', '        >{{ t(\'admin.errorview.string.refresh\') }}</button>'),
    ('        >导出 JSON</button>', '        >{{ t(\'admin.errorview.string.export_json\') }}</button>'),
    ('        >清空</button>', '        >{{ t(\'admin.errorview.string.clear\') }}</button>'),
    ('aria-label="自动刷新间隔"', ':aria-label="t(\'admin.errorview.string.auto_refresh_interval\')"'),
    ('<option :value="0">手动</option>', '<option :value="0">{{ t(\'admin.errorview.string.manual\') }}</option>'),
    ('<div class="text-xs text-muted">总计</div>',
     '<div class="text-xs text-muted">{{ t(\'admin.errorview.string.total\') }}</div>'),
    ('<label class="text-xs text-muted">级别:</label>',
     '<label class="text-xs text-muted">{{ t(\'admin.errorview.string.level\') }}</label>'),
    ('aria-label="按级别筛选"', ':aria-label="t(\'admin.errorview.string.filter_by_level\')"'),
    ('<option value="all">全部</option>', '<option value="all">{{ t(\'admin.errorview.string.all\') }}</option>'),
    ('placeholder="搜索 message / type / tags…"',
     ':placeholder="t(\'admin.errorview.string.search_placeholder\')"'),
    ('aria-label="搜索错误"', ':aria-label="t(\'admin.errorview.string.search_aria\')"'),
    ('<span class="text-xs text-muted">显示 {{ filtered.length }} / {{ events.length }}</span>',
     '<span class="text-xs text-muted">{{ t(\'admin.errorview.string.showing\', { shown: filtered.length, total: events.length }) }}</span>'),
    ("          暂无错误日志\n", "          {{ t('admin.errorview.string.no_events') }}\n"),
    ("          ← 选择左侧事件查看详情\n", "          {{ t('admin.errorview.string.select_hint') }}\n"),
    ('            >复制 JSON</button>', '            >{{ t(\'admin.errorview.string.copy_json\') }}</button>'),
    ('<dt class="inline text-muted">时间: </dt>', '<dt class="inline text-muted">{{ t(\'admin.errorview.string.time\') }}</dt>'),
    ('<dt class="inline text-muted">类型: </dt>', '<dt class="inline text-muted">{{ t(\'admin.errorview.string.type\') }}</dt>'),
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
        print("   -", f)


apply(U, u, "AdminUsersView")
apply(T, t_, "AdminTypesView")
apply(P, p, "AdminProductsView")
apply(E, e, "AdminErrorView")
