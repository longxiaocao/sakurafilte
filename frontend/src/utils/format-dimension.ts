// 尺寸显示统一入口：目录尺寸字段以毫米数值存储，列表与详情需要固定单位与空值占位。
// WHY: 空白单元格会被误读为 0 或漏采；统一输出 '—' 才能区分“无值”和“测量值为零”。

export function formatDimensionMm(value: number | null | undefined): string {
  if (value === null || value === undefined) return '—'
  return `${value} mm`
}
