// Filtrele de linii de pe ecranul principal de telefon.
import type { BusLocation } from '@/types/bus'
import { haversineKm } from '@/utils/geo'

export type LineFilter = 'all' | 'favorites' | 'nearby'

/** Raza filtrului „Doar aproape”. */
export const NEARBY_BUS_KM = 1

export interface BusFilterContext {
  /** liniile favorite; null cât timp încă le aflăm (nu ascundem nimic) */
  favoriteRouteIds: ReadonlySet<number> | null
  /** locația utilizatorului sau centrul hărții */
  center: { lat: number; lon: number } | null
  /** linia aleasă în planificator rămâne mereu vizibilă */
  selectedRouteId: number | null
}

export function filterBuses<T extends Pick<BusLocation, 'routeId' | 'latitude' | 'longitude'>>(
  buses: T[],
  filter: LineFilter,
  context: BusFilterContext,
): T[] {
  const { favoriteRouteIds, center, selectedRouteId } = context
  if (filter === 'favorites' && favoriteRouteIds) {
    return buses.filter(bus => bus.routeId === selectedRouteId || favoriteRouteIds.has(bus.routeId))
  }
  if (filter === 'nearby' && center) {
    return buses.filter(
      bus =>
        bus.routeId === selectedRouteId ||
        haversineKm(center.lat, center.lon, bus.latitude, bus.longitude) <= NEARBY_BUS_KM,
    )
  }
  return buses
}
