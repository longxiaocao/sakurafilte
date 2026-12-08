# -*- coding: utf-8 -*-
"""追加 pub.* 键: 公开页 placeholder / 批量查询提示 / SEO"""
import io

ZH = r"F:\sakurafilter-real\frontend\src\i18n\locales\zh-CN.ts"
EN = r"F:\sakurafilter-real\frontend\src\i18n\locales\en-US.ts"

ZH_KEYS = """
    phOemNo2: '产品自身 OEM 2 编号',
    phOemNo3: 'e.g. 207-60... (交叉引用)',
    phMachineModel: '机型',
    phModelName: '型号名',
    phEngineBrand: '发动机品牌',
    phEngineType: '发动机型号',
    batchPasteRequired: '请粘贴 OEM 编号',
    batchTooMany: '最多 500 个 OEM, 当前 {count}',
    batchQueryFailed: '批量查询失败',
    quickAddNeedLogin: '快捷添加需要管理员登录, 正在跳转登录页',
    aggDegraded: '聚合搜索 API 暂不可用, 已降级到基础搜索 (不展示 OEM 交叉引用详情)',
    searchFailed: '搜索失败',
    seoTitleWithKeyword: '搜索: {keyword} - SakuraFilter',
    seoTitleDefault: '产品搜索 - SakuraFilter',
    seoDescWithTotal: '共 {total} 条结果 ({ms}ms). {filled}',
    seoDescDefault: '多字段模糊搜索滤芯产品',
"""

EN_KEYS = """
    phOemNo2: 'OEM 2 number of this product',
    phOemNo3: 'e.g. 207-60... (cross reference)',
    phMachineModel: 'Machine model',
    phModelName: 'Model name',
    phEngineBrand: 'Engine brand',
    phEngineType: 'Engine type',
    batchPasteRequired: 'Paste OEM numbers first',
    batchTooMany: 'At most 500 OEM numbers; currently {count}',
    batchQueryFailed: 'Batch query failed',
    quickAddNeedLogin: 'Quick add requires admin login; redirecting to sign-in',
    aggDegraded: 'Aggregate search API is unavailable; fell back to basic search (OEM cross references hidden)',
    searchFailed: 'Search failed',
    seoTitleWithKeyword: 'Search: {keyword} - SakuraFilter',
    seoTitleDefault: 'Product search - SakuraFilter',
    seoDescWithTotal: '{total} results ({ms}ms). {filled}',
    seoDescDefault: 'Multi-field fuzzy search for filter products',
"""


def inject(path, keys, anchor):
    s = io.open(path, encoding="utf-8").read()
    if s.count(anchor) != 1:
        raise SystemExit("anchor count=%d in %s" % (s.count(anchor), path))
    s = s.replace(anchor, anchor + keys, 1)
    io.open(path, "w", encoding="utf-8", newline="").write(s)
    print("OK", path)


# 锚点: pub 块里已有的 ph* 之前的位置 —— 用 batchPaste 段末尾
inject(ZH, ZH_KEYS, "    batchPasteTitle: '批量粘贴 OEM 查询 (Excel 多行)',\n")
inject(EN, EN_KEYS, "    batchPasteTitle: 'Batch OEM query (Excel rows)',\n")
