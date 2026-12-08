# -*- coding: utf-8 -*-
"""收尾批字典键注入"""
import io
import sys

sys.path.insert(0, r"F:\sakurafilter-real\spike-test")
from _ns_tool import ZH, EN, append_keys

ZH_MACH = """      col_brand: '品牌',
      col_model: '型号',
      col_name: '名称',
      col_category: '分类',
      category_hint: 'P2.3: 4 大类 (Agriculture/Commercial/Construction/others) 用于前台按场景聚合品牌',
"""
EN_MACH = """      col_brand: 'Brand',
      col_model: 'Model',
      col_name: 'Name',
      col_category: 'Category',
      category_hint: 'P2.3: the 4 categories (Agriculture/Commercial/Construction/others) drive scenario-based brand grouping on the public site',
"""

ZH_USERS = """      confirm_reset: '确认重置',
"""
EN_USERS = """      confirm_reset: 'Confirm reset',
"""

ZH_PUB = """    langShortZh: '中',
    langShortEn: 'EN',
    langNameZh: '中文',
    langNameEn: 'English',
    totalPrefix: '共',
    imageNamingHint: 'R5 命名: oem2/{oem}.jpg',
"""
EN_PUB = """    langShortZh: '中',
    langShortEn: 'EN',
    langNameZh: '中文',
    langNameEn: 'English',
    totalPrefix: 'Total',
    imageNamingHint: 'R5 naming: oem2/{oem}.jpg',
"""

append_keys(ZH, "machinesview", ZH_MACH)
append_keys(EN, "machinesview", EN_MACH)
append_keys(ZH, "usersview", ZH_USERS)
append_keys(EN, "usersview", EN_USERS)
append_keys(ZH, "pub", ZH_PUB)
append_keys(EN, "pub", EN_PUB)
