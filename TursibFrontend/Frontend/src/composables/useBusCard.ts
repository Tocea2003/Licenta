// Cardul autobuzului ales: linia, direcția, următoarea stație și cât de proaspătă e poziția.

import { computed, reactive, watch, type Ref } from 'vue'
import apiService, { type Station } from '@/services/apiService'
import type { BusLocation } from '@/types/bus'
import { busCardModel, updatedText } from '@/utils/busCard'
import { timestampToMs } from '@/utils/liveBuses'

export interface BusCardOptions {
  bus: Ref<BusLocation | null>
  /** sursa pozițiilor din stores/liveBuses */
  source: () => string | null
  /** ceas de o secundă */
  now: Ref<number>
  routeColors: Ref<Record<number, string>>
  language: () => string
  t: (key: string, fallback?: string, params?: Record<string, string | number>) => string
}

export function useBusCard(options: BusCardOptions) {
  const { t } = options
  const routeStops = reactive(new Map<number, Station[]>())

  /** Stațiile liniei, pentru direcție și „apoi”. Un eșec se reîncearcă la următoarea alegere. */
  async function loadRouteStops(routeId: number) {
    if (routeStops.has(routeId)) return
    try {
      routeStops.set(routeId, await apiService.getRouteStations(routeId))
    } catch {
      // fără lista de stații cardul arată doar următoarea stație
    }
  }
  watch(() => options.bus.value?.routeId, routeId => {
    if (routeId != null) void loadRouteStops(routeId)
  })

  const statusLabel = (status: string | undefined): string => {
    switch (status) {
      case 'at_station': return t('atStation')
      case 'approaching': return t('approachingStation')
      case 'departing': return t('departingStation')
      default: return t('inTransit')
    }
  }

  /** Proprietățile pentru BusCard, sau null fără un autobuz ales. */
  return computed(() => {
    const bus = options.bus.value
    if (!bus) return null
    // „Apoi” doar pentru fluxul Firebase (simulatorul parcurge lista de stații a liniei în ordine)
    const stops = options.source() === 'firebase' ? routeStops.get(bus.routeId) ?? [] : []
    const model = busCardModel(bus, options.now.value, stops)
    const seenAt = timestampToMs(bus.timestamp)
    const direction = model.destination
      ? t('mapTowards', '', { name: model.destination })
      : bus.directionId == null ? '' : bus.directionId === 1 ? t('returnDirection') : t('forwardDirection')
    return {
      line: bus.routeNumber || String(bus.routeId),
      color: options.routeColors.value[bus.routeId] || '#5f6672',
      routeName: bus.routeName || '',
      direction,
      status: statusLabel(bus.status),
      model,
      updated: seenAt === null ? '' : updatedText(seenAt, options.now.value, options.language(), t)
    }
  })
}
