import { computed, ref, shallowRef, watch, type Ref } from 'vue'
import apiService, { type Station } from '@/services/apiService'
import { useFavorites } from '@/composables/useFavorites'
import { expectList, withTimeout } from '@/components/sidebar/requests'
import { nearbyStops } from '@/utils/nearby'

/** O favorită „ține” de stațiile aflate la cel mult atâția metri de ea. */
export const FAVORITE_STOP_RADIUS_M = 300

export type FavoriteLinesState = 'login' | 'loading' | 'none' | 'noLines' | 'error' | 'ready'

/**
 * Aplicația salvează locuri favorite, nu linii. „Liniile favorite” sunt cele care opresc lângă
 * un loc favorit, aflate din API doar cât timp filtrul e ales.
 */
export function useFavoriteLines(active: Ref<boolean>, stations: Ref<Station[]>, signedIn: Ref<boolean>) {
  const { favorites, isLoading, loadError, refreshFavorites } = useFavorites()
  const routeIds = shallowRef<ReadonlySet<number> | null>(null)
  const failed = ref(false)
  const stationRoutes = new Map<number, number[]>()
  let request = 0

  const favoriteStopIds = computed(() => {
    const ids = new Set<number>()
    for (const favorite of favorites.value) {
      const close = nearbyStops(stations.value, favorite, {
        radiusM: FAVORITE_STOP_RADIUS_M,
        min: 0,
        max: 4,
      }).filter(stop => stop.distanceM <= FAVORITE_STOP_RADIUS_M)
      for (const stop of close) ids.add(stop.station.id)
    }
    return [...ids]
  })

  async function load() {
    const current = ++request
    failed.value = false
    routeIds.value = null
    if (!active.value || !signedIn.value || favorites.value.length === 0 || stations.value.length === 0) return
    try {
      const lists = await Promise.all(
        favoriteStopIds.value.map(async id => {
          let routes = stationRoutes.get(id)
          if (!routes) {
            routes = expectList(await withTimeout(apiService.getStationRoutes(id))).map(route => route.id)
            stationRoutes.set(id, routes)
          }
          return routes
        }),
      )
      if (current === request) routeIds.value = new Set(lists.flat())
    } catch {
      if (current === request) failed.value = true
    }
  }

  watch([active, signedIn, () => favoriteStopIds.value.join(','), () => favorites.value.length], () => void load(), {
    immediate: true,
  })

  // La alegerea filtrului reîncercăm o listă de favorite care n-a venit
  watch(active, on => {
    if (on && signedIn.value && (loadError.value || favorites.value.length === 0)) void refreshFavorites()
  })

  const state = computed<FavoriteLinesState>(() => {
    if (!signedIn.value) return 'login'
    if (failed.value || loadError.value) return 'error'
    if (isLoading.value) return 'loading'
    if (favorites.value.length === 0) return 'none'
    if (!routeIds.value) return 'loading'
    return routeIds.value.size === 0 ? 'noLines' : 'ready'
  })

  /** null = încă nu știm, deci nu filtrăm; mulțime goală = nu există linii favorite. */
  const filterIds = computed<ReadonlySet<number> | null>(() => {
    if (state.value === 'ready' || state.value === 'noLines') return routeIds.value
    if (state.value === 'login' || state.value === 'none') return new Set<number>()
    return null
  })

  return { state, filterIds, retry: load }
}
