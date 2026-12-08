# -*- coding: utf-8 -*-
"""补齐 batch1 未命中的锚点"""
import io

BASE = r"F:\sakurafilter-real\frontend\src\views\admin"
U = BASE + r"\AdminUsersView.vue"
P = BASE + r"\AdminProductsView.vue"

u = [
    ('<div class="cell-login-at">登录时间</div>',
     '<div class="cell-login-at">{{ t(\'admin.usersview.string.col_login_time\') }}</div>'),
    ('<div class="cell-status">结果</div>',
     '<div class="cell-status">{{ t(\'admin.usersview.string.col_result\') }}</div>'),
    ('<div class="cell-reason">失败原因</div>',
     '<div class="cell-reason">{{ t(\'admin.usersview.string.col_fail_reason\') }}</div>'),
    ('<div class="cell-username">用户名</div>',
     '<div class="cell-username">{{ t(\'admin.usersview.string.col_username\') }}</div>'),
]

p = [
    ("|| '加载目录图片失败'", "|| t('admin.productsview.string.cat_img_load_failed')"),
    ("|| '目录图片保存失败'", "|| t('admin.productsview.string.cat_img_save_failed')"),
    ("|| '目录图片删除失败'", "|| t('admin.productsview.string.cat_img_delete_failed')"),
    ("|| '加载目录编辑数据失败'", "|| t('admin.productsview.string.cat_edit_load_failed')"),
    ("ElMessage.error('目录已被其他用户修改，请关闭后重新打开再保存')",
     "ElMessage.error(t('admin.productsview.string.cat_override_conflict'))"),
    ("|| '目录覆盖值保存失败'", "|| t('admin.productsview.string.cat_override_save_failed')"),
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
    print("%-22s 未命中 %d" % (name, len(fails)))
    for f in fails:
        print("   -", f)


apply(U, u, "AdminUsersView")
apply(P, p, "AdminProductsView")
