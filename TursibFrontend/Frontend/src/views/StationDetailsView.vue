<template>
  <div class="station-page">
    <header class="board-header">
      <div class="board-actions stn-actions">
        <button type="button" @click="goBack" class="board-btn board-btn--back" :aria-label="t('back')">
          <ArrowLeft :size="22" aria-hidden="true" />
        </button>
        <span class="board-spacer"></span>
        <button
          type="button"
          @click="addToFavorites"
          class="board-btn"
          :aria-label="starred ? t('stnInFavorites') : t('addToFavorites')"
          :disabled="!station"
        >
          <Star :size="20" aria-hidden="true" :class="{ 'is-starred': starred }" />
        </button>
        <button
          type="button"
          @click="toggleNotifications"
          class="board-btn"
          :class="{ active: notificationsActive }"
          :aria-pressed="notificationsActive"
          :aria-label="notificationsActive ? t('notifOff') : t('enableNotifications')"
          :disabled="!station"
        >
          <BellRing v-if="notificationsActive" :size="20" aria-hidden="true" />
          <Bell v-else :size="20" aria-hidden="true" />
        </button>
      </div>

      <div class="board-heading">
        <span class="board-eyebrow">{{ t('stationLabel') }}</span>
        <h1 class="board-title">{{ station?.name || (loading ? t('stationLoading') : t('stationLabel')) }}</h1>
        <span v-if="subtitle" class="board-sub">{{ subtitle }}</span>
      </div>

      <div v-if="station" class="board-goto">
        <button type="button" class="goto-btn goto-btn--primary" @click="planTripHere">
          <Navigation :size="18" aria-hidden="true" />{{ t('uxGoHere') }}
        </button>
        <button type="button" class="goto-btn" @click="showOnMap">
          <MapPinned :size="18" aria-hidden="true" />{{ t('planShowOnMap') }}
        </button>
      </div>

      <div v-if="stationLines.length > 1" class="line-filter" role="group" :aria-label="t('stnFilterLines')">
        <button type="button" :class="{ active: selectedLine === null }" :aria-pressed="selectedLine === null" @click="selectedLine = null">{{ t('allLines') }}</button>
        <button
          v-for="line in stationLines"
          :key="line"
          type="button"
          :class="{ active: selectedLine === line }"
          :aria-pressed="selectedLine === line"
          @click="selectedLine = selectedLine === line ? null : line"
        >{{ line }}</button>
      </div>
    </header>

    <Transition name="fade">
      <p
        v-if="notificationMessage"
        class="pg-notice feedback"
        :class="`pg-notice--${notificationMessageType}`"
        :role="notificationMessageType === 'error' ? 'alert' : 'status'"
      >{{ notificationMessage }}</p>
    </Transition>

    <div v-if="loading" class="state-area">
      <PageSkeleton :rows="[68, 68, 68, 68]" />
    </div>

    <div v-else-if="error" class="state-area">
      <PageState
        variant="error"
        :icon="errorKind === 'notFound' ? MapPinOff : WifiOff"
        :title="errorKind === 'notFound' ? t('stationNotFound') : t('stationLoadError')"
        :message="errorKind === 'notFound' ? undefined : error"
        :retry="errorKind !== 'notFound'"
        @retry="loadStationData"
      >
        <RouterLink to="/" class="btn btn-secondary">{{ t('backToMap') }}</RouterLink>
      </PageState>
    </div>

    <section v-else class="departures-section" :aria-label="t('departuresTitle')">
      <RefreshBar
        v-if="updatedAt"
        class="departures-refresh"
        :updated-at="updatedAt"
        :refreshing="refreshing"
        :failed="refreshFailed"
        @refresh="refresh"
      />

      <div class="departures-head" aria-hidden="true">
        <span>{{ t('lineDirection') }}</span>
        <span>{{ t('departsColumn') }}</span>
      </div>

      <!-- Autobuzele live care au această stație ca următoare oprire -->
      <ul v-if="visibleArrivals.length" class="departures departures--live" :aria-label="t('stnLiveArrivals')">
        <li v-for="(arrival, index) in visibleArrivals" :key="arrival.id" class="departure pg-card ux-rise" :style="{ '--ux-i': index }">
          <span class="line-pill line-pill--lg" :style="{ background: arrival.color }">{{ arrival.routeNumber }}</span>
          <span class="departure-info">
            <span class="departure-dest">{{ arrival.direction }}</span>
            <span class="departure-sub">{{ arrival.detail }}</span>
          </span>
          <span class="departure-when">
            <span class="departure-minutes">{{ arrival.eta }}</span>
            <span class="departure-live">{{ t('stnLive') }}</span>
          </span>
        </li>
      </ul>

      <ul v-if="visibleDepartures.length" class="departures">
        <li
          v-for="(departure, index) in visibleDepartures"
          :key="departure.key"
          class="departure pg-card ux-rise"
          :class="{ 'departure--next': index === 0 }"
          :style="{ '--ux-i': index }"
        >
          <span class="line-pill line-pill--lg" :style="{ background: departure.color }">{{ departure.routeNumber }}</span>
          <span class="departure-info">
            <span class="departure-dest">{{ departure.direction }}</span>
            <span class="departure-sub">{{ t('fromSchedule') }} · {{ t('stnInTime', '', { time: formatCountdown(departure.arrivalTime) }) }}</span>
          </span>
          <span class="departure-when">
            <span class="departure-clock">{{ formatClock(departure.arrivalTime) }}</span>
            <span v-if="leaveLabel(departure.arrivalTime)" class="departure-soon">{{ leaveLabel(departure.arrivalTime) }}</span>
          </span>
        </li>
      </ul>

      <PageState v-if="!visibleArrivals.length && !visibleDepartures.length" :icon="BusFront" :title="t('noBusesNextHour')" />

      <template v-if="timetable.length">
        <button type="button" class="timetable-toggle" :aria-expanded="showTimetable" @click="showTimetable = !showTimetable">
          {{ showTimetable ? t('stnHideTimetable') : t('stnShowTimetable') }}
          <ChevronDown :size="18" aria-hidden="true" />
        </button>
        <StationTimetable v-if="showTimetable" :groups="visibleTimetable" />
      </template>

      <RecentStops class="departures-recent" :stops="otherStops" @pick="openStop" @clear="clearRecentStops" />
    </section>
  </div>
</template>

<script setup lang="ts">
import { ref, shallowRef, onMounted, onUnmounted, computed, watch } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import apiService, { type Station, type Route, type StationScheduleEntry } from '@/services/apiService'
import { useFavorites } from '@/composables/useFavorites'
import { enableNotifications as enableNotificationsComposable, disableNotifications } from '@/composables/useNotifications'
import { ArrowLeft, Bell, BellRing, BusFront, ChevronDown, MapPinned, MapPinOff, Navigation, Star, WifiOff } from 'lucide-vue-next'
import RefreshBar from '@/components/page/RefreshBar.vue'
import RecentStops from '@/components/station/RecentStops.vue'
import { useNow } from '@/composables/useNow'
import { useRecentStops, type RecentStop } from '@/composables/useRecentStops'
import { requestTripTo } from '@/composables/tripRequest'
import { expectList } from '@/components/sidebar/requests'
import '@/assets/motion.css'
import PageSkeleton from '@/components/page/PageSkeleton.vue'
import PageState from '@/components/page/PageState.vue'
import StationTimetable from '@/components/station/StationTimetable.vue'
import { apiErrorMessageKey } from '@/utils/apiErrors'
import { formatEta, occupancyLevel } from '@/utils/busPopup'
import { localeFor } from '@/utils/locale'
import { fullTimetable, headsignFor, liveArrivals, mainDestinations, upcomingDepartures } from '@/utils/stationBoard'
import { bucharestClock } from '@/utils/timetablePositions'
import { authService } from '@/services/adminService'
import { useLiveBusesStore } from '@/stores/liveBuses'
import { useLanguage } from '@/composables/useLanguage'

const route = useRoute()
const router = useRouter()
const { addFavorite, isFavorite } = useFavorites()
const { t, currentLanguage } = useLanguage()
const liveStore = useLiveBusesStore()

const stationId = computed(() => parseInt(route.params.id as string))
const station = ref<Station | null>(null)
const routes = ref<Route[]>([])
/** orarul static al stației, încărcat o singură dată (nu se schimbă cât stă pagina deschisă) */
const schedule = shallowRef<StationScheduleEntry[]>([])
const { now, tick } = useNow(1000)
const { recentStops, remember, clear: clearRecentStops } = useRecentStops()
/** Ultimul orar primit (ms). */
const updatedAt = ref<number | null>(null)
const refreshing = ref(false)
const refreshFailed = ref(false)
const loading = ref(true)
const selectedLine = ref<string | null>(null)
const showTimetable = ref(false)
const favoriteAdded = ref(false)
const error = ref<string | null>(null)
const errorKind = ref<'notFound' | 'failed'>('failed')

const notificationsActive = ref(false)
const notificationMessage = ref('')
const notificationMessageType = ref<'success' | 'error' | 'info'>('info')

const directionLabel = (directionId: number) => (directionId === 0 ? t('outbound') : t('inbound'))

// Autobuzele live care urmează să oprească aici, cu linia și destinația din datele stației
const arrivals = computed(() => {
  if (!station.value) return []
  return liveArrivals(liveStore.buses, station.value.id).map(bus => {
    const line = routes.value.find(r => r.id === bus.routeId)
    const scheduled = schedule.value.find(entry => entry.routeId === bus.routeId)
    const level = occupancyLevel(bus.occupancy)
    const details = [t('stnNextStopHere')]
    if (level !== 'unknown') details.push(t(`stnOccupancy_${level}`))
    return {
      id: bus.id,
      routeNumber: line?.routeNumber ?? scheduled?.routeNumber ?? bus.routeNumber ?? String(bus.routeId),
      color: line?.color ?? scheduled?.routeColor ?? '#5f6672',
      direction: headsignFor(schedule.value, bus.routeId, bus.directionId) ?? line?.name ?? bus.routeName ?? '',
      detail: details.join(' · '),
      eta: formatEta(bus.nextStationEta) || t('stnApproaching')
    }
  })
})

// Liniile care opresc aici: din orarul real (StopTimes), rutele asociate stației și autobuzele live.
// RouteStations vine dintr-o singură cursă reprezentativă, deci poate omite linii.
const stationLines = computed(() => {
  const lines = new Set<string>([
    ...routes.value.map(r => r.routeNumber),
    ...schedule.value.map(entry => entry.routeNumber),
    ...arrivals.value.map(arrival => arrival.routeNumber)
  ])
  return [...lines].sort((a, b) => a.localeCompare(b, 'ro', { numeric: true }))
})

const subtitle = computed(() => {
  if (!stationLines.value.length) return ''
  const count = stationLines.value.length
  const lines = count === 1 ? t('stnOneLine') : t('linesCount', '', { n: count })
  const places = mainDestinations(schedule.value)
  return places.length ? `${t('stnToward', '', { places: places.join(t('stnAnd')) })} · ${lines}` : lines
})

const onSelectedLine = <T extends { routeNumber: string }>(items: T[]) =>
  selectedLine.value ? items.filter(item => item.routeNumber === selectedLine.value) : items

const visibleArrivals = computed(() => onSelectedLine(arrivals.value))

// Plecările se recalculează doar la schimbarea minutului, numărătoarea în fiecare secundă
const currentMinute = computed(() => Math.floor(now.value / 60000) * 60000)
const departures = computed(() =>
  upcomingDepartures(schedule.value, new Date(currentMinute.value), directionLabel, Infinity)
)
const visibleDepartures = computed(() =>
  onSelectedLine(departures.value.filter(departure => departure.arrivalTime > now.value)).slice(0, 10)
)

const today = computed(() => bucharestClock(now.value).date)
const timetable = computed(() => fullTimetable(schedule.value, directionLabel, today.value))
const visibleTimetable = computed(() => onSelectedLine(timetable.value))

const starred = computed(() =>
  favoriteAdded.value || (station.value !== null && isFavorite(station.value.latitude, station.value.longitude, 0.00001))
)

const loadStationData = async () => {
  const id = stationId.value
  loading.value = true
  error.value = null

  try {
    // Load station details
    const details = await apiService.getStation(id)
    // Load routes passing through this station directly from DB
    const stationRoutes = await apiService.getStationRoutes(id)
    // Load real schedule from DB
    const stationSchedule = await apiService.getStationSchedule(id)
    // Utilizatorul a trecut între timp la altă stație
    if (id !== stationId.value) return

    routes.value = expectList(stationRoutes)
    schedule.value = expectList(stationSchedule)
    station.value = details
    tick()
    updatedAt.value = Date.now()
    remember(details)
  } catch (err: any) {
    if (id !== stationId.value) return
    if (err?.response?.status === 404) {
      errorKind.value = 'notFound'
      error.value = t('stationNotFound')
    } else {
      console.error('Error loading station data:', err)
      errorKind.value = 'failed'
      error.value = t(apiErrorMessageKey(err) ?? 'pageErrGeneric')
    }
  } finally {
    if (id === stationId.value) loading.value = false
  }
}

/** Reîmprospătare pe loc: dacă eșuează, rămân datele de dinainte. */
const refresh = async () => {
  if (refreshing.value) return
  const id = stationId.value
  refreshing.value = true
  refreshFailed.value = false
  try {
    const [stationRoutes, stationSchedule] = await Promise.all([
      apiService.getStationRoutes(id),
      apiService.getStationSchedule(id)
    ])
    if (id !== stationId.value) return
    routes.value = expectList(stationRoutes)
    schedule.value = expectList(stationSchedule)
    tick()
    updatedAt.value = Date.now()
  } catch {
    if (id === stationId.value) refreshFailed.value = true
  } finally {
    if (id === stationId.value) refreshing.value = false
  }
}

// Pagina lăsată deschisă peste noapte cere orarul zilei noi
watch(today, () => { if (station.value) void refresh() })

const otherStops = computed(() => recentStops.value.filter(stop => stop.id !== stationId.value))
const openStop = (stop: RecentStop) => { router.push(`/station/${stop.id}`) }

const planTripHere = () => {
  if (!station.value) return
  const { id, name, latitude, longitude } = station.value
  requestTripTo({ name, lat: latitude, lon: longitude, stationId: id })
  router.push({ path: '/', query: { tab: 'plan' } })
}

const showOnMap = () => {
  if (!station.value) return
  const { name, latitude, longitude } = station.value
  router.push({ path: '/', query: { lat: String(latitude), lon: String(longitude), zoom: '17', label: name } })
}

/** „Pleacă în N min” pentru plecările din următoarele 5 minute, după orar. */
const leaveLabel = (arrivalTime: number): string => {
  const seconds = Math.floor((arrivalTime - now.value) / 1000)
  if (seconds > 5 * 60) return ''
  return seconds < 60 ? t('tripLeaveNow') : t('tripLeaveIn', 'tripLeaveIn', { n: Math.floor(seconds / 60) })
}

// Aceeași componentă e refolosită la trecerea de la o stație la alta
watch(() => route.params.id, id => {
  if (!id) return
  station.value = null
  routes.value = []
  schedule.value = []
  updatedAt.value = null
  refreshing.value = false
  refreshFailed.value = false
  selectedLine.value = null
  showTimetable.value = false
  favoriteAdded.value = false
  notificationMessage.value = ''
  loadStationData()
})

const formatCountdown = (arrivalTime: number): string => {
  const seconds = Math.floor((arrivalTime - now.value) / 1000)
  if (seconds < 60) return '<1 min'
  return `${Math.floor(seconds / 60)} min`
}

const formatClock = (timestamp: number): string =>
  new Date(timestamp).toLocaleTimeString(localeFor(currentLanguage.value), { hour: '2-digit', minute: '2-digit', timeZone: 'Europe/Bucharest' })

const goBack = () => {
  router.back()
}

const showMessage = (message: string, type: 'success' | 'error' | 'info') => {
  notificationMessage.value = message
  notificationMessageType.value = type
  setTimeout(() => { notificationMessage.value = '' }, 5000)
}

const addToFavorites = async () => {
  if (!station.value) return
  if (!authService.isAuthenticated()) {
    showMessage(t('loginRequired'), 'error')
    return
  }
  if (starred.value) {
    showMessage(t('stnInFavorites'), 'info')
    return
  }

  const added = await addFavorite({
    name: station.value.name,
    address: station.value.name,
    lat: station.value.latitude,
    lon: station.value.longitude,
    type: 'custom',
    icon: 'pin'
  })
  if (added) {
    favoriteAdded.value = true
    showMessage(t('stationAddedFavorite'), 'success')
  } else {
    showMessage(t('pageFavSaveError'), 'error')
  }
}

const toggleNotifications = async () => {
  if (!station.value) return

  if (notificationsActive.value) {
    disableNotifications()
    notificationsActive.value = false
    showMessage(t('notifDisabledMsg'), 'info')
    return
  }

  if (!('Notification' in window)) {
    showMessage(t('notifUnsupported'), 'error')
    return
  }

  const success = await enableNotificationsComposable(stationId.value)
  if (success) {
    notificationsActive.value = true
    showMessage(t('notifEnabledForStation', '', { station: station.value.name }), 'success')
  } else {
    showMessage(t('notifPermissionNeeded'), 'error')
  }
}

onMounted(() => {
  loadStationData()
  liveStore.subscribe()
})

onUnmounted(() => {
  liveStore.unsubscribe()
})
</script>

<style scoped>
.station-page {
  display: flex;
  flex-direction: column;
  font-variant-numeric: tabular-nums;
}

.board-header {
  display: flex;
  flex-direction: column;
  gap: 14px;
  padding: 12px 16px 20px;
  background: var(--stn-band);
  color: #fff;
}

.board-actions {
  display: flex;
  align-items: center;
  gap: 8px;
}

.board-spacer {
  flex: 1;
}

.board-btn {
  width: 44px;
  height: 44px;
  flex-shrink: 0;
  border: 1px solid #3a3e48;
  border-radius: 12px;
  background: transparent;
  color: #fff;
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
}

.board-btn--back {
  border-color: transparent;
  margin-left: -8px;
}

.board-btn:hover:not(:disabled) {
  background: #2b2e36;
}

.board-btn.active,
.board-btn.active:hover {
  background: #fff;
  color: #16181d;
}

.board-btn:focus-visible,
.line-filter button:focus-visible {
  outline: none;
  box-shadow: 0 0 0 3px #8aa2f5;
}

.board-btn:disabled {
  opacity: 0.5;
}

.is-starred {
  fill: #e8a100;
  stroke: #e8a100;
}

.board-heading {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.board-eyebrow {
  font-size: 13px;
  font-weight: var(--fw-semibold);
  letter-spacing: 0.06em;
  text-transform: uppercase;
  color: #b9bcc4;
}

.board-title {
  margin: 0;
  font-family: var(--font-display);
  font-size: 32px;
  font-weight: var(--fw-heavy);
  letter-spacing: -0.02em;
  line-height: 1.1;
  color: #fff;
  overflow-wrap: anywhere;
}

.board-sub {
  font-size: 14px;
  color: #d5d7dc;
}

.line-filter {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.line-filter button {
  min-width: 44px;
  min-height: 44px;
  padding: 0 14px;
  border-radius: var(--radius-full);
  border: 1px solid #3a3e48;
  background: transparent;
  color: #fff;
  font: inherit;
  font-size: 14px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.line-filter button.active {
  background: #fff;
  border-color: #fff;
  color: #16181d;
}

.board-goto {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.goto-btn {
  flex: 1 1 140px;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: 8px;
  min-height: 48px;
  padding: 0 14px;
  border: 1px solid #3a3e48;
  border-radius: 12px;
  background: transparent;
  color: #fff;
  font: inherit;
  font-size: 15px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.goto-btn:hover {
  background: #2b2e36;
}

.goto-btn--primary,
.goto-btn--primary:hover {
  border-color: #fff;
  background: #fff;
  color: #16181d;
}

.goto-btn:focus-visible {
  outline: none;
  box-shadow: 0 0 0 3px #8aa2f5;
}

.departures-refresh {
  padding-top: 6px;
}

.departures-recent {
  padding: 12px 4px 0;
}

.departure--next {
  border-color: var(--text-primary);
  box-shadow: 0 0 0 1px var(--text-primary);
}

.departure-soon {
  padding: 2px 8px;
  border-radius: var(--radius-full);
  background: var(--accent-primary);
  color: var(--text-on-accent);
  font-size: 12px;
  font-weight: var(--fw-bold);
}

.feedback {
  margin: 12px 16px 0;
}

.state-area {
  padding: 16px;
}

.departures-section {
  display: flex;
  flex-direction: column;
  gap: 6px;
  padding: 0 12px calc(24px + var(--safe-bottom));
}

.departures-head {
  display: flex;
  justify-content: space-between;
  padding: 14px 8px 2px;
  font-size: 12px;
  font-weight: var(--fw-bold);
  letter-spacing: 0.06em;
  text-transform: uppercase;
  color: var(--text-secondary);
}

.departures {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.departures--live .departure {
  border-color: var(--live);
}

.departure {
  display: flex;
  align-items: center;
  gap: 12px;
  min-height: 62px;
  padding: 10px 12px;
}

.departure-info {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
}

.departure-dest {
  font-size: 16px;
  font-weight: var(--fw-bold);
  line-height: 1.3;
}

.departure-sub {
  font-size: 13px;
  color: var(--text-secondary);
}

.departure-when {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  white-space: nowrap;
}

.departure-minutes {
  font-family: var(--font-display);
  font-size: 22px;
  font-weight: var(--fw-heavy);
  line-height: 1.2;
}

.departure-clock {
  font-family: var(--font-display);
  font-size: 20px;
  font-weight: var(--fw-bold);
}

.departure-live {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  font-size: 12px;
  font-weight: var(--fw-bold);
  color: var(--live-ink);
}

.departure-live::before {
  content: '';
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: var(--live);
}

.timetable-toggle {
  align-self: flex-start;
  display: inline-flex;
  align-items: center;
  gap: 6px;
  min-height: 44px;
  margin-top: 6px;
  padding: 0 8px;
  border: none;
  border-radius: var(--radius-md);
  background: none;
  color: var(--accent-primary);
  font: inherit;
  font-size: 14px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.timetable-toggle:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.timetable-toggle svg {
  transition: transform 0.15s ease;
}

.timetable-toggle[aria-expanded='true'] svg {
  transform: rotate(180deg);
}

.fade-enter-active,
.fade-leave-active { transition: opacity 0.2s ease; }
.fade-enter-from,
.fade-leave-to { opacity: 0; }
</style>
