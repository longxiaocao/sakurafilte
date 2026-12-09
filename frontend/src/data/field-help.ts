// Day 10+ P5.2 字段说明文案 (静态常量, 避免 dict_field_help 表的数据库 migration 复杂度)
//   - key 命名与 ProductDetail 字段名一致 (camelCase)
//   - 内容来自 新思路.xlsx "对比界面" / "后台新增产品格式" 规格
//   - 后台产品表单 (? 图标) 和 帮助页都引用这份文案, 单源真相
//
// 🔧 fix(2026-12-09 en-US 残留审计): 原先只有中文, /admin/help 在英文模式下整页中文。
//   现每条增加 en.label / en.description; 取值统一走 getFieldHelp(key, locale),
//   en 缺失时回退中文 (保证不会出现空白字段)。
export interface FieldHelp {
  label: string
  unit?: string
  description: string
  example?: string
  /** 英文文案 (en-US 界面用); 缺省回退中文 */
  en?: { label: string; description: string }
}

export const FIELD_HELP: Record<string, FieldHelp> = {
  // === 分区 1: 基础 ===
  productName1: {
    label: '产品名 1',
    description: '产品主名称, 通常为英文 (例: Oil Filter, Fuel Filter)',
    example: 'Oil Filter',
    en: { label: 'Product Name 1', description: 'Primary product name, usually English (e.g. Oil Filter, Fuel Filter)' }
  },
  productName2: {
    label: '产品名 2',
    description: '产品副名称或型号后缀',
    example: 'OF100',
    en: { label: 'Product Name 2', description: 'Secondary product name or model suffix' }
  },
  type: {
    label: '类型 (Type)',
    description: '产品族: hydraulic (液压滤) / air (空气滤) / fuel (燃油滤) / oil (机油滤) / cabin (空调滤) / separator (油气分离) / breather (呼吸器) / process (工业工艺滤) / accessory (配件耗材) / others (其他)',
    en: {
      label: 'Type',
      description: 'Product family: hydraulic / air / fuel / oil / cabin / separator / breather / process / accessory / others'
    }
  },
  mr1: {
    label: 'MR.1',
    description: '内部备注编号 1, 用于厂内追溯',
    en: { label: 'MR.1', description: 'Internal reference number 1, used for factory traceability' }
  },
  oem2: {
    label: 'OEM 2',
    description: '对外发布的 OEM 主编号 (前台公开页用此字段)',
    example: '11427622448',
    en: { label: 'OEM 2', description: 'Public OEM main number (used by the public product page)' }
  },
  isPublished: {
    label: '上架',
    description: '上架 = 前台可访问; 下架 = 仅后台可见',
    en: { label: 'Published', description: 'Published = visible publicly; Unpublished = admin only' }
  },
  remark: {
    label: '备注',
    description: '内部备注, 前台不显示',
    en: { label: 'Remark', description: 'Internal note, never shown publicly' }
  },

  // === 分区 3: 尺寸 ===
  d1Mm: {
    label: 'D1',
    unit: 'mm',
    description: '外径 1 (Outer Diameter 1)',
    example: '76',
    en: { label: 'D1', description: 'Outer diameter 1' }
  },
  d2Mm: { label: 'D2', unit: 'mm', description: '外径 2', example: '72', en: { label: 'D2', description: 'Outer diameter 2' } },
  d3Mm: { label: 'D3', unit: 'mm', description: '外径 3', example: '62', en: { label: 'D3', description: 'Outer diameter 3' } },
  d4Mm: { label: 'D4', unit: 'mm', description: '外径 4', example: '55', en: { label: 'D4', description: 'Outer diameter 4' } },
  h1Mm: {
    label: 'H1',
    unit: 'mm',
    description: '高度 1 (Height 1, 通常为总高)',
    example: '100',
    en: { label: 'H1', description: 'Height 1 (usually overall height)' }
  },
  h2Mm: { label: 'H2', unit: 'mm', description: '高度 2', en: { label: 'H2', description: 'Height 2' } },
  h3Mm: { label: 'H3', unit: 'mm', description: '高度 3', en: { label: 'H3', description: 'Height 3' } },
  h4Mm: { label: 'H4', unit: 'mm', description: '高度 4', en: { label: 'H4', description: 'Height 4' } },
  d7Thread: {
    label: 'D7 螺纹',
    description: '螺纹规格 1',
    example: 'M20x1.5',
    en: { label: 'D7 Thread', description: 'Thread specification 1' }
  },
  d8Thread: {
    label: 'D8 螺纹',
    description: '螺纹规格 2',
    example: 'M12x1.75',
    en: { label: 'D8 Thread', description: 'Thread specification 2' }
  },
  noCheckValves: {
    label: '单向阀数',
    description: '止回阀数量, 通常 0-2',
    en: { label: 'Check Valves', description: 'Number of check (non-return) valves, usually 0-2' }
  },
  noBypassValves: {
    label: '旁通阀数',
    description: '旁通阀数量, 通常 0-1',
    en: { label: 'Bypass Valves', description: 'Number of bypass valves, usually 0-1' }
  },

  // === 分区 5: 性能 ===
  media: {
    label: '介质',
    description: '滤材名称 (例: Cellulose, Synthetic)',
    example: 'Cellulose',
    en: { label: 'Media', description: 'Filter media name (e.g. Cellulose, Synthetic)' }
  },
  mediaModel: {
    label: '介质型号',
    description: '滤材厂商型号',
    en: { label: 'Media Model', description: 'Filter media manufacturer model' }
  },
  bypassValveLr: {
    label: '旁通 LR',
    unit: 'L/min',
    description: '旁通阀开启流量 (低-高范围)',
    en: { label: 'Bypass LR', description: 'Bypass valve opening flow (low-high range)' }
  },
  bypassValveHr: {
    label: '旁通 HR',
    unit: 'L/min',
    description: '旁通阀开启流量 (高范围)',
    en: { label: 'Bypass HR', description: 'Bypass valve opening flow (high range)' }
  },
  efficiency1: {
    label: '效率 1',
    description: '过滤效率 1 (例: 99% @ 25μm)',
    en: { label: 'Efficiency 1', description: 'Filtration efficiency 1 (e.g. 99% @ 25μm)' }
  },
  efficiency2: {
    label: '效率 2',
    description: '过滤效率 2',
    en: { label: 'Efficiency 2', description: 'Filtration efficiency 2' }
  },
  bypassPressure: {
    label: '旁通压力',
    unit: 'bar',
    description: '旁通阀开启压力',
    en: { label: 'Bypass Pressure', description: 'Bypass valve opening pressure' }
  },
  collapsePressureBar: {
    label: '耐压',
    unit: 'bar',
    description: '破裂压力 (Collapse Pressure), 滤芯结构能承受的最大压差',
    en: {
      label: 'Collapse Pressure',
      description: 'Collapse pressure — the maximum differential pressure the element can withstand'
    }
  },
  sealingMaterial: {
    label: '密封材料',
    description: '密封圈材质 (例: NBR, Viton, Silicone)',
    en: { label: 'Sealing Material', description: 'Seal material (e.g. NBR, Viton, Silicone)' }
  },
  tempRange: {
    label: '温度范围',
    unit: '°C',
    description: '工作温度范围',
    example: '-30 ~ +120',
    en: { label: 'Temperature Range', description: 'Operating temperature range' }
  },

  // === 分区 6: 包装 ===
  qtyPerCarton: {
    label: '箱/件',
    description: '每箱件数 (QTY/CTN)',
    en: { label: 'QTY/CTN', description: 'Units per carton' }
  },
  weightKgs: { label: '重量', unit: 'kg', description: '单件毛重', en: { label: 'Weight', description: 'Gross weight per unit' } },
  cartonLengthMm: {
    label: '箱长',
    unit: 'mm',
    description: '外箱长度 (L)',
    en: { label: 'Carton Length', description: 'Outer carton length (L)' }
  },
  cartonWidthMm: {
    label: '箱宽',
    unit: 'mm',
    description: '外箱宽度 (W)',
    en: { label: 'Carton Width', description: 'Outer carton width (W)' }
  },
  cartonHeightMm: {
    label: '箱高',
    unit: 'mm',
    description: '外箱高度 (H)',
    en: { label: 'Carton Height', description: 'Outer carton height (H)' }
  },
  volumePerCartonM3: {
    label: '箱体积',
    unit: 'm³',
    description: '外箱体积, 由 L×W×H/1e9 自动计算 (不可手填)',
    en: { label: 'Carton Volume', description: 'Carton volume, auto-calculated from L×W×H/1e9 (not editable)' }
  },

  // === 分区 6+: 外箱 (母箱) ===
  masterBoxQty: {
    label: '母箱/件',
    description: '每个外箱 (母箱) 装入的内箱数',
    en: { label: 'Master Box QTY', description: 'Number of inner cartons packed per master box' }
  },
  masterBoxWeightKgs: {
    label: '母箱重',
    unit: 'kg',
    description: '母箱毛重',
    en: { label: 'Master Box Weight', description: 'Master box gross weight' }
  },
  masterBoxLengthMm: {
    label: '母箱长',
    unit: 'mm',
    description: '母箱长度',
    en: { label: 'Master Box Length', description: 'Master box length' }
  },
  masterBoxWidthMm: {
    label: '母箱宽',
    unit: 'mm',
    description: '母箱宽度',
    en: { label: 'Master Box Width', description: 'Master box width' }
  },
  masterBoxHeightMm: {
    label: '母箱高',
    unit: 'mm',
    description: '母箱高度',
    en: { label: 'Master Box Height', description: 'Master box height' }
  },

  // === 分区 2 (xref) ===
  oemBrand: {
    label: 'OEM 品牌',
    description: '替代品牌的厂家名 (来自 xref_oem_brand 字典)',
    en: { label: 'OEM Brand', description: 'Manufacturer of the alternative brand (from the xref_oem_brand dictionary)' }
  },
  oemNo3: {
    label: 'OEM 3 编号',
    description: '替代品牌的 OEM 编号',
    en: { label: 'OEM 3 Number', description: 'OEM number of the alternative brand' }
  },

  // === 分区 7 (machine applications) ===
  machineBrand: {
    label: '机器品牌',
    description: '适用机器品牌 (例: Caterpillar, Komatsu)',
    en: { label: 'Machine Brand', description: 'Compatible machine brand (e.g. Caterpillar, Komatsu)' }
  },
  machineModel: {
    label: '机器型号',
    description: '机器型号 (例: 320D, PC200-8)',
    en: { label: 'Machine Model', description: 'Machine model (e.g. 320D, PC200-8)' }
  },
  machineName: {
    label: '机器名称',
    description: '机器通用名 (例: Excavator, Tractor)',
    en: { label: 'Machine Name', description: 'Generic machine name (e.g. Excavator, Tractor)' }
  },
  engineBrand: {
    label: '发动机品牌',
    description: '配套发动机品牌',
    en: { label: 'Engine Brand', description: 'Compatible engine brand' }
  },
  engineType: {
    label: '发动机型号',
    description: '配套发动机型号',
    en: { label: 'Engine Type', description: 'Compatible engine model' }
  }
}

/**
 * 取字段帮助, 按语言解析。
 *   - locale 以 en 开头且存在 en 文案 → 返回英文 label/description (unit/example 不分语言)
 *   - 否则返回中文原文
 *   - key 不存在返回 null
 */
export function getFieldHelp(key: string, locale = 'zh-CN'): FieldHelp | null {
  const raw = FIELD_HELP[key]
  if (!raw) return null
  if (!locale.toLowerCase().startsWith('en') || !raw.en) return raw
  return {
    label: raw.en.label,
    description: raw.en.description,
    unit: raw.unit,
    example: raw.example
  }
}
