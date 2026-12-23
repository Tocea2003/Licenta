// Alertele de sosire pentru o stație și timpii estimați ai autobuzelor care vin spre ea.

import { onMounted, onUnmounted, watch } from 'vue'
import type { Station } from '@/services/apiService'
import { checkBusNotifications, useNotifications } from '@/composables/useNotifications'
import type { NoticeType } from '@/composables/useMapNotices'
import type { BusLocation, StationEta } from '@/types/bus'
import { computeStationEtas } from '@/utils/liveBuses'
import { throttle } from '@/utils/throttle'

const CHECK_EVERY_MS = 3000

export interface ArrivalAlertOptions {
  /** toate autobuzele live, nu doar cele desenate pe hartă */
  buses: () => BusLocation[]
  allStations: () => Station[]
  /** stațiile liniei alese */
  routeStations: () => Station[]
  routeColors: () => Record<number, string>
  notify: (message: string, type: NoticeType) => void
  t: (key: string, fallback?: string, params?: Record<string, string | number>) => string
}

export function useArrivalAlerts(options: ArrivalAlertOptions) {
  const { t, notify } = options
  const { enableNotifications, disableNotifications, getNotificationSettings, checkNotificationSupport } =
    useNotifications()

  onMounted(() => {
    checkNotificationSupport()
  })

  /** Pornește alertele pentru o stație (opțional o singură linie) sau le oprește dacă erau deja pornite. */
  async function toggle({ stationId, routeId }: { stationId: number; routeId?: number }) {
    try {
      const settings = getNotificationSettings()
      const routeMatches = (routeId ?? null) === (settings.routeId ?? null)

      if (settings.enabled && settings.stationId === stationId && routeMatches) {
        disableNotifications()
        notify(t('notifActiveAllLines'), 'info')
        return
      }
      if (!('Notification' in window)) {
        notify(t('notifPermissionError'), 'error')
        return
      }
      if (await enableNotifications(stationId, routeId)) {
        notify(
          routeId ? t('notifActiveForStation', '', { routeId: String(routeId) }) : t('notifActiveAllLines'),
          'success'
        )
      } else {
        notify(t('notifPermissionError'), 'error')
      }
    } catch {
      notify(t('notifGenericError'), 'error')
    }
  }

  function arrivalsFor(stationId: number): StationEta[] {
    const buses = options.buses()
    const station = options.allStations().find(s => s.id === stationId)
      ?? options.routeStations().find(s => s.id === stationId)
    if (!station) return []

    const busLines = new Map(buses.map(b => [b.routeId, b.routeNumber]))
    return computeStationEtas(station, buses, {
      routeColors: options.routeColors(),
      routeLabel: routeId => busLines.get(routeId) || String(routeId)
    })
  }

  let monitored: Station | null = null
  let monitoredId: number | null = null

  // Throttle (nu debounce): pozițiile vin la ~500 ms, deci un debounce de 3 s nu ar rula niciodată.
  // Rulează cel mult o dată la 3 s, cu un apel final pe ultimele date.
  const check = throttle((buses: BusLocation[]) => {
    const settings = getNotificationSettings()
    if (!settings.enabled || !settings.stationId) {
      monitored = null
      monitoredId = null
      return
    }
    if (monitoredId !== settings.stationId) {
      monitored = options.allStations().find(s => s.id === settings.stationId) || null
      monitoredId = settings.stationId
    }
    if (monitored && buses.length > 0) {
      const positions = buses.map(bus => ({
        id: bus.id,
        latitude: bus.latitude,
        longitude: bus.longitude,
        routeId: bus.routeId,
        speed: bus.speed,
        occupancy: bus.occupancy
      }))
      checkBusNotifications(positions, monitored)
    }
  }, CHECK_EVERY_MS)

  watch(options.buses, buses => check(buses))
  onUnmounted(() => check.cancel())

  return { getNotificationSettings, toggle, arrivalsFor }
}
