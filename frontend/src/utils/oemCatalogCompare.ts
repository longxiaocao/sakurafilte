import type { OemCatalogCompareItem } from '@/api/types'

export function orderCatalogCompareItems(
  requested: string[],
  items: OemCatalogCompareItem[]
): OemCatalogCompareItem[] {
  const normalize = (value: string) => Array.from(value).filter((char) => !/\s/u.test(char)).join('').toUpperCase()
  const byKey = new Map(items.map((item) => [normalize(item.oemNo1), item]))
  return requested.map((value) => byKey.get(normalize(value))).filter((item): item is OemCatalogCompareItem => !!item)
}
