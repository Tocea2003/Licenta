import { computed, onBeforeUnmount, reactive, ref, shallowReactive, watch, type Ref } from 'vue'
import apiService, { type Station, type StationScheduleEntry } from '@/services/apiService'
import { expectList, withTimeout } from '@/components/sidebar/requests'
import { usePolling } from '@/composables/usePolling'
import { useLiveBusesStore } from '@/stores/liveBuses'
import {
  liveDepartures,
  mergeDepartures,
  scheduledDepartures,
  type Departure,
  type LineMeta,
  type NearbyStop,
  type StopPrediction,
} from '@/utils/nearby'
import { bucharestClock } from '@/utils/timetablePositions'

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
  /** ziua (în Sibiu) în care a venit fiecare orar: după miezul nopții îl cerem din nou */
  const loadedOn = new Map<number, string>()
  const predictions = shallowReactive(new Map<number, StopPrediction[]>())
  const now = ref(Date.now())

  async function load(stopId: number) {
    const today = bucharestClock(Date.now()).date
    if (loadedOn.get(stopId) === today || loading.has(stopId)) return
    loading.add(stopId)
    failed.delete(stopId)
    try {
      schedules.set(stopId, expectList(await withTimeout(apiService.getStationSchedule(stopId))))
      loadedOn.set(stopId, today)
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
      loadStops()
      if (polling.running.value) void polling.refresh()
    },
    { immediate: true },
  )

  /** Cere orarele care lipsesc sau sunt de ieri (cele eșuate așteaptă reîncercarea). */
  function loadStops() {
    for (const { station } of stops.value) if (!failed.has(station.id)) void load(station.id)
  }

  // Numărătoarea inversă avansează și între două cereri
  const clock = setInterval(() => {
    now.value = Date.now()
    loadStops()
  }, 5000)
  onBeforeUnmount(() => clearInterval(clock))

  const rows = computed<NearbyRow[]>(() => {
    const only = onlyRouteIds.value
    return stops.value.map(stop => {
      const id = stop.station.id
      const schedule = schedules.get(id)
      const live = liveDepartures(id, liveStore.buses, predictions.get(id) ?? [], meta.value, Math.max(now.value, liveStore.latestPositionAt ?? 0))
      const scheduled = schedule ? scheduledDepartures(schedule, now.value, meta.value) : []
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
