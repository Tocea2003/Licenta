// Ecranul principal pe telefon: filtrul de linii, liniile favorite și panoul „Lângă tine”.

import { computed, ref, type Ref } from 'vue'
import type { Station } from '@/services/apiService'
import { useFavoriteLines } from '@/composables/useFavoriteLines'
import { PHONE_QUERY, useMediaQuery } from '@/composables/useMediaQuery'
import type { BusFilterContext, LineFilter } from '@/utils/busFilter'
import { haversineKm } from '@/utils/geo'
import { OUT_OF_NETWORK_M } from '@/utils/nearby'
import type { SheetSnap } from '@/utils/sheetSnap'

export interface PhoneHomeOptions {
  stations: Ref<Station[]>
  isAuthenticated: Ref<boolean>
  userLocation: () => { lat: number; lon: number } | null
  /** centrul porțiunii de hartă vizibile */
  viewCenter: () => { lat: number; lon: number }
  selectedRouteId: () => number | null
}

export function usePhoneHome(options: PhoneHomeOptions) {
  const isPhone = useMediaQuery(PHONE_QUERY)
  const lineFilter = ref<LineFilter>('all')
  const sheetSnap = ref<SheetSnap>('half')

  const favoritesFilterActive = computed(() => isPhone.value && lineFilter.value === 'favorites')
  const favorites = useFavoriteLines(favoritesFilterActive, options.stations, options.isAuthenticated)

  const selectLineFilter = (filter: LineFilter) => {
    lineFilter.value = filter
    // Explicația unui filtru gol stă în panou, deci îl deschidem dacă e strâns
    if (filter === 'favorites' && sheetSnap.value === 'collapsed') sheetSnap.value = 'half'
  }

  /** Pe telefon strângem panoul ca ce s-a ales pe hartă să se vadă. */
  const collapseSheet = () => {
    if (isPhone.value) sheetSnap.value = 'collapsed'
  }

  const userIsNearNetwork = computed(() => {
    const user = options.userLocation()
    return !!user && options.stations.value.some(
      station => haversineKm(user.lat, user.lon, station.latitude, station.longitude) * 1000 <= OUT_OF_NETWORK_M
    )
  })

  const filterContext = (): BusFilterContext => ({
    favoriteRouteIds: favorites.filterIds.value,
    center: userIsNearNetwork.value ? options.userLocation() : options.viewCenter(),
    selectedRouteId: options.selectedRouteId(),
  })

  return {
    isPhone, lineFilter, sheetSnap, selectLineFilter, collapseSheet, filterContext,
    favoriteState: favorites.state,
    favoriteRouteIds: favorites.filterIds,
    retryFavoriteLines: favorites.retry,
  }
}
