# -*- coding: utf-8 -*-
"""批2 字典键注入 (中英同步)"""
import io

ZH = r"F:\sakurafilter-real\frontend\src\i18n\locales\zh-CN.ts"
EN = r"F:\sakurafilter-real\frontend\src\i18n\locales\en-US.ts"

# ---- pub 块 (锚点: 我上批加的 seoDescDefault, 中英文本不同需分别指定) ----
ZH_PUB_ANCHOR = "    seoDescDefault: '多字段模糊搜索滤芯产品',\n"
EN_PUB_ANCHOR = "    seoDescDefault: 'Multi-field fuzzy search for filter products',\n"

ZH_PUB = """    oemPromptTitle: 'OEM 查询',
    oemPromptBody: '请输入完整 OEM 编号',
    oemPromptEmpty: 'OEM 不能为空',
    oemPromptPlaceholder: '请输入完整 OEM 编号 (如 P00050000 或 11427622448)',
    oemNotFound: '未找到 OEM 编号: {kw}',
    switchedToZh: '已切换到中文',
    switchedToEn: 'Switched to English',
    enterSearchKeyword: '请输入搜索关键词',
    inquiryContactRequired: '请填写联系人, 并至少提供电话或邮箱',
    inquiryMailNotConfigured: '询盘邮箱尚未配置, 请通过联系页获取销售联系方式',
    inquiryMailContact: '联系人: {contact}',
    inquiryMailPhone: '电话: {phone}',
    inquiryMailEmail: '邮箱: {email}',
    inquiryMailOem: '产品 OEM: {oem}',
    inquiryMailMessage: '留言: {message}',
    inquiryMailOpened: '已打开邮件客户端, 请发送询盘邮件',
    toleranceMore: '切换后命中 {cur} 条, 较 ±{prev}mm 多 {diff} 条',
    toleranceLess: '切换后命中 {cur} 条, 较 ±{prev}mm 少 {diff} 条',
    toleranceSame: '切换后命中 {cur} 条, 与 ±{prev}mm 相同',
    emptyListTitle: '当前列表为空',
    emptyDataTitle: '暂无数据',
    emptyListDesc: '尝试调整搜索条件或更换关键词',
    loadFailedTitle: '加载失败',
    loadFailedDesc: '请稍后重试或联系管理员',
    machineDataLoadFailed: '机型数据加载失败',
    browseProducts: '浏览产品',
    viewCatalog: '查看目录',
    findProducts: '查找产品',
    newPasswordPlaceholder: '请输入新密码',
    passwordSameAsOld: '新密码不能与旧密码相同',
    passwordMismatch: '两次输入的新密码不一致',
    cursorExpired: '分页游标已过期, 已重置到第 1 页',
    cursorInvalid: '分页游标无效, 已重置到第 1 页',
    productImage: '产品图片',
    imageTab: '图片',
"""

EN_PUB = """    oemPromptTitle: 'OEM lookup',
    oemPromptBody: 'Enter the complete OEM number',
    oemPromptEmpty: 'OEM cannot be empty',
    oemPromptPlaceholder: 'Enter the complete OEM number (e.g. P00050000 or 11427622448)',
    oemNotFound: 'OEM number not found: {kw}',
    switchedToZh: '已切换到中文',
    switchedToEn: 'Switched to English',
    enterSearchKeyword: 'Enter a search keyword',
    inquiryContactRequired: 'Fill in the contact name and provide at least a phone or email',
    inquiryMailNotConfigured: 'Inquiry mailbox is not configured; get sales contacts from the contact page',
    inquiryMailContact: 'Contact: {contact}',
    inquiryMailPhone: 'Phone: {phone}',
    inquiryMailEmail: 'Email: {email}',
    inquiryMailOem: 'Product OEM: {oem}',
    inquiryMailMessage: 'Message: {message}',
    inquiryMailOpened: 'Mail client opened; please send the inquiry email',
    toleranceMore: '{cur} hits after switching, {diff} more than ±{prev}mm',
    toleranceLess: '{cur} hits after switching, {diff} fewer than ±{prev}mm',
    toleranceSame: '{cur} hits after switching, same as ±{prev}mm',
    emptyListTitle: 'The list is empty',
    emptyDataTitle: 'No data',
    emptyListDesc: 'Try adjusting the search criteria or keywords',
    loadFailedTitle: 'Failed to load',
    loadFailedDesc: 'Please retry later or contact the administrator',
    machineDataLoadFailed: 'Failed to load machine data',
    browseProducts: 'Browse products',
    viewCatalog: 'View catalog',
    findProducts: 'Find products',
    newPasswordPlaceholder: 'Enter new password',
    passwordSameAsOld: 'New password must differ from the old one',
    passwordMismatch: 'The two new passwords do not match',
    cursorExpired: 'Pagination cursor expired; reset to page 1',
    cursorInvalid: 'Pagination cursor invalid; reset to page 1',
    productImage: 'Product image',
    imageTab: 'Images',
"""

# ---- auth 块 ----
ZH_AUTH_ANCHOR = None
EN_AUTH_ANCHOR = None

# ---- admin.etlview (flat) ----
ZH_ETL_ANCHOR = "      page_title: 'ETL 触发与监控',\n"
EN_ETL_ANCHOR = "      page_title: 'ETL Trigger & Monitor',\n"

ZH_ETL = """      reasonUserCancel: '用户主动',
      reasonAdminForce: '管理员强制',
      reasonTimeout: '任务超时',
      reasonSystemShutdown: '系统关闭',
      reasonLegacy: '旧数据 (无码)',
      kpiLoadFailed: 'KPI 加载失败',
"""

EN_ETL = """      reasonUserCancel: 'User cancelled',
      reasonAdminForce: 'Admin forced',
      reasonTimeout: 'Task timed out',
      reasonSystemShutdown: 'System shutdown',
      reasonLegacy: 'Legacy data (no code)',
      kpiLoadFailed: 'Failed to load KPI',
"""


def inject(path, anchor, add):
    s = io.open(path, encoding="utf-8").read()
    if anchor is None:
        return s
    if s.count(anchor) != 1:
        raise SystemExit("anchor count=%d %r in %s" % (s.count(anchor), anchor[:60], path))
    s = s.replace(anchor, anchor + add, 1)
    io.open(path, "w", encoding="utf-8", newline="").write(s)
    return s


def run():
    z = io.open(ZH, encoding="utf-8").read()
    e = io.open(EN, encoding="utf-8").read()
    for anchor, add, label in [
        (ZH_PUB_ANCHOR, ZH_PUB, "zh.pub"), (EN_PUB_ANCHOR, EN_PUB, "en.pub"),
        (ZH_ETL_ANCHOR, ZH_ETL, "zh.etl"), (EN_ETL_ANCHOR, EN_ETL, "en.etl"),
    ]:
        target = z if label.startswith("zh") else e
        if target.count(anchor) != 1:
            raise SystemExit("%s anchor count=%d %r" % (label, target.count(anchor), anchor[:60]))
        target = target.replace(anchor, anchor + add, 1)
        if label.startswith("zh"):
            z = target
        else:
            e = target
        print("OK", label)
    io.open(ZH, "w", encoding="utf-8", newline="").write(z)
    io.open(EN, "w", encoding="utf-8", newline="").write(e)


run()
