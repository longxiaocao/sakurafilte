# -*- coding: utf-8 -*-
"""AdminProductFormView.vue: ElMessage/ElMessageBox 文案 -> i18n"""
import io

VUE = r"F:\sakurafilter-real\frontend\src\views\admin\AdminProductFormView.vue"
P = "admin.productformview"

reps = [
    # 1. MR.1 校验消息
    ("message: 'MR.1 必须为 1-10 位字母+数字'",
     "message: t('%s.error.mr1_format')" % P),

    # 2. 切换 OEM 3 确认框
    (
        "        `切换 OEM 3 将导致现有主图 (关联 OEM 3: ${existingPrimary.oemNo3}) 不再匹配。\\n` +\n"
        "        `旧主图不会自动删除, 重新上传会以新 OEM 3 命名写入新文件。\\n` +\n"
        "        `是否继续切换?`,\n"
        "        '切换主图 OEM 3',\n"
        "        { confirmButtonText: '继续切换', cancelButtonText: '取消', type: 'warning' }",
        "        t('%s.confirm.oem3_switch_body', { oem3: existingPrimary.oemNo3 }),\n"
        "        t('%s.confirm.oem3_switch_title'),\n"
        "        {\n"
        "          confirmButtonText: t('%s.confirm.continue_switch'),\n"
        "          cancelButtonText: t('common.cancel'),\n"
        "          type: 'warning'\n"
        "        }" % (P, P, P),
    ),

    # 3. 切换成功提示
    ("ElMessage.info('已切换 OEM 3, 请重新上传主图以匹配新关联')",
     "ElMessage.info(t('%s.success.oem3_switched'))" % P),

    # 4. 加载失败
    ("|| e?.message || '产品加载失败'",
     "|| e?.message || t('%s.error.load_failed')" % P),

    # 5. 表单校验失败
    ("ElMessage.error('表单校验未通过，请检查 OEM NO 1 和 MR.1 格式')",
     "ElMessage.error(t('%s.error.validation_failed'))" % P),

    # 6. 草稿恢复确认框
    (
        "              '检测到本地草稿 (您之前填写的数据), 是否恢复?\\n点击\"恢复\"将用草稿覆盖当前表单, 点击\"放弃\"将加载服务器最新数据',\n"
        "              '数据冲突恢复',\n"
        "              { confirmButtonText: '恢复草稿', cancelButtonText: '放弃草稿', type: 'warning' }",
        "              t('%s.string.draft_confirm_body'),\n"
        "              t('%s.string.conflict_recover_title'),\n"
        "              {\n"
        "                confirmButtonText: t('%s.string.restore_draft'),\n"
        "                cancelButtonText: t('%s.string.discard_draft'),\n"
        "                type: 'warning'\n"
        "              }" % (P, P, P, P),
    ),

    # 7-8. 草稿恢复/放弃提示
    ("ElMessage.success('已恢复本地草稿, 请检查后重新保存')",
     "ElMessage.success(t('%s.success.draft_restored'))" % P),
    ("ElMessage.info('已放弃本地草稿, 加载服务器最新数据')",
     "ElMessage.info(t('%s.success.draft_discarded'))" % P),

    # 9. 主图暂存
    ("ElMessage.success('主图已暂存，将随产品一起保存')",
     "ElMessage.success(t('%s.success.main_image_staged'))" % P),

    # 10. OEM NO 1 缺失 (2 处)
    ("ElMessage.error('OEM NO 1 缺失，无法上传图片')",
     "ElMessage.error(t('%s.error.oem_no1_missing'))" % P),

    # 11. 请先选择 OEM 3
    ("ElMessage.error('请先选择主图关联的 OEM 3')",
     "ElMessage.error(t('%s.warning.select_oem3_first'))" % P),

    # 12. 主图上传成功
    ("ElMessage.success('主图上传成功')",
     "ElMessage.success(t('%s.success.main_image_uploaded'))" % P),

    # 13. slot 越界
    ("ElMessage.error(`详情图 slot 必须在 2-6 之间 (当前 ${slot})`)",
     "ElMessage.error(t('%s.error.slot_out_of_range', { slot }))" % P),

    # 14. 详情图暂存
    ("ElMessage.success(`详情图 slot ${slot} 已暂存，将随产品一起保存`)",
     "ElMessage.success(t('%s.success.detail_image_staged', { slot }))" % P),

    # 15. 详情图上传成功
    ("ElMessage.success(`详情图 slot ${slot} 上传成功`)",
     "ElMessage.success(t('%s.string.slot_slot_uploaded', { slot }))" % P),

    # 16. 主图删除
    ("ElMessage.success('主图已删除')",
     "ElMessage.success(t('%s.success.main_image_deleted'))" % P),

    # 17. 详情图删除
    ("ElMessage.success(`详情图 slot ${slot} 已删除`)",
     "ElMessage.success(t('%s.string.slot_slot_deleted', { slot }))" % P),

    # 18. 尺寸标注线开关
    ("ElMessage.success(show ? '已开启尺寸标注线' : '已关闭尺寸标注线')",
     "ElMessage.success(show ? t('%s.success.dim_line_on') : t('%s.success.dim_line_off'))" % (P, P)),

    # 19. 模板里的"取消"
    ('<el-button v-else @click="emit(\'cancel\')" size="small">取消</el-button>',
     '<el-button v-else @click="emit(\'cancel\')" size="small">{{ t(\'common.cancel\') }}</el-button>'),

    # 20. 完整产品信息
    ("{{ props.embedded ? '完整产品信息' :",
     "{{ props.embedded ? t('%s.string.full_product_info') :" % P),
]

s = io.open(VUE, encoding="utf-8").read()
fails = []
for old, new in reps:
    c = s.count(old)
    if c == 0:
        fails.append(old[:70])
        continue
    s = s.replace(old, new)

io.open(VUE, "w", encoding="utf-8", newline="").write(s)
print("未命中:", len(fails))
for f in fails:
    print("   -", f)
