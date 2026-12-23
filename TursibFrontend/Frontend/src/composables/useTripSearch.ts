// Căutarea unei destinații de pe hartă (și reluarea uneia din istoric): variantele oferite
// și alegerea uneia dintre ele.

import { ref } from 'vue'
import apiService, { type Station } from '@/services/apiService'
import { tripHistoryService, type TripHistoryItem } from '@/services/tripHistoryService'
import type { Place, useTripView } from '@/composables/useTripView'
import { findNearestStation } from '@/utils/geo'
import {
  estimateAlternatives,
  historyEntry,
  rankServerAlternatives,
  withWalkOption,
  type Alternative,
} from '@/utils/tripAlternatives'

export interface TripSearchOptions {
  view: Pick<ReturnType<typeof useTripView>, 'origin' | 'destination' | 'drawAlternative'>
  stations: () => Station[]
  t: (key: string) => string
}

export function useTripSearch(options: TripSearchOptions) {
  const { view, t } = options
  const alternatives = ref<Alternative[]>([])
  const showAlternatives = ref(false)
  const showHistory = ref(false)

  /** Variantele serverului; dacă nu răspunde, o estimare din stațiile liniilor. */
  async function busAlternatives(startId: number, endId: number): Promise<Alternative[]> {
    try {
      try {
        const fromServer: Alternative[] = await apiService.calculateRouteAlternatives(startId, endId)
        if (Array.isArray(fromServer) && fromServer.length > 0) {
          return rankServerAlternatives(fromServer, { fastest: t('fastest'), noTransfer: t('noTransfer') })
        }
      } catch {
        // estimarea locală de mai jos
      }
      const routes = await apiService.getRoutes()
      const stationsByRoute = new Map<number, Station[]>()
      for (const route of routes) stationsByRoute.set(route.id, await apiService.getRouteStations(route.id))
      return estimateAlternatives(startId, endId, routes, stationsByRoute, { fastest: t('fastest'), longer: t('tripLonger') })
    } catch {
      return []
    }
  }

  /** False dacă nu știm nicio stație. Mersul pe jos face lista să nu fie niciodată goală. */
  async function search(from: { lat: number; lon: number }, to: Place): Promise<boolean> {
    view.origin.value = from
    view.destination.value = to

    const start = findNearestStation(from.lat, from.lon, options.stations())
    const end = findNearestStation(to.lat, to.lon, options.stations())
    if (!start || !end) return false

    const buses = await busAlternatives(start.id, end.id)
    alternatives.value = withWalkOption(buses, from, to, t('walkDirectly'))
    showAlternatives.value = true
    return true
  }

  async function searchFromHistory(trip: TripHistoryItem) {
    const to = { lat: trip.endCoords.lat, lon: trip.endCoords.lon, name: trip.endLocation }
    if (await search(trip.startCoords, to)) showHistory.value = false
  }

  async function select(route: Alternative) {
    showAlternatives.value = false
    if (view.origin.value && view.destination.value) {
      tripHistoryService.saveTrip(historyEntry(route, view.origin.value, view.destination.value, t('yourLocation')))
    }
    await view.drawAlternative(route)
  }

  return { alternatives, showAlternatives, showHistory, search, searchFromHistory, select }
}
