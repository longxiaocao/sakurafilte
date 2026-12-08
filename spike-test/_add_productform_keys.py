# -*- coding: utf-8 -*-
"""为 admin.productformview 补齐 ElMessage/ElMessageBox 文案键 (中英同步)"""
import io

ZH = r"F:\sakurafilter-real\frontend\src\i18n\locales\zh-CN.ts"
EN = r"F:\sakurafilter-real\frontend\src\i18n\locales\en-US.ts"

# ---- zh ----
zh_edits = [
    # error 块: 追加 5 个
    (
        "      error: {\n"
        "        data_has_been_modified_by: '数据已被其他管理员修改, 请刷新后重试',\n"
        "        product_already_exists_please: '产品已存在, 请检查 OEM 号',",
        "      error: {\n"
        "        data_has_been_modified_by: '数据已被其他管理员修改, 请刷新后重试',\n"
        "        product_already_exists_please: '产品已存在, 请检查 OEM 号',\n"
        "        mr1_format: 'MR.1 必须为 1-10 位字母+数字',\n"
        "        load_failed: '产品加载失败',\n"
        "        validation_failed: '表单校验未通过，请检查 OEM NO 1 和 MR.1 格式',\n"
        "        oem_no1_missing: 'OEM NO 1 缺失，无法上传图片',\n"
        "        slot_out_of_range: '详情图 slot 必须在 2-6 之间 (当前 {slot})',",
    ),
    # string 块: slot 文案补"详情图" + 追加草稿冲突相关
    (
        "        slot_slot_uploaded: 'Slot {slot} 上传成功',\n"
        "        slot_slot_deleted: 'Slot {slot} 已删除',",
        "        slot_slot_uploaded: '详情图 slot {slot} 上传成功',\n"
        "        slot_slot_deleted: '详情图 slot {slot} 已删除',",
    ),
    (
        "        back_to_list: '返回列表',\n"
        "        load_failed_subtitle: '无法加载产品数据, 请重试或返回列表',",
        "        back_to_list: '返回列表',\n"
        "        load_failed_subtitle: '无法加载产品数据, 请重试或返回列表',\n"
        "        restore: '恢复',\n"
        "        discard: '放弃',\n"
        "        conflict_recover_title: '数据冲突恢复',\n"
        "        restore_draft: '恢复草稿',\n"
        "        discard_draft: '放弃草稿',",
    ),
    # success 块: 追加
    (
        "      success: {\n"
        "        saved: '已保存',\n"
        "        created: '已创建',",
        "      success: {\n"
        "        saved: '已保存',\n"
        "        created: '已创建',\n"
        "        oem3_switched: '已切换 OEM 3, 请重新上传主图以匹配新关联',\n"
        "        draft_restored: '已恢复本地草稿, 请检查后重新保存',\n"
        "        draft_discarded: '已放弃本地草稿, 加载服务器最新数据',\n"
        "        main_image_staged: '主图已暂存，将随产品一起保存',\n"
        "        main_image_uploaded: '主图上传成功',\n"
        "        main_image_deleted: '主图已删除',\n"
        "        detail_image_staged: '详情图 slot {slot} 已暂存，将随产品一起保存',\n"
        "        dim_line_on: '已开启尺寸标注线',\n"
        "        dim_line_off: '已关闭尺寸标注线',",
    ),
    # warning 块: 追加
    (
        "      warning: {\n"
        "        please_first_save_product_then: '请先保存产品再上传图片',",
        "      warning: {\n"
        "        please_first_save_product_then: '请先保存产品再上传图片',\n"
        "        select_oem3_first: '请先选择主图关联的 OEM 3',",
    ),
    # 新增 confirm 块 (放在 error 之前, 保持字母序)
    (
        "    productformview: {\n      error: {",
        "    productformview: {\n"
        "      confirm: {\n"
        "        oem3_switch_title: '切换主图 OEM 3',\n"
        "        oem3_switch_body: '切换 OEM 3 将导致现有主图 (关联 OEM 3: {oem3}) 不再匹配。\\n'\n"
        "          + '旧主图不会自动删除, 重新上传会以新 OEM 3 命名写入新文件。\\n'\n"
        "          + '是否继续切换?',\n"
        "        continue_switch: '继续切换',\n"
        "      },\n"
        "      error: {",
    ),
]

# ---- en ----
en_edits = [
    (
        "      error: {\n"
        "        data_has_been_modified_by: 'Data has been modified by another admin. Please refresh and retry',\n"
        "        product_already_exists_please: 'Product already exists. Please check the OEM number',",
        "      error: {\n"
        "        data_has_been_modified_by: 'Data has been modified by another admin. Please refresh and retry',\n"
        "        product_already_exists_please: 'Product already exists. Please check the OEM number',\n"
        "        mr1_format: 'MR.1 must be 1-10 alphanumeric characters',\n"
        "        load_failed: 'Failed to load product',\n"
        "        validation_failed: 'Form validation failed. Check OEM NO 1 and MR.1 format',\n"
        "        oem_no1_missing: 'OEM NO 1 is missing; cannot upload image',\n"
        "        slot_out_of_range: 'Detail image slot must be between 2 and 6 (current {slot})',",
    ),
    (
        "        slot_slot_uploaded: 'Slot {slot} Uploaded',\n"
        "        slot_slot_deleted: 'Slot {slot} Deleted',",
        "        slot_slot_uploaded: 'Detail image slot {slot} uploaded',\n"
        "        slot_slot_deleted: 'Detail image slot {slot} deleted',",
    ),
    (
        "        back_to_list: 'Back to list',\n"
        "        load_failed_subtitle: 'Unable to load product data. Retry or go back to list',",
        "        back_to_list: 'Back to list',\n"
        "        load_failed_subtitle: 'Unable to load product data. Retry or go back to list',\n"
        "        restore: 'Restore',\n"
        "        discard: 'Discard',\n"
        "        conflict_recover_title: 'Recover from data conflict',\n"
        "        restore_draft: 'Restore draft',\n"
        "        discard_draft: 'Discard draft',",
    ),
    (
        "      success: {\n"
        "        saved: 'Saved',\n"
        "        created: 'Created',",
        "      success: {\n"
        "        saved: 'Saved',\n"
        "        created: 'Created',\n"
        "        oem3_switched: 'OEM 3 switched. Re-upload the main image to match',\n"
        "        draft_restored: 'Local draft restored. Review it before saving again',\n"
        "        draft_discarded: 'Local draft discarded. Latest server data loaded',\n"
        "        main_image_staged: 'Main image staged; it will be saved with the product',\n"
        "        main_image_uploaded: 'Main image uploaded',\n"
        "        main_image_deleted: 'Main image deleted',\n"
        "        detail_image_staged: 'Detail image slot {slot} staged; it will be saved with the product',\n"
        "        dim_line_on: 'Dimension guides enabled',\n"
        "        dim_line_off: 'Dimension guides disabled',",
    ),
    (
        "      warning: {\n"
        "        please_first_save_product_then: 'Please save the product before uploading images',",
        "      warning: {\n"
        "        please_first_save_product_then: 'Please save the product before uploading images',\n"
        "        select_oem3_first: 'Select the OEM 3 linked to the main image first',",
    ),
    (
        "    productformview: {\n      error: {",
        "    productformview: {\n"
        "      confirm: {\n"
        "        oem3_switch_title: 'Switch main image OEM 3',\n"
        "        oem3_switch_body: 'Switching OEM 3 makes the existing main image (linked OEM 3: {oem3}) stop matching.\\n'\n"
        "          + 'The old image is not deleted automatically; re-uploading writes a new file named after the new OEM 3.\\n'\n"
        "          + 'Continue switching?',\n"
        "        continue_switch: 'Continue',\n"
        "      },\n"
        "      error: {",
    ),
]


def apply(path, edits):
    s = io.open(path, encoding="utf-8").read()
    for old, new in edits:
        if s.count(old) != 1:
            raise SystemExit("anchor count=%d for %r" % (s.count(old), old[:60]))
        s = s.replace(old, new)
    io.open(path, "w", encoding="utf-8", newline="").write(s)
    print("OK", path)


apply(ZH, zh_edits)
apply(EN, en_edits)
