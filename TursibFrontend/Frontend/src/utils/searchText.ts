// Căutare tolerantă la diacritice: „piata” găsește „Piața”.

export function normalizeSearch(value: string): string {
  return value.normalize('NFD').replace(/\p{Diacritic}/gu, '').toLowerCase().trim()
}

/** Potrivirile care încep cu textul căutat vin primele. */
export function searchByName<T extends { name: string }>(items: T[], query: string, limit = 5): T[] {
  const needle = normalizeSearch(query)
  if (!needle) return []
  return items
    .map(item => ({ item, index: normalizeSearch(item.name).indexOf(needle) }))
    .filter(match => match.index >= 0)
    .sort((a, b) => Number(a.index > 0) - Number(b.index > 0))
    .slice(0, limit)
    .map(match => match.item)
}
