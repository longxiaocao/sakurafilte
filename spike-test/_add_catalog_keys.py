# -*- coding: utf-8 -*-
"""补 admin.oemcatalogview 新增键"""
import io
import sys

sys.path.insert(0, r"F:\sakurafilter-real\spike-test")
from _ns_tool import ZH, EN, append_keys

ZH_ADD = """      sum_spec: '有规格',
      sum_xref: '交叉号',
      sum_machine: '机型适配',
      sum_mr1: 'MR.1 映射',
      sum_batch: '发布批次',
      col_xref: '交叉号',
      col_machine: '机型',
      col_conflict: '冲突',
      col_product_name: '产品名',
      col_oem_brand: 'OEM 品牌',
      col_source_row: '来源行',
      col_merged_rows: '合并行数',
      col_machine_brand: '机器品牌',
      col_machine_model: '机器型号',
      col_model_name: '车型名',
      col_engine_brand: '发动机品牌',
      col_engine_model: '发动机型号',
      col_production_date: '生产日期',
      col_power: '功率',
      tab_machine: '机型适配',
      mr1_empty: 'MR.1 当前为空',
      currently_empty: '当前为空',
      detail_title: 'OEM 目录详情',
      readonly_alert: '当前产品管理以 OEM NO 1 为锚点，只读展示；MR.1 待客户定义后再补录。',
      spec_conflict_alert: '存在 {count} 个规格字段冲突，需保留来源核验。',
      spec_title: '规格',
"""

EN_ADD = """      sum_spec: 'With spec',
      sum_xref: 'Cross refs',
      sum_machine: 'Machine apps',
      sum_mr1: 'MR.1 mappings',
      sum_batch: 'Published batch',
      col_xref: 'Cross refs',
      col_machine: 'Machines',
      col_conflict: 'Conflicts',
      col_product_name: 'Product name',
      col_oem_brand: 'OEM brand',
      col_source_row: 'Source row',
      col_merged_rows: 'Merged rows',
      col_machine_brand: 'Machine brand',
      col_machine_model: 'Machine model',
      col_model_name: 'Model name',
      col_engine_brand: 'Engine brand',
      col_engine_model: 'Engine model',
      col_production_date: 'Production date',
      col_power: 'Power',
      tab_machine: 'Machine applications',
      mr1_empty: 'MR.1 is currently empty',
      currently_empty: 'Currently empty',
      detail_title: 'OEM catalog details',
      readonly_alert: 'Product management anchors on OEM NO 1 and is read-only; MR.1 will be added once defined by the customer.',
      spec_conflict_alert: '{count} spec field(s) conflict; source verification is required.',
      spec_title: 'Spec',
"""

append_keys(ZH, "oemcatalogview", ZH_ADD)
append_keys(EN, "oemcatalogview", EN_ADD)
