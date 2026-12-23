// Ce autobuze primesc marker pe hartă.
import type { BusLocation } from '@/types/bus'
import { filterBuses, type BusFilterContext, type LineFilter } from '@/utils/busFilter'
import { selectVisibleBuses } from '@/utils/liveBuses'

export interface MapBusOptions {
  phone: boolean
  userLocation: { lat: number; lon: number } | null
  selectedRouteId: number | null
  /** utilizatorul a cerut toate autobuzele */
  showAll: boolean
  /** filtrul de linii și contextul lui, folosite doar pe telefon */
  filter: LineFilter
  context: () => BusFilterContext
  /** autobuzul ales */
  chosen: BusLocation | null
}

/**
 * Pe desktop: cele din raza utilizatorului, cu cele de pe linia aleasă mereu incluse.
 * Pe telefon „Toate liniile” chiar le arată pe toate, iar celelalte filtre restrâng.
 * Autobuzul ales rămâne pe hartă chiar dacă filtrele l-ar ascunde.
 */
export function busesForMap(buses: BusLocation[], options: MapBusOptions): BusLocation[] {
  const { phone, selectedRouteId, chosen } = options
  const visible = selectVisibleBuses(buses, {
    userLocation: phone ? null : options.userLocation,
    selectedRouteId,
    showAll: phone || options.showAll,
  })
  const shown = phone ? filterBuses(visible, options.filter, options.context()) : visible
  return chosen && !shown.some(bus => bus.id === chosen.id) ? [...shown, chosen] : shown
}
