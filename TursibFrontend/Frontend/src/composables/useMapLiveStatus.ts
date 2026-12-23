// Cât de proaspete sunt datele live și ceasurile după care se reîmprospătează harta.

import { computed, onMounted, onUnmounted, ref, type Ref } from 'vue'
import { useLanguage } from '@/composables/useLanguage'
import type { ApiState } from '@/composables/useApiHealth'
import type { useLiveBusesStore } from '@/stores/liveBuses'
import { deriveLiveStatus } from '@/utils/mapStatus'
import { mapStatusText } from '@/utils/mapStatusText'

/** După atâtea milisecunde fără date încetăm să spunem „se conectează”. */
const SETTLE_MS = 6000

export interface MapLiveStatusOptions {
  store: ReturnType<typeof useLiveBusesStore>
  selectedRouteId: () => number | null
  routeNumbers: Ref<Record<number, string>>
  apiState: Ref<ApiState>
  checkApi: () => Promise<void>
}

export function useMapLiveStatus(options: MapLiveStatusOptions) {
  const { store } = options
  const { currentLanguage, t } = useLanguage()

  /** ceas de 5 s (markerii) */
  const now = ref(Date.now())
  /** ceas de o secundă, pentru „actualizat acum N s” */
  const secondNow = ref(Date.now())
  const online = ref(navigator.onLine)
  const settled = ref(false)
  let clockTimer: ReturnType<typeof setInterval> | null = null
  let secondTimer: ReturnType<typeof setInterval> | null = null
  let settleTimer: ReturnType<typeof setTimeout> | null = null

  const updateOnline = () => {
    online.value = navigator.onLine
    if (online.value && options.apiState.value === 'down') void options.checkApi()
  }

  onMounted(() => {
    clockTimer = setInterval(() => { now.value = Date.now() }, 5000)
    secondTimer = setInterval(() => { if (!document.hidden) secondNow.value = Date.now() }, 1000)
    settleTimer = setTimeout(() => { settled.value = true }, SETTLE_MS)
    window.addEventListener('online', updateOnline)
    window.addEventListener('offline', updateOnline)
  })
  onUnmounted(() => {
    if (clockTimer) clearInterval(clockTimer)
    if (secondTimer) clearInterval(secondTimer)
    if (settleTimer) clearTimeout(settleTimer)
    window.removeEventListener('online', updateOnline)
    window.removeEventListener('offline', updateOnline)
  })

  const liveStatus = computed(() => deriveLiveStatus({
    online: online.value,
    connected: store.connected,
    busCount: store.buses.length,
    newestAt: store.latestPositionAt,
    // `now` bate la 5 s; o poziție mai nouă decât el nu trebuie să pară din viitor
    now: Math.max(now.value, store.latestPositionAt ?? 0),
    settled: settled.value
  }))

  const hasLivePositions = computed(() => liveStatus.value === 'live' || liveStatus.value === 'delayed')

  const statusText = computed(() => mapStatusText({
    status: liveStatus.value,
    buses: store.buses,
    latestPositionAt: store.latestPositionAt,
    now: now.value,
    secondNow: secondNow.value,
    selectedRouteId: options.selectedRouteId(),
    routeNumbers: options.routeNumbers.value,
    language: currentLanguage.value,
    t
  }))

  return { now, secondNow, liveStatus, hasLivePositions, statusText }
}
