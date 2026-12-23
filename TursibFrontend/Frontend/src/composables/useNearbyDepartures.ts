import { computed, onBeforeUnmount, reactive, ref, shallowReactive, watch, type Ref } from 'vue'
import apiService, { type Station, type StationScheduleEntry } from '@/services/apiService'
import { expectList, withTimeout } from '@/components/sidebar/requests'
import { usePolling } from '@/composables/usePolling'
import { useLiveBusesStore } from '@/stores/liveBuses'
import {
  liveDepartures,
  mergeDepartures,
  scheduledDepartures,
  sibiuMinutes,
  type Departure,
  type LineMeta,
  type NearbyStop,
  type StopPrediction,
} from '@/utils/nearby'

export const NEARBY_REFRESH_MS = 20_000

export interface NearbyRow extends NearbyStop<Station> {
  status: 'loading' | 'ready' | 'error'
  departures: Departure[]
}

/** Plecările de la stațiile apropiate: orarul fiecărei stații plus ce știm live. */
export function useNearbyDepartures(
  stops: Ref<NearbyStop<Station>[]>,
  meta: Ref<LineMeta>,
  onlyRouteIds: Ref<ReadonlySet<number> | null>,
) {
  const liveStore = useLiveBusesStore()
  const schedules = shallowReactive(new Map<number, StationScheduleEntry[]>())
  const failed = reactive(new Set<number>())
  const loading = new Set<number>()
  const predictions = shallowReactive(new Map<number, StopPrediction[]>())
  const now = ref(Date.now())

  async function load(stopId: number) {
    if (schedules.has(stopId) || loading.has(stopId)) return
    loading.add(stopId)
    failed.delete(stopId)
    try {
      schedules.set(stopId, expectList(await withTimeout(apiService.getStationSchedule(stopId))))
    } catch {
      failed.add(stopId)
    } finally {
      loading.delete(stopId)
    }
  }

  // Twin-ul rulează doar cu pipeline-ul Kafka, adică atunci când pozițiile vin pe SignalR
  async function loadPredictions() {
    now.value = Date.now()
    if (liveStore.source !== 'signalr') {
      predictions.clear()
      return
    }
    await Promise.all(
      stops.value.map(async ({ station }) => {
        try {
          predictions.set(station.id, expectList(await apiService.getStopPredictions(station.id)))
        } catch {
          predictions.delete(station.id)
        }
      }),
    )
  }

  const polling = usePolling(loadPredictions, NEARBY_REFRESH_MS)

  watch(
    () => stops.value.map(stop => stop.station.id).join(','),
    () => {
      for (const { station } of stops.value) if (!failed.has(station.id)) void load(station.id)
      if (polling.running.value) void polling.refresh()
    },
    { immediate: true },
  )

  // Numărătoarea inversă avansează și între două cereri
  const clock = setInterval(() => { now.value = Date.now() }, 5000)
  onBeforeUnmount(() => clearInterval(clock))

  const rows = computed<NearbyRow[]>(() => {
    const nowMinutes = sibiuMinutes(now.value)
    const only = onlyRouteIds.value
    return stops.value.map(stop => {
      const id = stop.station.id
      const schedule = schedules.get(id)
      const live = liveDepartures(id, liveStore.buses, predictions.get(id) ?? [], meta.value, Math.max(now.value, liveStore.latestPositionAt ?? 0))
      const scheduled = schedule ? scheduledDepartures(schedule, nowMinutes, meta.value) : []
      const keep = (departure: Departure) => !only || only.has(departure.routeId)
      return {
        ...stop,
        status: schedule ? 'ready' : failed.has(id) ? 'error' : 'loading',
        departures: mergeDepartures(scheduled.filter(keep), live.filter(keep)),
      }
    })
  })

  /** Reîncearcă orarele care au eșuat. */
  function retry() {
    for (const id of Array.from(failed)) void load(id)
  }

  return { rows, retry }
}
