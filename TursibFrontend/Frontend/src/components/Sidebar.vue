<template>
  <aside class="sidebar" :aria-label="t('planning')">

    <!-- Header -->
    <header class="sidebar-header">
      <span class="brand-mark" aria-hidden="true"><BusFront :size="20" /></span>
      <span class="brand-text">
        <span class="brand-name">Tursib</span>
        <span class="brand-sub">Sibiu</span>
      </span>
      <span v-if="liveBusesStore.buses.length" class="live-badge" :title="liveSourceLabel">{{ t('live') }}</span>
      <button type="button" class="icon-btn close-panel" :aria-label="t('planClosePanel')" @click="emit('close')">
        <X :size="20" aria-hidden="true" />
      </button>
    </header>

    <!-- Tab Bar -->
    <nav class="tab-bar" role="tablist">
      <button
        v-for="tab in tabs"
        :id="`panel-tab-${tab.id}`"
        :key="tab.id"
        type="button"
        role="tab"
        :aria-selected="activeTab === tab.id"
        @click="activeTab = tab.id"
        :class="['tab-btn', { active: activeTab === tab.id }]"
      >
        <component :is="tab.icon" :size="18" aria-hidden="true" />
        <span class="tab-label">{{ tab.label }}</span>
      </button>
    </nav>

    <div ref="contentEl" class="tab-content" role="tabpanel" :aria-labelledby="`panel-tab-${activeTab}`">

      <p v-if="activeTab !== 'routes' && stationsStatus === 'loading' && !allStations.length" class="section-hint" role="status">
        {{ t('planLoadingStops') }}
      </p>
      <PanelState
        v-else-if="activeTab !== 'routes' && stationsStatus === 'error'"
        compact
        tone="warning"
        retryable
        :icon="WifiOff"
        :title="t('planOfflineTitle')"
        :text="t('planStationsError')"
        @retry="emit('retryStations')"
      />

      <!-- ==================== TAB: TRASEE ==================== -->
      <template v-if="activeTab === 'routes'">
        <PanelSkeleton v-if="loading" :label="t('loadingRoutes')" :count="7" />

        <PanelState
          v-else-if="routesError"
          tone="error"
          retryable
          :icon="ServerOff"
          :title="t('planOfflineTitle')"
          :text="t('planRoutesError')"
          @retry="loadRoutes"
        />

        <PanelState
          v-else-if="routes.length === 0"
          retryable
          :icon="MapIcon"
          :title="t('planNoRoutesTitle')"
          :text="t('planNoRoutesText')"
          @retry="loadRoutes"
        />

        <template v-else>
          <PanelState
            v-if="routesStale"
            compact
            tone="warning"
            retryable
            :icon="WifiOff"
            :title="t('planOfflineTitle')"
            :text="t('planSavedRoutes')"
            @retry="loadRoutes"
          />

          <p class="section-hint">{{ t('selectRouteHint') }}</p>

          <ul class="card-list">
            <li
              v-for="route in routes"
              :key="route.id"
              class="route-row"
              :class="{ active: selectedRouteId === route.id }"
              :style="{ '--line-color': route.color || '#5f6672' }"
            >
              <button
                type="button"
                class="route-item"
                :aria-pressed="selectedRouteId === route.id"
                :aria-expanded="selectedRouteId === route.id"
                @click="selectRoute(route.id)"
              >
                <span class="line-pill line-pill--lg" :style="{ background: route.color || '#5f6672' }">{{ route.routeNumber }}</span>
                <span class="route-name">{{ route.name }}</span>
                <ChevronDown :size="18" class="route-chevron" aria-hidden="true" />
              </button>

              <!-- Stațiile traseului selectat, chiar sub linia lui -->
              <div v-if="selectedRouteId === route.id" class="stations-section">
                <PanelSkeleton v-if="loadingStations" :label="t('planLoadingStops')" :count="3" />
                <PanelState
                  v-else-if="routeStationsError"
                  compact
                  tone="error"
                  retryable
                  :icon="ServerOff"
                  :title="t('planOfflineTitle')"
                  :text="t('planRouteStationsError')"
                  @retry="loadRouteStations(route.id)"
                />
                <p v-else-if="currentStations.length === 0" class="section-hint">{{ t('planNoStops') }}</p>
                <template v-else>
                  <div class="section-title">
                    <span>{{ t('routeStations') }}</span>
                    <span class="count">{{ currentStations.length }}</span>
                  </div>
                  <ol class="stations-list">
                    <li v-for="station in currentStations" :key="station.id" class="station-row">
                      <span class="station-dot" aria-hidden="true"></span>
                      <span>{{ station.name }}</span>
                    </li>
                  </ol>
                  <button type="button" class="map-btn" @click="emit('close')">
                    <MapPinned :size="18" aria-hidden="true" />
                    {{ t('planShowOnMap') }}
                  </button>
                </template>
              </div>
            </li>
          </ul>
        </template>
      </template>

      <!-- ==================== TAB: ORAR ==================== -->
      <template v-else-if="activeTab === 'schedule'">
        <div class="search-box">
          <label class="field field--search">
            <Search :size="18" class="field-icon" aria-hidden="true" />
            <span class="sr-only">{{ t('searchStationPlaceholder') }}</span>
            <input
              v-model="scheduleQuery"
              @input="onScheduleInput"
              :placeholder="t('searchStationPlaceholder')"
              class="field-input"
              autocomplete="off"
            />
            <button v-if="scheduleQuery" type="button" @click="clearSchedule" class="icon-btn" :aria-label="t('close')">
              <X :size="18" aria-hidden="true" />
            </button>
          </label>

          <div v-if="filteredScheduleStations.length > 0 && !selectedScheduleStation" class="autocomplete">
            <button
              v-for="s in filteredScheduleStations.slice(0, 7)"
              :key="s.id"
              type="button"
              @click="selectScheduleStation(s)"
              class="autocomplete-item"
            >
              <Bus :size="16" class="ac-icon" aria-hidden="true" />
              <span class="ac-name">{{ s.name }}</span>
            </button>
          </div>
        </div>

        <div v-if="selectedScheduleStation" class="schedule-panel">
          <div class="board-header">
            <div class="board-heading">
              <span class="board-eyebrow">{{ t('stationLabel') }}</span>
              <h2 class="board-title">{{ selectedScheduleStation.name }}</h2>
            </div>
            <button
              type="button"
              class="icon-btn board-map"
              :aria-label="t('planShowOnMap')"
              @click="showStationOnMap(selectedScheduleStation)"
            >
              <MapPinned :size="20" aria-hidden="true" />
            </button>
          </div>

          <PanelSkeleton v-if="loadingSchedule" :label="t('loadingSchedule')" :count="4" />

          <PanelState
            v-else-if="scheduleError"
            tone="error"
            retryable
            :icon="ServerOff"
            :title="t('planOfflineTitle')"
            :text="t('planScheduleError')"
            @retry="loadSchedule(selectedScheduleStation)"
          />

          <PanelState
            v-else-if="scheduleETAs.length === 0"
            retryable
            :icon="CalendarX2"
            :title="t('noServicesNextHour')"
            @retry="loadSchedule(selectedScheduleStation)"
          />

          <template v-else>
            <div class="section-title"><span>{{ t('planNextHour') }}</span></div>
            <ul class="card-list">
              <li
                v-for="(eta, index) in scheduleETAs"
                :key="`${eta.routeNumber}-${eta.arrivalTime}`"
                class="departure"
                :class="{ next: index === 0 }"
              >
                <span class="line-pill line-pill--lg" :style="{ background: eta.color }">{{ eta.routeNumber }}</span>
                <span class="departure-info">
                  <span class="departure-dest">{{ eta.direction || eta.routeName }}</span>
                  <span class="departure-sub">{{ eta.routeName }}</span>
                </span>
                <span class="departure-when">
                  <span class="departure-time" :class="{ urgent: eta.countdown < 120 }">{{ formatETA(eta.countdown) }}</span>
                  <span class="departure-clock">{{ formatClock(eta.arrivalTime) }}</span>
                </span>
              </li>
            </ul>
          </template>
        </div>

        <PanelState
          v-else-if="scheduleQuery && filteredScheduleStations.length === 0 && stationsStatus === 'ready'"
          :icon="SearchX"
          :title="t('planNoStationMatch')"
        />

        <PanelState
          v-else-if="!scheduleQuery"
          :icon="Clock"
          :title="t('realtimeSchedule')"
          :text="t('searchStationScheduleHint')"
        />
      </template>

      <!-- ==================== TAB: PLANIFICARE ==================== -->
      <template v-else>
        <section class="plan-form">
          <h2 class="plan-title">{{ t('whereTo') }}</h2>

          <div class="endpoints">
            <div class="endpoints-rail" aria-hidden="true">
              <span class="rail-start"></span>
              <span class="rail-line"></span>
              <span class="rail-end"></span>
            </div>

            <div class="endpoints-fields">
              <!-- Plecare -->
              <div class="endpoint">
                <div v-if="planOrigin" class="field field--filled">
                  <span class="field-text">
                    <span class="field-label">{{ t('fieldFrom') }}</span>
                    <span class="field-value">{{ planOrigin.name }}</span>
                  </span>
                  <button type="button" @click="clearOrigin" class="icon-btn" :aria-label="t('close')"><X :size="18" aria-hidden="true" /></button>
                </div>
                <label v-else class="field">
                  <span class="field-text">
                    <span class="field-label">{{ t('fieldFrom') }}</span>
                    <input v-model="planOriginQuery" @input="debouncedOriginInput"
                      :placeholder="t('originPlaceholder')" class="field-input" autocomplete="off" />
                  </span>
                  <button v-if="planOriginQuery" type="button" @click="clearOrigin" class="icon-btn" :aria-label="t('close')"><X :size="18" aria-hidden="true" /></button>
                </label>
                <div v-if="!planOrigin && originSuggestions.length > 0" class="autocomplete">
                  <button v-for="s in originSuggestions" :key="`${s.type}-${s.name}`" type="button"
                    @click="selectOrigin(s)" class="autocomplete-item">
                    <component :is="s.type === 'station' ? Bus : MapPin" :size="16" class="ac-icon" aria-hidden="true" />
                    <span class="ac-text">
                      <span class="ac-name">{{ s.name }}</span>
                      <span v-if="s.subtext" class="ac-sub">{{ s.subtext }}</span>
                    </span>
                  </button>
                </div>
              </div>

              <!-- Destinație -->
              <div class="endpoint">
                <div v-if="planDest" class="field field--filled">
                  <span class="field-text">
                    <span class="field-label">{{ t('fieldTo') }}</span>
                    <span class="field-value">{{ planDest.name }}</span>
                  </span>
                  <button type="button" @click="clearDest" class="icon-btn" :aria-label="t('close')"><X :size="18" aria-hidden="true" /></button>
                </div>
                <label v-else class="field">
                  <span class="field-text">
                    <span class="field-label">{{ t('fieldTo') }}</span>
                    <input v-model="planDestQuery" @input="debouncedDestInput"
                      :placeholder="t('destinationPlaceholder')" class="field-input" autocomplete="off" />
                  </span>
                  <button v-if="planDestQuery" type="button" @click="clearDest" class="icon-btn" :aria-label="t('close')"><X :size="18" aria-hidden="true" /></button>
                </label>
                <div v-if="!planDest && destSuggestions.length > 0" class="autocomplete">
                  <button v-for="s in destSuggestions" :key="`${s.type}-${s.name}`" type="button"
                    @click="selectDest(s)" class="autocomplete-item">
                    <component :is="s.type === 'station' ? Bus : MapPin" :size="16" class="ac-icon" aria-hidden="true" />
                    <span class="ac-text">
                      <span class="ac-name">{{ s.name }}</span>
                      <span v-if="s.subtext" class="ac-sub">{{ s.subtext }}</span>
                    </span>
                  </button>
                </div>
              </div>
            </div>

            <button type="button" class="swap-btn" @click="swapEndpoints" :aria-label="t('swapEndpoints')">
              <ArrowUpDown :size="18" aria-hidden="true" />
            </button>
          </div>

          <!-- Când -->
          <div class="segmented" role="group" :aria-label="t('when')">
            <button type="button" :class="{ active: planMode === 'leaveNow' }" :aria-pressed="planMode === 'leaveNow'" @click="planMode = 'leaveNow'">{{ t('leaveNow') }}</button>
            <button type="button" :class="{ active: planMode === 'departAt' }" :aria-pressed="planMode === 'departAt'" @click="planMode = 'departAt'">{{ t('departAt') }}</button>
            <button type="button" :class="{ active: planMode === 'arriveBy' }" :aria-pressed="planMode === 'arriveBy'" @click="planMode = 'arriveBy'">{{ t('arriveBy') }}</button>
          </div>

          <div class="datetime-row">
            <label class="field field--compact">
              <span class="field-text">
                <span class="field-label">{{ t('date') }}</span>
                <input v-model="planDate" type="date" class="field-input" />
              </span>
            </label>
            <label v-if="planMode !== 'leaveNow'" class="field field--compact">
              <span class="field-text">
                <span class="field-label">{{ planMode === 'arriveBy' ? t('arrivalTime') : t('departureTime') }}</span>
                <input v-model="planTime" type="time" class="field-input" required />
              </span>
            </label>
          </div>

          <button type="button" @click="searchRoutes" :disabled="(!planOrigin && !planOriginQuery.trim()) || (!planDest && !planDestQuery.trim()) || (planMode !== 'leaveNow' && !planTime) || isSearching" class="btn-search-routes">
            <span v-if="isSearching" class="spinner-small" aria-hidden="true"></span>
            <Search v-else :size="18" aria-hidden="true" />
            {{ isSearching ? t('searching') : t('searchTrips') }}
          </button>
        </section>

        <!-- Rezultate și stări -->
        <div ref="resultsEl" class="plan-outcome">
          <PanelSkeleton v-if="isSearching" variant="results" :label="t('searching')" :count="3" />

          <PanelState
            v-else-if="planError === 'server'"
            tone="error"
            retryable
            :icon="ServerOff"
            :title="t('planSearchErrorTitle')"
            :text="t('planSearchError')"
            @retry="searchRoutes"
          />

          <PanelState
            v-else-if="planError === 'address'"
            tone="warning"
            :icon="MapPinOff"
            :title="t('planAddressTitle')"
            :text="t('planAddressError')"
          />

          <section v-else-if="planResults.length > 0" class="plan-results" :aria-label="t('selectedResults')">
            <div class="results-header">
              <span class="section-title">{{ planResults.length }} {{ planResults.length === 1 ? t('resultSingular') : t('selectedResults') }}</span>
              <span class="results-sub">{{ planResults[0]?.originName }} → {{ planResults[0]?.destName }}</span>
            </div>

            <PlanResultCard
              v-for="(result, idx) in planResults"
              :key="idx"
              :result="result"
              :best="idx === 0"
              :selected="selectedResultIdx === idx"
              @select="selectPlanResult(result, idx)"
              @show-map="emit('close')"
            />
          </section>

          <PanelState
            v-else-if="searchDone"
            :icon="SearchX"
            :title="t('noTripsFound')"
            :text="t('tryDifferentTime')"
          />

          <PanelState
            v-else-if="!planOrigin && !planDest"
            :icon="Compass"
            :title="t('tripPlanningTitle')"
            :text="t('tripPlanningHint')"
          />
        </div>
      </template>
    </div>

  </aside>
</template>

<script setup lang="ts">
import { computed, nextTick, ref, watch, onMounted, onUnmounted } from 'vue'
import apiService, { type Route, type Station, type StationScheduleEntry } from '@/services/apiService'
import { useLanguage } from '@/composables/useLanguage'
import { useLiveBusesStore } from '@/stores/liveBuses'
import { useStatistics } from '@/composables/useStatistics'
import { useRecentSearches } from '@/composables/useRecentSearches'
import { searchAddresses } from '@/services/geocodingService'
import PanelSkeleton from '@/components/sidebar/PanelSkeleton.vue'
import PanelState from '@/components/sidebar/PanelState.vue'
import PlanResultCard from '@/components/sidebar/PlanResultCard.vue'
import { expectList, isServerFailure, withTimeout } from '@/components/sidebar/requests'
import {
  ArrowUpDown, Bus, BusFront, CalendarX2, ChevronDown, Clock, Compass,
  Map as MapIcon, MapPin, MapPinned, MapPinOff, Route as RouteIcon, Search, SearchX, ServerOff, WifiOff, X
} from 'lucide-vue-next'

// Props
const props = withDefaults(defineProps<{
  allStations?: Station[]
  stationsStatus?: 'loading' | 'ready' | 'error'
}>(), {
  allStations: () => [],
  stationsStatus: 'ready'
})

const { t } = useLanguage()

// Sursa pozițiilor live (tooltip pe badge-ul LIVE): pipeline-ul MQTT → Kafka → SignalR sau Firebase
const liveBusesStore = useLiveBusesStore()
const liveSourceLabel = computed(() =>
  liveBusesStore.source === 'signalr' ? t('liveSourceSignalr')
    : liveBusesStore.source === 'firebase' ? t('liveSourceFirebase')
      : t('live'))
const { recordRouteUsage, incrementTrips } = useStatistics()
const { addRecentSearch } = useRecentSearches()

// Emits
const emit = defineEmits<{
  routeSelected: [routeId: number, stations: Station[]]
  planSelected: [plan: PlanResult]
  locationSelected: [location: { lat: number; lon: number; name: string }]
  retryStations: []
  close: []
}>()

// ===================== TABS =====================
type TabId = 'routes' | 'schedule' | 'plan'
const activeTab = ref<TabId>('plan')
const tabs = computed(() => [
  { id: 'plan' as TabId, icon: RouteIcon, label: t('planning') },
  { id: 'schedule' as TabId, icon: Clock, label: t('schedule') },
  { id: 'routes' as TabId, icon: MapIcon, label: t('routes') },
])

watch(activeTab, (newTab) => {
  if (newTab !== 'routes' && selectedRouteId.value !== null) deselectRoute()
})

// ===================== TAB: TRASEE =====================
const ROUTES_CACHE_KEY = 'routesList.v2'
const ROUTES_CACHE_TTL_MS = 30 * 60 * 1000

const routes = ref<Route[]>([])
const loading = ref(true)
const routesError = ref(false)
const routesStale = ref(false) // lista salvată, pentru că serverul nu răspunde
const selectedRouteId = ref<number | null>(null)
const currentStations = ref<Station[]>([])
const loadingStations = ref(false)
const routeStationsError = ref(false)
const stationsCache = new Map<number, Station[]>()

const readCachedRoutes = (): { list: Route[]; fresh: boolean } | null => {
  try {
    const list = JSON.parse(localStorage.getItem(ROUTES_CACHE_KEY) ?? 'null')
    if (!Array.isArray(list) || list.length === 0) return null
    const savedAt = Number(localStorage.getItem(`${ROUTES_CACHE_KEY}.ts`))
    return { list, fresh: Date.now() - savedAt < ROUTES_CACHE_TTL_MS }
  } catch {
    return null
  }
}

const loadRoutes = async () => {
  loading.value = true
  routesError.value = false
  routesStale.value = false
  const cached = readCachedRoutes()
  if (cached?.fresh) {
    routes.value = cached.list
    loading.value = false
    return
  }
  try {
    routes.value = expectList(await withTimeout(apiService.getRoutes()))
    if (routes.value.length > 0) {
      localStorage.setItem(ROUTES_CACHE_KEY, JSON.stringify(routes.value))
      localStorage.setItem(`${ROUTES_CACHE_KEY}.ts`, Date.now().toString())
    }
  } catch {
    if (cached) {
      routes.value = cached.list
      routesStale.value = true
    } else {
      routesError.value = true
    }
  } finally {
    loading.value = false
  }
}

const deselectRoute = () => {
  selectedRouteId.value = null
  currentStations.value = []
  loadingStations.value = false
  routeStationsError.value = false
  emit('routeSelected', 0, [])
}

const loadRouteStations = async (routeId: number) => {
  routeStationsError.value = false
  const cached = stationsCache.get(routeId)
  if (cached) {
    currentStations.value = cached
    loadingStations.value = false
    emit('routeSelected', routeId, cached)
    return
  }
  currentStations.value = []
  loadingStations.value = true
  try {
    const stations = expectList(await withTimeout(apiService.getRouteStations(routeId)))
    stationsCache.set(routeId, stations)
    if (selectedRouteId.value !== routeId) return // între timp s-a ales altă linie
    currentStations.value = stations
    emit('routeSelected', routeId, stations)
  } catch {
    if (selectedRouteId.value !== routeId) return
    routeStationsError.value = true
    emit('routeSelected', 0, [])
  } finally {
    if (selectedRouteId.value === routeId) loadingStations.value = false
  }
}

const selectRoute = async (routeId: number) => {
  if (selectedRouteId.value === routeId) {
    deselectRoute()
    return
  }
  recordRouteUsage(routeId)
  selectedRouteId.value = routeId
  await loadRouteStations(routeId)
}

// ===================== TAB: ORAR =====================
interface ETAItem {
  routeNumber: string
  routeName: string
  direction: string
  arrivalTime: number
  countdown: number
  color: string
}

const scheduleQuery = ref('')
const selectedScheduleStation = ref<Station | null>(null)
const filteredScheduleStations = ref<Station[]>([])
const scheduleETAs = ref<ETAItem[]>([])
const loadingSchedule = ref(false)
const scheduleError = ref(false)
let countdownTimer: number | null = null
let scheduleRequest = 0

const stopCountdown = () => {
  if (countdownTimer) clearInterval(countdownTimer)
  countdownTimer = null
}

/** Anulează răspunsul în zbor și golește tabela. */
const resetSchedule = () => {
  scheduleRequest++
  stopCountdown()
  scheduleETAs.value = []
  loadingSchedule.value = false
  scheduleError.value = false
}

const onScheduleInput = () => {
  if (selectedScheduleStation.value) resetSchedule()
  selectedScheduleStation.value = null
  const q = scheduleQuery.value.toLowerCase().trim()
  filteredScheduleStations.value = q && props.allStations
    ? props.allStations.filter(s => s.name.toLowerCase().includes(q))
    : []
}

const selectScheduleStation = async (station: Station) => {
  selectedScheduleStation.value = station
  scheduleQuery.value = station.name
  filteredScheduleStations.value = []
  addRecentSearch({
    query: station.name,
    type: 'station',
    result: { name: station.name, lat: station.latitude, lon: station.longitude, stationId: station.id }
  })
  await loadSchedule(station)
}

const loadSchedule = async (station: Station) => {
  resetSchedule()
  const request = scheduleRequest
  loadingSchedule.value = true
  try {
    const schedule = expectList(await withTimeout(apiService.getStationSchedule(station.id)))
    if (request !== scheduleRequest) return
    buildETAs(schedule)
    startCountdown()
  } catch {
    if (request === scheduleRequest) scheduleError.value = true
  } finally {
    if (request === scheduleRequest) loadingSchedule.value = false
  }
}

const buildETAs = (schedule: StationScheduleEntry[]) => {
  const now = new Date()
  const currentMinutes = now.getHours() * 60 + now.getMinutes()
  const etas: ETAItem[] = []
  const seen = new Set<string>()
  for (const entry of schedule) {
    const entryMinutes = parseTimeToMinutes(entry.departureTime)
    if (entryMinutes === null) continue
    const diffSeconds = (entryMinutes - currentMinutes) * 60
    if (diffSeconds < 0 || diffSeconds > 3600) continue
    const dedupeKey = `${entry.routeNumber}-${entry.departureTime}`
    if (seen.has(dedupeKey)) continue
    seen.add(dedupeKey)
    etas.push({
      routeNumber: entry.routeNumber,
      routeName:   entry.routeName,
      direction:   entry.direction || (entry.directionId === 0 ? t('planOutbound') : t('planReturn')),
      arrivalTime: Date.now() + diffSeconds * 1000,
      countdown:   diffSeconds,
      color:       entry.routeColor || '#3b82f6',
    })
  }
  scheduleETAs.value = etas.sort((a, b) => a.arrivalTime - b.arrivalTime).slice(0, 10)
}

const startCountdown = () => {
  if (countdownTimer) clearInterval(countdownTimer)
  countdownTimer = window.setInterval(() => {
    const now = Date.now()
    scheduleETAs.value = scheduleETAs.value
      .map(e => ({ ...e, countdown: Math.max(0, Math.floor((e.arrivalTime - now) / 1000)) }))
      .filter(e => e.countdown > 0)
  }, 1000)
}

const formatETA = (seconds: number): string => {
  if (seconds < 60) return `${seconds}s`
  return `${Math.floor(seconds / 60)} min`
}

const formatClock = (timestamp: number): string => {
  const date = new Date(timestamp)
  return `${String(date.getHours()).padStart(2, '0')}:${String(date.getMinutes()).padStart(2, '0')}`
}

const clearSchedule = () => {
  scheduleQuery.value = ''
  selectedScheduleStation.value = null
  filteredScheduleStations.value = []
  resetSchedule()
}

const showStationOnMap = (station: Station) => {
  emit('locationSelected', { lat: station.latitude, lon: station.longitude, name: station.name })
  emit('close')
}

// ===================== TAB: PLANIFICARE =====================

interface PlanLocation {
  type: 'station' | 'address'
  name: string
  lat: number
  lon: number
  stationId?: number
}

interface Suggestion {
  type: 'station' | 'address'
  name: string
  lat: number
  lon: number
  stationId?: number
  subtext?: string     // suburb / city line
}

export interface PlanResult {
  type: 'direct' | 'transfer'
  route1Id: number
  route1Number: string
  route1Name: string
  route1Color: string
  stationsBetween: number
  route2Id?: number
  route2Number?: string
  route2Name?: string
  route2Color?: string
  route1StationsCount?: number
  route2StationsCount?: number
  transferStation?: Station
  departureTime: string
  arrivalTime: string
  minutesUntil: number
  boardingStation: Station
  alightingStation: Station
  originLat: number
  originLon: number
  originName: string
  destLat: number
  destLon: number
  destName: string
  walkToStartMinutes?: number
  walkToEndMinutes?: number
  busSegments: {
    routeId: number
    routeNumber: string
    routeName: string
    color: string
    startStationName: string
    endStationName: string
    stationCount: number
  }[]
}

const planOriginQuery   = ref('')
const planDestQuery     = ref('')
const planTime          = ref(new Date().toTimeString().substring(0, 5))
const planDate          = ref(new Date().toISOString().split('T')[0]) // Data selectată (azi implicit)
const planMode           = ref<'leaveNow' | 'departAt' | 'arriveBy'>('leaveNow')
const planOrigin        = ref<PlanLocation | null>(null)
const planDest          = ref<PlanLocation | null>(null)
const originSuggestions = ref<Suggestion[]>([])
const destSuggestions   = ref<Suggestion[]>([])
const planResults       = ref<PlanResult[]>([])
const isSearching       = ref(false)
const searchDone        = ref(false)
const planError         = ref<'server' | 'address' | null>(null)

// Haversine distance in meters
const haversineM = (lat1: number, lon1: number, lat2: number, lon2: number): number => {
  const R = 6371000, dLat = (lat2 - lat1) * Math.PI / 180, dLon = (lon2 - lon1) * Math.PI / 180
  const a = Math.sin(dLat/2)**2 + Math.cos(lat1*Math.PI/180)*Math.cos(lat2*Math.PI/180)*Math.sin(dLon/2)**2
  return R * 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a))
}
const walkMin = (lat1: number, lon1: number, lat2: number, lon2: number) =>
  Math.ceil(haversineM(lat1, lon1, lat2, lon2) * 1.3 / 83) // 5 km/h walking

const nearestStations = (lat: number, lon: number, n: number): Station[] => {
  if (!props.allStations?.length) return []
  return [...props.allStations]
    .sort((a, b) => haversineM(lat, lon, a.latitude, a.longitude) - haversineM(lat, lon, b.latitude, b.longitude))
    .slice(0, n)
}

const normalizeText = (value: string) =>
  value
    .toLowerCase()
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')

const normalizeAddressInput = (value: string) => {
  let normalized = value.trim()
  // Corecteaza cateva greseli uzuale de tastare pentru adrese.
  normalized = normalized.replace(/\bstarfa\b/gi, 'strada')
  normalized = normalized.replace(/\bstarda\b/gi, 'strada')
  normalized = normalized.replace(/\bstr\.?\b/gi, 'strada')
  return normalized
}

const looksLikeAddress = (value: string) => {
  const v = normalizeText(value)
  const hasRoadWord = /\b(strada|str|bulevard|bd|aleea|piata|calea|nr)\b/.test(v)
  const hasHouseNumber = /\b\d+[a-z]?\b/.test(v)
  return hasRoadWord || hasHouseNumber
}

// Geocoding via shared service (Nominatim, exact address support)
const geocode = async (query: string): Promise<Suggestion[]> => {
  const results = await searchAddresses(query)
  return results.map(r => ({
    type: 'address' as const,
    name: r.displayName,
    lat: r.lat,
    lon: r.lon,
    subtext: [r.addressDetails.suburb, r.addressDetails.city].filter(Boolean).join(', ') || undefined
  }))
}

const getSuggestions = async (query: string): Promise<Suggestion[]> => {
  const cleanedQuery = normalizeAddressInput(query)
  const q = cleanedQuery.toLowerCase().trim()
  if (q.length < 2) return []

  const geocoded = await geocode(cleanedQuery)
  const stationMatches: Suggestion[] = (props.allStations || [])
    .filter(s => s.name.toLowerCase().includes(q))
    .slice(0, 4)
    .map(s => ({ type: 'station', name: s.name, lat: s.latitude, lon: s.longitude, stationId: s.id }))

  if (looksLikeAddress(cleanedQuery)) {
    return geocoded.slice(0, 6)
  }

  return [...stationMatches, ...geocoded.slice(0, Math.max(0, 6 - stationMatches.length))]
}

let originDebounceTimer: number | null = null
let destDebounceTimer: number | null = null
const debouncedOriginInput = () => {
  planOrigin.value = null
  if (originDebounceTimer) clearTimeout(originDebounceTimer)
  if (!planOriginQuery.value.trim()) { originSuggestions.value = []; return }
  originDebounceTimer = window.setTimeout(async () => {
    originSuggestions.value = await getSuggestions(planOriginQuery.value)
  }, 300)
}
const debouncedDestInput = () => {
  planDest.value = null
  if (destDebounceTimer) clearTimeout(destDebounceTimer)
  if (!planDestQuery.value.trim()) { destSuggestions.value = []; return }
  destDebounceTimer = window.setTimeout(async () => {
    destSuggestions.value = await getSuggestions(planDestQuery.value)
  }, 300)
}

const selectOrigin = (s: Suggestion) => {
  planOrigin.value = s; planOriginQuery.value = ''; originSuggestions.value = []; planError.value = null
  addRecentSearch({
    query: s.name,
    type: s.type === 'station' ? 'station' : 'address',
    result: { name: s.name, lat: s.lat, lon: s.lon, stationId: s.stationId }
  })
}
const selectDest = (s: Suggestion) => {
  planDest.value = s; planDestQuery.value = ''; destSuggestions.value = []; planError.value = null
  addRecentSearch({
    query: s.name,
    type: s.type === 'station' ? 'station' : 'address',
    result: { name: s.name, lat: s.lat, lon: s.lon, stationId: s.stationId }
  })
}
const clearOrigin  = () => { planOrigin.value = null; planOriginQuery.value = ''; originSuggestions.value = []; planError.value = null }
const clearDest    = () => { planDest.value = null;   planDestQuery.value = '';   destSuggestions.value = [];   planError.value = null }

// Inversează plecarea cu destinația (și textele căutate)
const swapEndpoints = () => {
  const origin = planOrigin.value
  const originQuery = planOriginQuery.value
  planOrigin.value = planDest.value
  planOriginQuery.value = planDestQuery.value
  planDest.value = origin
  planDestQuery.value = originQuery
  originSuggestions.value = []
  destSuggestions.value = []
}

// Varianta selectată din listă (evidențiată, cu pașii afișați)
const selectedResultIdx = ref<number | null>(null)

const resolveTextQueryToLocation = async (query: string): Promise<Suggestion | null> => {
  const q = normalizeAddressInput(query)
  if (!q) return null

  // Daca seamana cu adresa, geocodam direct in lat/lon si folosim acea locatie.
  if (looksLikeAddress(q)) {
    const geocoded = await geocode(q)
    const firstGeocoded = geocoded[0]
    if (firstGeocoded) {
      return firstGeocoded
    }
  }

  const exactStation = (props.allStations || []).find(station => station.name.toLowerCase() === q.toLowerCase())
  if (exactStation) {
    return {
      type: 'station',
      name: exactStation.name,
      lat: exactStation.latitude,
      lon: exactStation.longitude,
      stationId: exactStation.id
    }
  }

  const suggestions = await getSuggestions(q)
  return suggestions[0] || null
}

const ensurePlanLocationsResolved = async (): Promise<boolean> => {
  if (!planOrigin.value && planOriginQuery.value.trim()) {
    const originResolved = await resolveTextQueryToLocation(planOriginQuery.value)
    if (originResolved) {
      planOrigin.value = originResolved
      planOriginQuery.value = ''
      originSuggestions.value = []
    }
  }

  if (!planDest.value && planDestQuery.value.trim()) {
    const destResolved = await resolveTextQueryToLocation(planDestQuery.value)
    if (destResolved) {
      planDest.value = destResolved
      planDestQuery.value = ''
      destSuggestions.value = []
    }
  }

  return Boolean(planOrigin.value && planDest.value)
}

const parseTimeToMinutes = (time: string): number | null => {
  const [hh, mm] = time.split(':')
  if (hh === undefined || mm === undefined) return null
  const h = Number(hh)
  const m = Number(mm)
  if (!Number.isFinite(h) || !Number.isFinite(m)) return null
  return h * 60 + m
}

const minutesToStr = (m: number) => `${String(Math.floor(m/60)%24).padStart(2,'0')}:${String(m%60).padStart(2,'0')}`

const buildDepartureDateTime = (time: string) => {
  const [hoursRaw, minutesRaw] = time.split(':')
  const hours = Number(hoursRaw)
  const minutes = Number(minutesRaw)
  const [year, month, day] = planDate.value!.split('-').map(Number)
  const departure = new Date(year!, month! - 1, day!, hours, minutes, 0, 0)
  return departure.toISOString()
}

let currentSearchId = 0

const searchRoutes = async () => {
  if (isSearching.value) return

  const mySearchId = ++currentSearchId
  isSearching.value = true; searchDone.value = false; planResults.value = []; selectedResultIdx.value = null
  planError.value = null

  try {
    // Fără lista de stații nu există călătorii: spune asta, nu „0 rezultate”.
    if (!props.allStations.length) {
      planError.value = 'server'
      if (props.stationsStatus !== 'loading') emit('retryStations')
      return
    }
    if (!(await ensurePlanLocationsResolved())) {
      planError.value = 'address'
      return
    }

    const origin = planOrigin.value!, dest = planDest.value!
    const now = new Date()
    const nowMin = now.getHours() * 60 + now.getMinutes()
    const effectiveTime = planMode.value === 'leaveNow'
      ? `${String(now.getHours()).padStart(2, '0')}:${String(now.getMinutes()).padStart(2, '0')}`
      : planTime.value
    const baseMin = parseTimeToMinutes(effectiveTime) ?? nowMin
    const targetArrivalMin = planMode.value === 'arriveBy'
      ? (parseTimeToMinutes(planTime.value) ?? nowMin)
      : null
    const primaryMaxWalkMinutes = 25
    const fallbackMaxWalkMinutes = 45

    const originLat = origin.type === 'station'
      ? (props.allStations!.find(s => s.id === origin.stationId)?.latitude ?? origin.lat)
      : origin.lat
    const originLon = origin.type === 'station'
      ? (props.allStations!.find(s => s.id === origin.stationId)?.longitude ?? origin.lon)
      : origin.lon

    // Căutare extinsă: adresele folosesc până la 20 stații apropiate,
    // apoi extindere progresivă (6 -> 12 -> 20) până găsim variante viabile.
    const boardingRaw: Station[] = origin.type === 'station'
      ? [props.allStations!.find(s => s.id === origin.stationId)!].filter(Boolean)
      : nearestStations(originLat, originLon, 20)
    const alightingRaw: Station[] = dest.type === 'station'
      ? [props.allStations!.find(s => s.id === dest.stationId)!].filter(Boolean)
      : nearestStations(dest.lat, dest.lon, 20)

    const boardingCandidatesPrimary = origin.type === 'station'
      ? boardingRaw
      : boardingRaw.filter(station => walkMin(originLat, originLon, station.latitude, station.longitude) <= primaryMaxWalkMinutes)
    const alightingCandidatesPrimary = dest.type === 'station'
      ? alightingRaw
      : alightingRaw.filter(station => walkMin(dest.lat, dest.lon, station.latitude, station.longitude) <= primaryMaxWalkMinutes)

    const finalBoardingCandidates = origin.type === 'station'
      ? boardingRaw
      : (boardingCandidatesPrimary.length > 0
          ? boardingCandidatesPrimary
          : boardingRaw.filter(station => walkMin(originLat, originLon, station.latitude, station.longitude) <= fallbackMaxWalkMinutes))

    const finalAlightingCandidates = dest.type === 'station'
      ? alightingRaw
      : (alightingCandidatesPrimary.length > 0
          ? alightingCandidatesPrimary
          : alightingRaw.filter(station => walkMin(dest.lat, dest.lon, station.latitude, station.longitude) <= fallbackMaxWalkMinutes))

    if (!finalBoardingCandidates.length || !finalAlightingCandidates.length) { searchDone.value = true; return }

    // Map: cheie_ruta → cel mai bun rezultat (walking minim)
    const bestByRoute = new Map<string, PlanResult>()
    const attemptedPairs = new Set<string>()
    let serverReached = false
    let serverFailed = false
    const expansionStages = origin.type === 'station' || dest.type === 'station' ? [6, 12] : [6, 12, 20]

    for (const stageSize of expansionStages) {
      const stageBoarding = origin.type === 'station'
        ? finalBoardingCandidates
        : finalBoardingCandidates.slice(0, Math.min(stageSize, finalBoardingCandidates.length))
      const stageAlighting = dest.type === 'station'
        ? finalAlightingCandidates
        : finalAlightingCandidates.slice(0, Math.min(stageSize, finalAlightingCandidates.length))

      await Promise.all(stageBoarding.flatMap(boarding =>
        stageAlighting.map(async alighting => {
          if (boarding.id === alighting.id) return
          const pairKey = `${boarding.id}-${alighting.id}`
          if (attemptedPairs.has(pairKey)) return
          attemptedPairs.add(pairKey)

          try {
            // Pregătește opțiunile pentru backend în funcție de modul de căutare.
            // Pentru arriveBy, scade timpul de mers de la destinație (walkEnd) per pereche,
            // astfel încât ora de sosire afișată (incl. walking final) să fie <= target.
            let apiOptions: { mode: 'departAt' | 'arriveBy'; dateTime: string } | undefined
            const today = new Date().toISOString().split('T')[0]
            if (planMode.value === 'leaveNow' && planDate.value !== today) {
              // Utilizatorul a selectat o altă zi dar modul „Pleacă acum" — trimite data selectată cu ora curentă
              apiOptions = { mode: 'departAt', dateTime: buildDepartureDateTime(effectiveTime) }
            } else if (planMode.value === 'departAt') {
              apiOptions = { mode: 'departAt', dateTime: buildDepartureDateTime(planTime.value) }
            } else if (planMode.value === 'arriveBy' && targetArrivalMin !== null) {
              const walkEndMin = dest.type === 'address'
                ? walkMin(alighting.latitude, alighting.longitude, dest.lat, dest.lon)
                : 0
              const adjustedArrivalMin = targetArrivalMin - walkEndMin
              apiOptions = { mode: 'arriveBy', dateTime: buildDepartureDateTime(minutesToStr(Math.max(0, adjustedArrivalMin))) }
            }
            const routes = expectList(await withTimeout(
              apiService.calculateRouteAlternatives(boarding.id, alighting.id, apiOptions)))
            serverReached = true

            for (const route of routes) {
              const busSegments = (route.segments as any[]).filter(s => s.type === 'bus')
              if (!busSegments.length) continue

              const firstBus = busSegments[0]
              const lastBus = busSegments[busSegments.length - 1]
              const firstBusStart = firstBus.startStation as Station | undefined
              const lastBusEnd = lastBus.endStation as Station | undefined

              const effectiveBoarding = origin.type === 'address'
                ? (firstBusStart ?? boarding)
                : (firstBusStart ?? boarding)
              const effectiveAlighting = dest.type === 'address'
                ? (lastBusEnd ?? alighting)
                : (lastBusEnd ?? alighting)

              const stationWalkStart = origin.type === 'station' && effectiveBoarding.id !== boarding.id
                ? walkMin(originLat, originLon, effectiveBoarding.latitude, effectiveBoarding.longitude)
                : 0
              const stationWalkEnd = dest.type === 'station' && effectiveAlighting.id !== alighting.id
                ? walkMin(effectiveAlighting.latitude, effectiveAlighting.longitude, dest.lat, dest.lon)
                : 0

              const walkStart = origin.type === 'address'
                ? walkMin(originLat, originLon, effectiveBoarding.latitude, effectiveBoarding.longitude)
                : stationWalkStart
              const walkEnd = dest.type === 'address'
                ? walkMin(effectiveAlighting.latitude, effectiveAlighting.longitude, dest.lat, dest.lon)
                : stationWalkEnd

              const isDirect = busSegments.length === 1
              const normalizedBusSegments = busSegments.map((segment: any) => ({
                routeId: segment.routeId ?? 0,
                routeNumber: segment.routeNumber ?? '',
                routeName: segment.routeName ?? '',
                color: segment.color ?? '#3b82f6',
                startStationName: segment.startStation?.name ?? '',
                endStationName: segment.endStation?.name ?? '',
                stationCount: segment.stationCount ?? 0
              }))

              let depMin: number
              let arrMin: number
              if (planMode.value === 'arriveBy' && targetArrivalMin !== null) {
                arrMin = targetArrivalMin
                depMin = arrMin - walkEnd - route.totalDuration - walkStart
              } else {
                depMin = baseMin + walkStart
                arrMin = depMin + route.totalDuration + walkEnd
              }
              const totalWalk = walkStart + walkEnd
              const minutesUntil = Math.max(0, depMin - nowMin)

              const transferKey = isDirect
                ? ''
                : normalizedBusSegments
                    .slice(0, -1)
                    .map(segment => segment.endStationName || String(segment.routeId))
                    .join('>')
              const chainKey = normalizedBusSegments
                .map(segment => segment.routeNumber || String(segment.routeId))
                .join('>')
              const key = isDirect
                ? `D-${chainKey}`
                : `T-${chainKey}-${transferKey}`

              const result: PlanResult = {
                type: isDirect ? 'direct' : 'transfer',
                route1Id: firstBus.routeId ?? 0,
                route1Number: firstBus.routeNumber ?? '',
                route1Name: firstBus.routeName ?? '',
                route1Color: firstBus.color ?? '#3b82f6',
                stationsBetween: busSegments.reduce((sum: number, s: any) => sum + (s.stationCount ?? 0), 0),
                boardingStation: effectiveBoarding,
                alightingStation: effectiveAlighting,
                originLat: origin.lat,
                originLon: origin.lon,
                originName: origin.name,
                destLat: dest.lat,
                destLon: dest.lon,
                destName: dest.name,
                walkToStartMinutes: walkStart > 0 ? walkStart : undefined,
                walkToEndMinutes: walkEnd > 0 ? walkEnd : undefined,
                departureTime: minutesToStr(depMin),
                arrivalTime: minutesToStr(arrMin),
                minutesUntil,
                busSegments: normalizedBusSegments
              }

              if (!isDirect && busSegments.length >= 2) {
                const secondBus = busSegments[1]
                result.route2Id = secondBus.routeId ?? 0
                result.route2Number = secondBus.routeNumber ?? ''
                result.route2Name = secondBus.routeName ?? ''
                result.route2Color = secondBus.color ?? '#10b981'
                result.route1StationsCount = firstBus.stationCount ?? 0
                result.route2StationsCount = secondBus.stationCount ?? 0
                result.transferStation = firstBus.endStation
              }

              const existing = bestByRoute.get(key)
              if (!existing) {
                bestByRoute.set(key, result)
              } else {
                const existingWalk = (existing.walkToStartMinutes ?? 0) + (existing.walkToEndMinutes ?? 0)
                if (totalWalk < existingWalk) bestByRoute.set(key, result)
              }
            }
          } catch (err: any) {
            if (isServerFailure(err)) serverFailed = true
            else serverReached = true
            const status = err?.response?.status
            if (status && status !== 400 && status !== 404) {
              console.warn(`Route search error (${status}) for pair ${boarding.id} → ${alighting.id}:`, err?.response?.data?.message || err.message)
            }
          }
        })
      ))

      // Niciun răspuns de la server: nu mai lansa sutele de perechi rămase.
      if (serverFailed && !serverReached) break
      if (bestByRoute.size >= 6) break
    }

    const results = [...bestByRoute.values()]

    // Sortare: direct primul, apoi walking minim, apoi plecare mai rapidă
    results.sort((a, b) => {
      if (a.type !== b.type) return a.type === 'direct' ? -1 : 1
      const walkA = (a.walkToStartMinutes ?? 0) + (a.walkToEndMinutes ?? 0)
      const walkB = (b.walkToStartMinutes ?? 0) + (b.walkToEndMinutes ?? 0)
      if (walkA !== walkB) return walkA - walkB
      if (a.minutesUntil !== b.minutesUntil) return a.minutesUntil - b.minutesUntil
      return a.arrivalTime.localeCompare(b.arrivalTime)
    })
    if (currentSearchId !== mySearchId) return // superseded by a newer search
    planResults.value = results.slice(0, 8)
    if (!results.length && serverFailed) {
      planError.value = 'server'
      return
    }
    searchDone.value = true
    await revealResults()
  } catch (err) {
    console.error('Route search failed:', err)
    planError.value = 'server'
  } finally {
    isSearching.value = false
  }
}

const selectPlanResult = (result: PlanResult, index: number) => {
  selectedResultIdx.value = index
  incrementTrips()
  emit('planSelected', result)
}

// Pe ecrane mici rezultatele apar sub formular: derulează până la ele.
const contentEl = ref<HTMLElement | null>(null)
const resultsEl = ref<HTMLElement | null>(null)
const revealResults = async () => {
  await nextTick()
  if (!contentEl.value || !resultsEl.value) return
  contentEl.value.scrollTo?.({ top: resultsEl.value.offsetTop - 12, behavior: 'smooth' })
}

// ===================== LIFECYCLE =====================
onMounted(loadRoutes)
onUnmounted(stopCountdown)

const openPlanTab = () => { activeTab.value = 'plan' }

const setPlanOrigin = (location: { lat: number; lon: number; name: string }) => {
  activeTab.value = 'plan'
  planOrigin.value = { type: 'address', name: location.name, lat: location.lat, lon: location.lon }
  planOriginQuery.value = ''
  originSuggestions.value = []
}

const setPlanDestination = (location: { lat: number; lon: number; name: string }) => {
  activeTab.value = 'plan'
  planDest.value = { type: 'address', name: location.name, lat: location.lat, lon: location.lon }
  planDestQuery.value = ''
  destSuggestions.value = []
}

defineExpose({ openPlanTab, setPlanOrigin, setPlanDestination })
</script>

<style scoped>
/* ===== SIDEBAR SHELL ===== */
.sidebar {
  display: flex;
  flex-direction: column;
  height: 100%;
  background: var(--bg-secondary);
  border-right: 1px solid var(--border-primary);
  overflow: hidden;
  font-family: var(--font-sans);
  color: var(--text-primary);
  position: relative;
}

/* ===== HEADER ===== */
.sidebar-header {
  display: flex;
  align-items: center;
  gap: 10px;
  min-height: 76px;
  /* loc pentru butonul de ascundere a panoului (fix, stânga sus) */
  padding: 16px 16px 12px 72px;
  background: var(--bg-primary);
  flex-shrink: 0;
}

.brand-mark {
  width: 36px;
  height: 36px;
  flex-shrink: 0;
  border-radius: var(--radius-md);
  background: var(--accent-primary);
  color: var(--text-on-accent);
  display: flex;
  align-items: center;
  justify-content: center;
}

.brand-text {
  display: flex;
  flex-direction: column;
  min-width: 0;
  margin-right: auto;
}

.brand-name {
  font-family: var(--font-display);
  font-weight: var(--fw-heavy);
  font-size: 20px;
  line-height: 1.1;
  letter-spacing: -0.02em;
}

.brand-sub {
  font-size: 12px;
  font-weight: var(--fw-semibold);
  line-height: 1.3;
  color: var(--text-secondary);
}

.close-panel {
  display: none;
}

/* ===== TABS ===== */
.tab-bar {
  display: flex;
  gap: 4px;
  padding: 0 12px 12px;
  background: var(--bg-primary);
  border-bottom: 1px solid var(--border-primary);
  flex-shrink: 0;
}

.tab-btn {
  flex: 1 1 auto;
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 6px;
  min-height: 44px;
  padding: 0 8px;
  border: 1px solid transparent;
  border-radius: var(--radius-md);
  background: none;
  color: var(--text-secondary);
  font: inherit;
  font-size: 14px;
  font-weight: var(--fw-bold);
  white-space: nowrap;
  cursor: pointer;
  transition: var(--transition-colors);
}

.tab-btn:hover {
  background: var(--bg-tertiary);
  color: var(--text-primary);
}

.tab-btn.active {
  background: var(--accent-primary-soft);
  border-color: var(--accent-primary);
  color: var(--accent-primary);
}

.tab-btn:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

/* ===== CONTENT ===== */
.tab-content {
  position: relative;
  flex: 1;
  min-height: 0;
  overflow-y: auto;
  overscroll-behavior: contain;
  padding: 16px 12px calc(24px + var(--safe-bottom));
  display: flex;
  flex-direction: column;
  gap: 16px;
}

.tab-content > * {
  flex-shrink: 0;
}

.section-title {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  font-size: 12px;
  font-weight: var(--fw-bold);
  letter-spacing: 0.06em;
  text-transform: uppercase;
  color: var(--text-secondary);
}

.section-title .count {
  font-variant-numeric: tabular-nums;
}

.section-hint {
  margin: 0;
  font-size: 14px;
  color: var(--text-secondary);
}

/* ===== FIELDS ===== */
.field {
  position: relative;
  display: flex;
  align-items: center;
  gap: 8px;
  min-height: 56px;
  padding: 6px 6px 6px 14px;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-md);
  background: var(--bg-primary);
  transition: var(--transition-colors);
  cursor: text;
}

.field:focus-within {
  border-color: var(--border-focus);
  box-shadow: var(--ring-focus);
}

.field--search {
  min-height: 52px;
  border-radius: var(--radius-lg);
  box-shadow: var(--shadow-xs);
}

.field--filled {
  cursor: default;
  background: var(--accent-primary-soft);
  border-color: transparent;
}

.field--compact {
  flex: 1;
  min-width: 0;
  min-height: 52px;
  padding: 6px 6px 6px 10px;
}

.field-icon {
  color: var(--text-secondary);
  flex-shrink: 0;
}

.field-text {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 1px;
}

.field-label {
  font-size: 12px;
  font-weight: var(--fw-semibold);
  color: var(--text-secondary);
}

.field-value {
  font-size: 15px;
  font-weight: var(--fw-bold);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.field-input {
  width: 100%;
  min-width: 0;
  padding: 0;
  border: none;
  background: transparent;
  font: inherit;
  font-size: 16px; /* sub 16px iOS mărește pagina la focus */
  font-weight: var(--fw-semibold);
  color: var(--text-primary);
  outline: none;
  text-overflow: ellipsis;
}

.field-input::placeholder {
  color: var(--text-tertiary);
  font-weight: var(--fw-normal);
}

:global(.dark .sidebar input[type='date']),
:global(.dark .sidebar input[type='time']) {
  color-scheme: dark;
}

.icon-btn {
  width: 44px;
  height: 44px;
  flex-shrink: 0;
  border: none;
  border-radius: var(--radius-md);
  background: transparent;
  color: var(--text-secondary);
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
}

.icon-btn:hover {
  background: var(--bg-tertiary);
  color: var(--text-primary);
}

.icon-btn:focus-visible,
.swap-btn:focus-visible,
.segmented button:focus-visible,
.btn-search-routes:focus-visible,
.map-btn:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

/* ===== AUTOCOMPLETE ===== */
.autocomplete {
  margin-top: 6px;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-md);
  background: var(--bg-elevated);
  box-shadow: var(--shadow-lg);
  overflow: hidden;
}

.autocomplete-item {
  display: flex;
  align-items: center;
  gap: 10px;
  width: 100%;
  min-height: 48px;
  padding: 8px 12px;
  border: none;
  border-bottom: 1px solid var(--border-subtle);
  background: none;
  font: inherit;
  text-align: left;
  color: var(--text-primary);
  cursor: pointer;
}

.autocomplete-item:last-child {
  border-bottom: none;
}

.autocomplete-item:hover,
.autocomplete-item:focus-visible {
  background: var(--accent-primary-soft);
  outline: none;
}

.ac-icon {
  color: var(--text-secondary);
  flex-shrink: 0;
}

.ac-text {
  display: flex;
  flex-direction: column;
  min-width: 0;
}

.ac-name {
  font-size: 14px;
  font-weight: var(--fw-semibold);
}

.ac-sub {
  font-size: 12px;
  color: var(--text-secondary);
}

/* ===== PLAN FORM ===== */
.plan-form {
  display: flex;
  flex-direction: column;
  gap: 12px;
  padding: 14px;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-lg);
  background: var(--bg-primary);
  box-shadow: var(--shadow-sm);
}

.plan-title {
  margin: 0;
  font-size: 24px;
  font-weight: var(--fw-heavy);
  line-height: 1.2;
  letter-spacing: -0.02em;
}

.endpoints {
  display: flex;
  gap: 8px;
  align-items: stretch;
}

.endpoints-rail {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 4px;
  padding: 23px 0;
}

.rail-start {
  width: 12px;
  height: 12px;
  border-radius: 50%;
  border: 3px solid var(--accent-primary);
}

.rail-line {
  flex: 1;
  width: 2px;
  background: repeating-linear-gradient(var(--border-secondary) 0 4px, transparent 4px 8px);
}

.rail-end {
  width: 12px;
  height: 12px;
  border-radius: 3px;
  background: var(--text-primary);
}

.endpoints-fields {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.swap-btn {
  align-self: center;
  width: 44px;
  height: 44px;
  flex-shrink: 0;
  border: 1px solid var(--border-primary);
  border-radius: 50%;
  background: var(--bg-primary);
  color: var(--text-primary);
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
}

.swap-btn:hover {
  background: var(--bg-tertiary);
}

.segmented {
  display: flex;
  gap: 4px;
  padding: 4px;
  border-radius: var(--radius-md);
  background: var(--bg-tertiary);
}

.segmented button {
  flex: 1;
  min-width: 0;
  min-height: 44px;
  padding: 0 4px;
  border: none;
  border-radius: 7px;
  background: transparent;
  color: var(--text-secondary);
  font: inherit;
  font-size: 13px;
  font-weight: var(--fw-bold);
  line-height: 1.2;
  cursor: pointer;
}

.segmented button.active {
  background: var(--bg-primary);
  color: var(--text-primary);
  box-shadow: var(--shadow-sm);
}

.datetime-row {
  display: flex;
  gap: 8px;
}

.btn-search-routes {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 8px;
  min-height: 52px;
  border: none;
  border-radius: var(--radius-md);
  background: var(--accent-primary);
  color: var(--text-on-accent);
  font: inherit;
  font-size: 16px;
  font-weight: var(--fw-bold);
  cursor: pointer;
  transition: var(--transition-colors);
}

.btn-search-routes:hover:not(:disabled) {
  background: var(--accent-primary-hover);
}

.btn-search-routes:disabled {
  background: var(--bg-tertiary);
  color: var(--text-secondary);
  cursor: not-allowed;
}

.spinner-small {
  width: 16px;
  height: 16px;
  border-radius: 50%;
  border: 2px solid var(--border-secondary);
  border-top-color: var(--text-primary);
  animation: spin 0.8s linear infinite;
}

@keyframes spin {
  to { transform: rotate(360deg); }
}

/* ===== RESULTS ===== */
.plan-results {
  display: flex;
  flex-direction: column;
  gap: 10px;
}

.results-header {
  display: flex;
  flex-direction: column;
  gap: 2px;
  padding: 0 2px;
}

.results-sub {
  font-size: 13px;
  color: var(--text-secondary);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

/* ===== LISTS (trasee, plecări) ===== */
.card-list {
  list-style: none;
  margin: 0;
  padding: 0;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-lg);
  background: var(--bg-primary);
  box-shadow: var(--shadow-xs);
  overflow: hidden;
}

.card-list > li + li {
  border-top: 1px solid var(--border-subtle);
}

/* ===== ROUTES TAB ===== */
.route-row.active {
  box-shadow: inset 4px 0 0 var(--line-color);
}

.route-item {
  display: flex;
  align-items: center;
  gap: 12px;
  width: 100%;
  min-height: 56px;
  padding: 10px 12px;
  border: none;
  background: none;
  font: inherit;
  text-align: left;
  color: var(--text-primary);
  cursor: pointer;
}

.route-item:hover {
  background: var(--bg-secondary);
}

.route-item:focus-visible {
  outline: none;
  box-shadow: inset var(--ring-focus);
}

.route-item .line-pill {
  min-width: 46px;
  font-size: 16px;
}

.route-name {
  flex: 1;
  min-width: 0;
  font-size: 14px;
  font-weight: var(--fw-semibold);
  line-height: 1.35;
}

.route-chevron {
  flex-shrink: 0;
  color: var(--text-tertiary);
  transition: transform 0.2s ease;
}

.route-row.active .route-chevron {
  transform: rotate(180deg);
  color: var(--text-primary);
}

.stations-section {
  display: flex;
  flex-direction: column;
  gap: 8px;
  padding: 4px 16px 14px;
}

.stations-list {
  list-style: none;
  margin: 0;
  padding: 0;
}

.station-row {
  position: relative;
  display: flex;
  align-items: center;
  gap: 12px;
  min-height: 36px;
  font-size: 14px;
}

.station-row::before {
  content: '';
  position: absolute;
  left: 4px;
  top: 0;
  bottom: 0;
  width: 4px;
  background: var(--line-color);
}

.station-row:first-child::before { top: 50%; }
.station-row:last-child::before { bottom: 50%; }

.station-row:first-child,
.station-row:last-child {
  font-weight: var(--fw-bold);
}

.station-dot {
  position: relative;
  width: 12px;
  height: 12px;
  flex-shrink: 0;
  box-sizing: border-box;
  border-radius: 50%;
  border: 3px solid var(--line-color);
  background: var(--bg-primary);
}

/* Pe telefon panoul acoperă harta: buton ca s-o dezvăluie */
.map-btn {
  display: none;
  align-items: center;
  justify-content: center;
  gap: 8px;
  min-height: 44px;
  border: none;
  border-radius: var(--radius-md);
  background: var(--accent-primary-soft);
  color: var(--accent-primary);
  font: inherit;
  font-size: 14px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

/* ===== SCHEDULE TAB ===== */
.schedule-panel {
  display: flex;
  flex-direction: column;
  gap: 12px;
}

.board-header {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 14px 10px 14px 16px;
  border-radius: var(--radius-lg);
  background: #16181d;
  color: #fff;
}

:global(.dark .sidebar .board-header) {
  background: var(--bg-tertiary);
}

.board-heading {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.board-eyebrow {
  font-size: 12px;
  font-weight: var(--fw-bold);
  letter-spacing: 0.06em;
  text-transform: uppercase;
  color: #b9bcc4;
}

.board-title {
  margin: 0;
  font-size: 24px;
  font-weight: var(--fw-heavy);
  line-height: 1.15;
  letter-spacing: -0.02em;
  overflow-wrap: anywhere;
}

.board-map,
.board-map:hover {
  color: #fff;
}

.board-map:hover {
  background: rgba(255, 255, 255, 0.12);
}

.departure {
  display: flex;
  align-items: center;
  gap: 12px;
  min-height: 64px;
  padding: 10px 12px;
}

.departure.next {
  background: var(--accent-primary-soft);
}

.departure-info {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
}

.departure-dest {
  font-weight: var(--fw-bold);
  font-size: 15px;
  line-height: 1.3;
}

.departure-sub {
  font-size: 12px;
  color: var(--text-secondary);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.departure-when {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  flex-shrink: 0;
}

.departure-time {
  font-family: var(--font-display);
  font-size: 20px;
  font-weight: var(--fw-heavy);
  line-height: 1.2;
  font-variant-numeric: tabular-nums;
}

.departure-time.urgent {
  color: var(--live-ink);
}

.departure-clock {
  font-size: 12px;
  color: var(--text-secondary);
  font-variant-numeric: tabular-nums;
}

.sr-only {
  position: absolute;
  width: 1px;
  height: 1px;
  overflow: hidden;
  clip: rect(0 0 0 0);
  white-space: nowrap;
}

/* ===== PHONE ===== */
@media (max-width: 767px) {
  /* Butonul de pe hartă e sub panou: închidem din antet */
  .sidebar-header {
    min-height: 64px;
    padding: 12px 8px 10px 12px;
  }

  .close-panel,
  .map-btn {
    display: flex;
  }
}

/* Telefoane foarte înguste: doar textul în file */
@media (max-width: 340px) {
  .tab-btn :deep(svg) {
    display: none;
  }
}
</style>
