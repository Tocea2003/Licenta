import { readonly, ref } from 'vue'

export interface RecentStop {
  id: number
  name: string
}

export const RECENT_STOPS_KEY = 'tursib.recentStops.v1'
export const MAX_RECENT_STOPS = 6

const read = (): RecentStop[] => {
  try {
    const list: unknown = JSON.parse(localStorage.getItem(RECENT_STOPS_KEY) ?? '[]')
    if (!Array.isArray(list)) return []
    return list
      .filter((stop): stop is RecentStop => Number.isInteger(stop?.id) && typeof stop?.name === 'string')
      .slice(0, MAX_RECENT_STOPS)
  } catch {
    return []
  }
}

const write = (list: RecentStop[]) => {
  try {
    localStorage.setItem(RECENT_STOPS_KEY, JSON.stringify(list))
  } catch {
    // stocare plină sau blocată: lista rămâne doar în memorie
  }
}

const stops = ref<RecentStop[]>([])

/** Stațiile văzute recent (orar din panou sau pagina stației), cea mai nouă prima. */
export function useRecentStops() {
  // Recitită la fiecare folosire, ca să reflecte și ce s-a șters din stocare
  stops.value = read()

  const remember = ({ id, name }: RecentStop) => {
    stops.value = [{ id, name }, ...stops.value.filter(stop => stop.id !== id)].slice(0, MAX_RECENT_STOPS)
    write(stops.value)
  }

  const clear = () => {
    stops.value = []
    write([])
  }

  return { recentStops: readonly(stops), remember, clear }
}
