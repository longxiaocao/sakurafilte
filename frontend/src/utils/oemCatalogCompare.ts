import type { OemCatalogCompareItem } from '@/api/types'

export function mapCatalogCompareResults(
  requested: string[],
  items: OemCatalogCompareItem[]
): { items: OemCatalogCompareItem[]; notFound: string[] } {
  const normalize = (value: string) => Array.from(value)
    .filter((char) => /[\p{L}\p{N}]/u.test(char))
    .join('')
    .toUpperCase()
  const byKey = new Map(items.map((item) => [normalize(item.oemNo1), item]))
  const seen = new Set<string>()
  const matched: OemCatalogCompareItem[] = []
  const notFound: string[] = []

  for (const value of requested) {
    const key = normalize(value)
    if (!key || seen.has(key)) continue
    seen.add(key)

    const item = byKey.get(key)
    if (item) matched.push(item)
    else notFound.push(value)
  }

  return { items: matched, notFound }
}
