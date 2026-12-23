// Scurtăturile planificatorului: Acasă, Serviciu și căutările recente.

export interface ShortcutPlace {
  type: 'station' | 'address'
  name: string
  lat: number
  lon: number
  stationId?: number
}

export interface Shortcut {
  key: string
  kind: 'home' | 'work' | 'recent'
  label: string
  place: ShortcutPlace
}

interface SavedPlace {
  name: string
  lat: number
  lon: number
}

interface RecentEntry {
  type: 'station' | 'address' | 'route'
  result: { name: string; lat?: number; lon?: number; stationId?: number }
}

export interface ShortcutInput {
  home?: SavedPlace
  work?: SavedPlace
  recents: readonly RecentEntry[]
  /** Locurile deja alese la capete: nu le mai propunem. */
  picked: readonly (SavedPlace | null | undefined)[]
  maxRecents?: number
}

const samePlace = (a: SavedPlace, b: SavedPlace) =>
  a.name === b.name || (Math.abs(a.lat - b.lat) < 0.0002 && Math.abs(a.lon - b.lon) < 0.0002)

export function planShortcuts({ home, work, recents, picked, maxRecents = 4 }: ShortcutInput): Shortcut[] {
  const taken: SavedPlace[] = picked.filter((place): place is SavedPlace => Boolean(place))
  const list: Shortcut[] = []

  const add = (kind: Shortcut['kind'], label: string, place: ShortcutPlace): boolean => {
    if (taken.some(other => samePlace(other, place))) return false
    taken.push(place)
    list.push({ key: `${kind}-${place.name}`, kind, label, place })
    return true
  }

  if (home) add('home', home.name, { type: 'address', name: home.name, lat: home.lat, lon: home.lon })
  if (work) add('work', work.name, { type: 'address', name: work.name, lat: work.lat, lon: work.lon })

  let added = 0
  for (const { type, result } of recents) {
    if (added >= maxRecents) break
    const { name, lat, lon, stationId } = result
    if (type === 'route' || lat === undefined || lon === undefined) continue
    // adresele geocodate sunt lungi: eticheta păstrează prima parte
    const label = name.split(',').slice(0, 2).join(',').trim()
    if (add('recent', label, { type, name, lat, lon, ...(stationId !== undefined && { stationId }) })) added++
  }

  return list
}
