<template>
  <aside class="sidebar" :aria-label="t('planning')">

    <!-- Header: marca pe ecrane mari; pe telefon, ecran întreg cu buton înapoi și titlu -->
    <header class="sidebar-header">
      <button type="button" class="icon-btn close-panel" :aria-label="t('planClosePanel')" @click="emit('close')">
        <ArrowLeft :size="22" aria-hidden="true" />
      </button>
      <span class="brand-mark" aria-hidden="true"><BusFront :size="20" /></span>
      <span class="brand-text">
        <span class="brand-name">Tursib</span>
        <span class="brand-sub">Sibiu</span>
      </span>
      <h1 class="screen-title">{{ screenTitle }}</h1>
      <span v-if="liveBusesStore.buses.length" class="live-badge" :title="liveSourceLabel">{{ t('live') }}</span>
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

          <label v-if="routes.length > ROUTE_FILTER_FROM" class="field field--search">
            <Search :size="18" class="field-icon" aria-hidden="true" />
            <span class="sr-only">{{ t('uxRouteFilter') }}</span>
            <input v-model="routeQuery" :placeholder="t('uxRouteFilter')" class="field-input" autocomplete="off" />
            <button v-if="routeQuery" type="button" class="icon-btn" :aria-label="t('close')" @click="routeQuery = ''">
              <X :size="18" aria-hidden="true" />
            </button>
          </label>

          <PanelState v-if="visibleRoutes.length === 0" :icon="SearchX" :title="t('uxNoRouteMatch')" />

          <ul class="card-list">
            <li
              v-for="(route, index) in visibleRoutes"
              :key="route.id"
              class="route-row ux-rise"
              :class="{ active: selectedRouteId === route.id }"
              :style="{ '--line-color': route.color || '#5f6672', '--ux-i': index }"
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
                    <li v-for="(station, i) in currentStations" :key="station.id" class="station-row ux-rise" :style="{ '--ux-i': i }">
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

        <DepartureBoard
          v-if="selectedScheduleStation"
          :station-name="selectedScheduleStation.name"
          :departures="scheduleETAs"
          :loading="loadingSchedule"
          :error="scheduleError"
          :updated-at="scheduleUpdatedAt"
          :refreshing="refreshingSchedule"
          :refresh-failed="refreshFailed"
          @retry="loadSchedule(selectedScheduleStation)"
          @refresh="refreshSchedule(selectedScheduleStation)"
          @show-map="showStationOnMap(selectedScheduleStation)"
        />

        <PanelState
          v-else-if="scheduleQuery && filteredScheduleStations.length === 0 && stationsStatus === 'ready'"
          :icon="SearchX"
          :title="t('planNoStationMatch')"
        />

        <template v-else-if="!scheduleQuery">
          <RecentStops :stops="pickableStops" @pick="pickRecentStop" @clear="clearRecentStops" />
          <PanelState :icon="Clock" :title="t('realtimeSchedule')" :text="t('searchStationScheduleHint')" />
        </template>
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

            <div class="endpoints-fields" :class="swapClass">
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
                    <input v-model="planOriginQuery" @input="debouncedOriginInput" @focus="focusedEnd = 'origin'"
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
                    <input v-model="planDestQuery" @input="debouncedDestInput" @focus="focusedEnd = 'dest'"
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
              <ArrowUpDown :size="18" class="swap-icon" :style="{ rotate: `${swapTurns * 180}deg` }" aria-hidden="true" />
            </button>
          </div>

          <PlanShortcuts
            v-if="shortcutTarget"
            :shortcuts="shortcuts"
            :target="shortcutTarget"
            :show-location="!planOrigin"
            :locating="locating"
            :problem="locationProblem"
            @pick="pickShortcut"
            @locate="locate"
          />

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
                <input v-model="planDate" type="date" class="field-input" @input="planDatePicked = true" />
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

          <section v-else-if="planResults.length > 0" class="plan-results" :aria-label="t('tripResults')">
            <div class="results-header">
              <h2 class="section-title">{{ variantsLabel }}</h2>
              <span class="results-source">{{ resultsSource }}</span>
            </div>
            <p v-if="planResults.some(r => r.estimated)" class="estimate-note">{{ t('tripEstimatedNote') }}</p>

            <PlanResultCard
              v-for="(result, idx) in planResults"
              :key="idx"
              class="ux-rise"
              :style="{ '--ux-i': idx }"
              :result="result"
              :selected="selectedResultIdx === idx"
              :expanded="(selectedResultIdx ?? 0) === idx"
              :fastest="idx === fastestIdx"
              :now="wallNow"
              :can-save="canSaveDestination"
              :saved="isFavorite(result.destLat, result.destLon)"
              @select="selectPlanResult(result, idx)"
              @show-map="showPlanOnMap(result, idx)"
              @save="saveDestination(result)"
            />
            <p v-if="saveFailed" class="estimate-note" role="alert">{{ t('tripSaveFailed') }}</p>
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

          <!-- Doar pe jos: traseu pietonal real (Valhalla), nu linie dreaptă -->
          <article v-if="walkOnly && !isSearching" class="walk-card ux-rise">
            <Footprints :size="22" aria-hidden="true" />
            <span class="walk-card__title">{{ t('walkOnFoot') }}</span>
            <span class="walk-card__distance">{{ (walkOnly.distanceM / 1000).toFixed(1) }} km</span>
            <span class="walk-card__time">{{ Math.max(1, Math.round(walkOnly.durationS / 60)) }} min</span>
          </article>
        </div>
      </template>
    </div>

  </aside>
</template>

<script setup lang="ts">
import { computed, nextTick, ref, shallowRef, watch, onMounted } from 'vue'
import apiService, { type Route, type Station, type StationScheduleEntry } from '@/services/apiService'
import { useLanguage } from '@/composables/useLanguage'
import { useLiveBusesStore } from '@/stores/liveBuses'
import { useStatistics } from '@/composables/useStatistics'
import { useRecentSearches } from '@/composables/useRecentSearches'
import { searchAddresses } from '@/services/geocodingService'
import PanelSkeleton from '@/components/sidebar/PanelSkeleton.vue'
import PanelState from '@/components/sidebar/PanelState.vue'
import PlanResultCard from '@/components/sidebar/PlanResultCard.vue'
import DepartureBoard, { type Departure } from '@/components/sidebar/DepartureBoard.vue'
import PlanShortcuts from '@/components/sidebar/PlanShortcuts.vue'
import RecentStops from '@/components/station/RecentStops.vue'
import { useHomeLocation } from '@/composables/useHomeLocation'
import { useNow } from '@/composables/useNow'
import { useRecentStops, type RecentStop } from '@/composables/useRecentStops'
import { tripRequest, type TripPlace } from '@/composables/tripRequest'
import { planShortcuts, type Shortcut } from '@/utils/planShortcuts'
import { normalizeSearch } from '@/utils/searchText'
import { upcomingDepartures } from '@/utils/stationBoard'
import { bucharestClock } from '@/utils/timetablePositions'
import '@/assets/motion.css'
import { selectedTrip } from '@/components/sidebar/selectedTrip'
import { useFavorites } from '@/composables/useFavorites'
import { fetchWalkingRoute, type WalkingRoute } from '@/services/valhallaService'
import {
  buildItinerary, countForm, formatClock as formatWallClock, minutesBetween, pickResults,
  toRequestDateTime, toWallClock, wallClockFrom, type TripLeg
} from '@/utils/tripPlan'
import { expectList, isServerFailure, withTimeout } from '@/components/sidebar/requests'
import {
  ArrowLeft, ArrowUpDown, Bus, BusFront, ChevronDown, Clock, Compass, Footprints,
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

const { t, currentLanguage } = useLanguage()

// Sursa pozițiilor live (tooltip pe badge-ul LIVE): pipeline-ul MQTT → Kafka → SignalR sau Firebase
const liveBusesStore = useLiveBusesStore()
const liveSourceLabel = computed(() =>
  liveBusesStore.source === 'signalr' ? t('liveSourceSignalr')
    : liveBusesStore.source === 'firebase' ? t('liveSourceFirebase')
      : t('live'))
const { recordRouteUsage, incrementTrips } = useStatistics()
const { addRecentSearch, latestSearches } = useRecentSearches()
const { recentStops, remember: rememberStop, clear: clearRecentStops } = useRecentStops()

// Un singur ceas pentru numărătorile inverse, rotunjit ca lista să nu se redeseneze în fiecare secundă
const CLOCK_STEP_MS = 5000
const { now: clockNow, tick: tickClock } = useNow(1000)
const coarseNow = computed(() => Math.floor(clockNow.value / CLOCK_STEP_MS) * CLOCK_STEP_MS)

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
  { id: 'plan' as TabId, icon: RouteIcon, label: t('tripTabPlan') },
  { id: 'schedule' as TabId, icon: Clock, label: t('tripTabDepartures') },
  { id: 'routes' as TabId, icon: MapIcon, label: t('routes') },
])
const screenTitle = computed(() =>
  activeTab.value === 'plan' ? t('tripScreenTitle')
    : activeTab.value === 'schedule' ? t('tripTabDepartures')
      : t('routes'))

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

// Filtrul de linii apare doar când lista e lungă; linia aleasă rămâne mereu vizibilă
const ROUTE_FILTER_FROM = 6
const routeQuery = ref('')
const visibleRoutes = computed(() => {
  const needle = normalizeSearch(routeQuery.value)
  if (!needle) return routes.value
  return routes.value.filter(route =>
    route.id === selectedRouteId.value || normalizeSearch(`${route.routeNumber} ${route.name}`).includes(needle))
})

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
const scheduleQuery = ref('')
const selectedScheduleStation = ref<Station | null>(null)
const filteredScheduleStations = ref<Station[]>([])
const scheduleEntries = shallowRef<StationScheduleEntry[]>([])
const loadingSchedule = ref(false)
const scheduleError = ref(false)
const scheduleUpdatedAt = ref<number | null>(null)
const refreshingSchedule = ref(false)
const refreshFailed = ref(false)
let scheduleRequest = 0

const directionLabel = (directionId: number) => (directionId === 0 ? t('planOutbound') : t('planReturn'))

// Recalculate din orarul primit: trec plecările plecate, intră cele care ajung în fereastra de o oră
const scheduleETAs = computed<Departure[]>(() => {
  const now = coarseNow.value
  return upcomingDepartures(scheduleEntries.value, new Date(Math.floor(now / 60_000) * 60_000), directionLabel, Infinity)
    .filter(departure => departure.arrivalTime > now)
    .map(departure => ({ ...departure, countdown: Math.floor((departure.arrivalTime - now) / 1000) }))
})

// Orarul primit e al unei zile: când se schimbă data, tabela deschisă îl cere pe cel nou
watch(() => bucharestClock(coarseNow.value).date, () => {
  if (selectedScheduleStation.value) void refreshSchedule(selectedScheduleStation.value)
})

/** Anulează răspunsul în zbor și golește tabela. */
const resetSchedule = () => {
  scheduleRequest++
  scheduleEntries.value = []
  scheduleUpdatedAt.value = null
  loadingSchedule.value = false
  refreshingSchedule.value = false
  refreshFailed.value = false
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
  rememberStop(station)
  await loadSchedule(station)
}

// Doar stațiile pe care le putem deschide cu lista curentă
const pickableStops = computed(() =>
  recentStops.value.filter(stop => props.allStations.some(s => s.id === stop.id)))

const pickRecentStop = (stop: RecentStop) => {
  const station = props.allStations.find(s => s.id === stop.id)
  if (station) void selectScheduleStation(station)
}

const fetchSchedule = async (station: Station, request: number) => {
  const schedule = expectList(await withTimeout(apiService.getStationSchedule(station.id)))
  if (request !== scheduleRequest) return
  tickClock()
  scheduleEntries.value = schedule
  scheduleUpdatedAt.value = Date.now()
}

const loadSchedule = async (station: Station) => {
  resetSchedule()
  const request = scheduleRequest
  loadingSchedule.value = true
  try {
    await fetchSchedule(station, request)
  } catch {
    if (request === scheduleRequest) scheduleError.value = true
  } finally {
    if (request === scheduleRequest) loadingSchedule.value = false
  }
}

/** Reîmprospătare pe loc: dacă eșuează, rămân plecările de dinainte. */
const refreshSchedule = async (station: Station) => {
  if (refreshingSchedule.value) return
  const request = scheduleRequest
  refreshingSchedule.value = true
  refreshFailed.value = false
  try {
    await fetchSchedule(station, request)
  } catch {
    if (request === scheduleRequest) refreshFailed.value = true
  } finally {
    if (request === scheduleRequest) refreshingSchedule.value = false
  }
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
  /** „Locația mea”. */
  mine?: boolean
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
  /** Plecarea de la origine și sosirea la destinație, "HH:MM". */
  departureTime: string
  arrivalTime: string
  /** Aceleași momente ca oră de pe ceas (vezi utils/tripPlan). */
  departureAt: number
  arrivalAt: number
  /** Ore estimate de server, nu din orar. */
  estimated: boolean
  legs: TripLeg[]
  minutesUntil: number
  boardingStation: Station
  alightingStation: Station
  originLat: number
  originLon: number
  originName: string
  destLat: number
  destLon: number
  destName: string
  fromMyLocation?: boolean
  toMyLocation?: boolean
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
const planTime          = ref(formatWallClock(toWallClock(new Date())))
const localDay = () => new Date(toWallClock(new Date())).toISOString().slice(0, 10)
const planDate          = ref(localDay()) // Data selectată (azi implicit)
/** Cât timp utilizatorul n-a ales o dată, după miezul nopții trecem la ziua nouă. */
const planDatePicked     = ref(false)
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
    const query = planOriginQuery.value
    const found = await getSuggestions(query)
    // Textul s-a schimbat între timp: răspunsul nu mai e al lui
    if (planOriginQuery.value === query) originSuggestions.value = found
  }, 300)
}
const debouncedDestInput = () => {
  planDest.value = null
  if (destDebounceTimer) clearTimeout(destDebounceTimer)
  if (!planDestQuery.value.trim()) { destSuggestions.value = []; return }
  destDebounceTimer = window.setTimeout(async () => {
    const query = planDestQuery.value
    const found = await getSuggestions(query)
    // Textul s-a schimbat între timp: răspunsul nu mai e al lui
    if (planDestQuery.value === query) destSuggestions.value = found
  }, 300)
}

const selectOrigin = (s: Suggestion) => {
  planOrigin.value = s; planOriginQuery.value = ''; originSuggestions.value = []; planError.value = null
  addRecentSearch({
    query: s.name,
    type: s.type === 'station' ? 'station' : 'address',
    result: { name: s.name, lat: s.lat, lon: s.lon, stationId: s.stationId }
  })
  searchIfComplete()
}
const selectDest = (s: Suggestion) => {
  planDest.value = s; planDestQuery.value = ''; destSuggestions.value = []; planError.value = null
  addRecentSearch({
    query: s.name,
    type: s.type === 'station' ? 'station' : 'address',
    result: { name: s.name, lat: s.lat, lon: s.lon, stationId: s.stationId }
  })
  searchIfComplete()
}
const clearOrigin  = () => { cancelSearch(); planOrigin.value = null; planOriginQuery.value = ''; originSuggestions.value = []; planError.value = null }
const clearDest    = () => { cancelSearch(); planDest.value = null;   planDestQuery.value = '';   destSuggestions.value = [];   planError.value = null }

// ---------- Scurtături: Locația mea, Acasă, Serviciu, recente ----------
const focusedEnd = ref<'origin' | 'dest'>('dest')
/** Capătul liber pe care îl completează pastilele; cel în care scrii are prioritate. */
const shortcutTarget = computed<'origin' | 'dest' | null>(() => {
  if (planOrigin.value) return planDest.value ? null : 'dest'
  if (planDest.value) return 'origin'
  return focusedEnd.value
})

const shortcuts = computed(() => planShortcuts({
  home: homeFavorite.value,
  work: workFavorite.value,
  recents: latestSearches.value,
  picked: [planOrigin.value, planDest.value]
}))

const pickShortcut = ({ place }: Shortcut) => {
  const picked: PlanLocation = { ...place }
  if (shortcutTarget.value === 'origin') {
    planOrigin.value = picked; planOriginQuery.value = ''; originSuggestions.value = []
  } else {
    planDest.value = picked; planDestQuery.value = ''; destSuggestions.value = []
  }
  planError.value = null
  searchIfComplete()
}

/** Plecarea de dinainte de apăsare: dacă ai ales alta între timp, locația întârziată n-o înlocuiește. */
let originWhenAsked: { origin: PlanLocation | null; query: string } | null = null

const useAsOrigin = (lat: number, lon: number) => {
  planOrigin.value = { type: 'address', name: t('myLocation'), lat, lon, mine: true }
  planOriginQuery.value = ''
  originSuggestions.value = []
  planError.value = null
  searchIfComplete()
}
// La cererea ta suprascrie plecarea; pornită singură (permisiune deja dată) doar una goală
const { locating, problem: locationProblem, locate: requestLocation, locateIfAllowed } = useHomeLocation(
  (lat, lon) => {
    const asked = originWhenAsked
    if (asked && planOrigin.value === asked.origin && planOriginQuery.value === asked.query) useAsOrigin(lat, lon)
  },
  (lat, lon) => { if (!planOrigin.value && !planOriginQuery.value.trim()) useAsOrigin(lat, lon) }
)
const locate = () => {
  if (locating.value) return
  originWhenAsked = { origin: planOrigin.value, query: planOriginQuery.value }
  requestLocation()
}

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
  swapTurns.value++
  searchIfComplete()
}

const swapTurns = ref(0)
const swapClass = computed(() =>
  swapTurns.value === 0 ? '' : swapTurns.value % 2 ? 'ux-swap-a' : 'ux-swap-b')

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
  // Cât durează geocodarea, câmpul poate fi golit, schimbat sau inversat: atunci răspunsul nu mai e al lui
  const originText = planOriginQuery.value
  if (!planOrigin.value && originText.trim()) {
    const originResolved = await resolveTextQueryToLocation(originText)
    if (originResolved && !planOrigin.value && planOriginQuery.value === originText) {
      planOrigin.value = originResolved
      planOriginQuery.value = ''
      originSuggestions.value = []
    }
  }

  const destText = planDestQuery.value
  if (!planDest.value && destText.trim()) {
    const destResolved = await resolveTextQueryToLocation(destText)
    if (destResolved && !planDest.value && planDestQuery.value === destText) {
      planDest.value = destResolved
      planDestQuery.value = ''
      destSuggestions.value = []
    }
  }

  return Boolean(planOrigin.value && planDest.value)
}

let currentSearchId = 0

const cancelSearch = () => {
  currentSearchId++
  isSearching.value = false
}

/** Cu ambele capete alese, caută fără să mai apeși butonul. */
const searchIfComplete = () => {
  // capetele s-au schimbat: căutarea în curs nu mai răspunde la întrebarea de acum
  cancelSearch()
  const origin = planOrigin.value, dest = planDest.value
  if (!origin || !dest || !props.allStations.length) return
  if (origin.lat === dest.lat && origin.lon === dest.lon) return
  if (planMode.value !== 'leaveNow' && !planTime.value) return
  void searchRoutes()
}

// O căutare nouă o înlocuiește pe cea în curs
const searchRoutes = async () => {
  const mySearchId = ++currentSearchId
  const superseded = () => currentSearchId !== mySearchId
  isSearching.value = true; searchDone.value = false; planResults.value = []; selectedResultIdx.value = null
  planError.value = null
  walkOnly.value = null
  saveFailed.value = false

  try {
    // Fără lista de stații nu există călătorii: spune asta, nu „0 rezultate”.
    if (!props.allStations.length) {
      planError.value = 'server'
      if (props.stationsStatus !== 'loading') emit('retryStations')
      return
    }
    const resolved = await ensurePlanLocationsResolved()
    if (superseded()) return
    if (!resolved) {
      planError.value = 'address'
      return
    }

    const origin = planOrigin.value!, dest = planDest.value!
    const now = toWallClock(new Date())
    tickClock()
    if (!planDatePicked.value) planDate.value = localDay()
    canSaveDestination.value = Boolean(localStorage.getItem('token'))
    const clockTime = planMode.value === 'leaveNow' ? formatWallClock(now) : planTime.value
    // Nu pleci înainte de (departAt) / nu ajungi după (arriveBy) această oră
    const requestedAt = wallClockFrom(planDate.value || localDay(), clockTime) ?? now
    const mode = planMode.value === 'arriveBy' ? 'arriveBy' as const : 'departAt' as const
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

    if (!finalBoardingCandidates.length || !finalAlightingCandidates.length) {
      searchDone.value = true
      void loadWalkOnly(mySearchId, origin, dest)
      return
    }

    // Toate variantele primite, cu cheia liniilor folosite; alegerea o face pickResults
    const candidates: { key: string; trip: PlanResult }[] = []
    const routeKeys = new Set<string>()
    const attemptedPairs = new Set<string>()
    let serverReached = false
    let serverFailed = false
    const expansionStages = origin.type === 'station' || dest.type === 'station' ? [6, 12] : [6, 12, 20]

    for (const stageSize of expansionStages) {
      if (superseded()) return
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
            // Cere plecările pe care le poți prinde: după mersul până la stație
            // (la arriveBy, scade mersul de la stație până la destinație).
            const offset = mode === 'departAt'
              ? (origin.type === 'address' ? walkMin(originLat, originLon, boarding.latitude, boarding.longitude) : 0)
              : -(dest.type === 'address' ? walkMin(alighting.latitude, alighting.longitude, dest.lat, dest.lon) : 0)
            const routes = expectList(await withTimeout(apiService.calculateRouteAlternatives(
              boarding.id, alighting.id, { mode, dateTime: toRequestDateTime(requestedAt + offset * 60_000) })))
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

              const itinerary = buildItinerary({
                segments: route.segments,
                limitAt: requestedAt,
                mode,
                walkStartMinutes: walkStart,
                walkEndMinutes: walkEnd,
                totalDuration: route.totalDuration,
                originName: origin.name,
                destName: dest.name
              })
              if (!itinerary) continue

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
                fromMyLocation: origin.mine,
                toMyLocation: dest.mine,
                destLat: dest.lat,
                destLon: dest.lon,
                destName: dest.name,
                walkToStartMinutes: walkStart > 0 ? walkStart : undefined,
                walkToEndMinutes: walkEnd > 0 ? walkEnd : undefined,
                departureTime: formatWallClock(itinerary.departureAt),
                arrivalTime: formatWallClock(itinerary.arrivalAt),
                ...itinerary,
                minutesUntil: Math.max(0, minutesBetween(now, itinerary.departureAt)),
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

              routeKeys.add(key)
              candidates.push({ key, trip: result })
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
      if (routeKeys.size >= 6) break
    }

    const results = pickResults(candidates, { latest: mode === 'arriveBy' })
    if (superseded()) return
    planResults.value = results
    if (!results.length && serverFailed) {
      planError.value = 'server'
      return
    }
    searchDone.value = true
    void loadWalkOnly(mySearchId, origin, dest)
    await revealResults()
  } catch (err) {
    console.error('Route search failed:', err)
    if (!superseded()) planError.value = 'server'
  } finally {
    if (!superseded()) isSearching.value = false
  }
}

const selectPlanResult = (result: PlanResult, index: number) => {
  selectedResultIdx.value = index
  selectedTrip.value = result
  incrementTrips()
  emit('planSelected', result)
}

const showPlanOnMap = (result: PlanResult, index: number) => {
  if (selectedResultIdx.value !== index) selectPlanResult(result, index)
  emit('close')
}

// „Pleacă în N min” se recalculează cât timp lista e pe ecran
const wallNow = computed(() => toWallClock(new Date(coarseNow.value)))

const variantsLabel = computed(() => {
  const n = planResults.value.length
  return t(`tripVariants${countForm(n)}`, 'tripVariants', { n })
})
const resultsSource = computed(() => {
  const estimated = planResults.value.filter(r => r.estimated).length
  if (!estimated) return t('tripFromSchedule')
  return estimated === planResults.value.length ? t('tripEstimatedTimes') : ''
})
/** Eticheta „cea mai rapidă” doar când are cu ce să fie comparată. */
const fastestIdx = computed(() => {
  const durations = planResults.value.map(r => r.arrivalAt - r.departureAt)
  return durations.length > 1 ? durations.indexOf(Math.min(...durations)) : -1
})

// Destinația la favorite (doar pentru cine e autentificat)
const { addFavorite, isFavorite, homeFavorite, workFavorite } = useFavorites()
const canSaveDestination = ref(false)
const saveFailed = ref(false)
const saveDestination = async (result: PlanResult) => {
  saveFailed.value = false
  const saved = await addFavorite({
    name: result.destName,
    address: result.destName,
    lat: result.destLat,
    lon: result.destLon,
    type: 'custom',
    icon: 'pin'
  })
  saveFailed.value = !saved
}

// Varianta „doar pe jos”, pentru distanțe la care mersul chiar e o opțiune
const WALK_ONLY_MAX_METERS = 5000
const walkOnly = ref<WalkingRoute | null>(null)
const loadWalkOnly = async (searchId: number, origin: PlanLocation, dest: PlanLocation) => {
  if (haversineM(origin.lat, origin.lon, dest.lat, dest.lon) > WALK_ONLY_MAX_METERS) return
  const route = await fetchWalkingRoute(origin, dest, currentLanguage.value)
  if (searchId === currentSearchId && !route.approximate) walkOnly.value = route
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

// „Mergi aici” din favorite sau din pagina stației
const planTripTo = (place: TripPlace) => {
  cancelSearch()
  activeTab.value = 'plan'
  planResults.value = []
  searchDone.value = false
  planError.value = null
  walkOnly.value = null
  planDest.value = {
    type: place.stationId === undefined ? 'address' : 'station',
    name: place.name, lat: place.lat, lon: place.lon, stationId: place.stationId
  }
  planDestQuery.value = ''
  destSuggestions.value = []
  if (planOrigin.value) searchIfComplete()
  else void locateIfAllowed()
}

const openPlanTab = () => { activeTab.value = 'plan' }
const openScheduleTab = () => { activeTab.value = 'schedule' }

const setPlanOrigin = (location: { lat: number; lon: number; name: string }) => {
  activeTab.value = 'plan'
  planOrigin.value = { type: 'address', name: location.name, lat: location.lat, lon: location.lon }
  planOriginQuery.value = ''
  originSuggestions.value = []
  searchIfComplete()
}

const setPlanDestination = (location: { lat: number; lon: number; name: string }) => {
  activeTab.value = 'plan'
  planDest.value = { type: 'address', name: location.name, lat: location.lat, lon: location.lon }
  planDestQuery.value = ''
  destSuggestions.value = []
  searchIfComplete()
}

/** Deschide o linie din căutarea barei de sus (fără s-o închidă dacă e deja aleasă). */
const openRoute = (routeId: number) => {
  activeTab.value = 'routes'
  if (selectedRouteId.value !== routeId) void selectRoute(routeId)
}

// La final: `planTripTo` folosește starea declarată mai sus
watch(tripRequest, place => {
  if (!place) return
  tripRequest.value = null
  planTripTo(place)
}, { immediate: true })

defineExpose({ activeTab, openPlanTab, openScheduleTab, openRoute, setPlanOrigin, setPlanDestination })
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

/* .icon-btn are display: flex, deci selectorul trebuie să fie mai specific */
.icon-btn.close-panel,
.screen-title {
  display: none;
}

.screen-title {
  margin: 0 auto 0 0;
  font-size: 20px;
  font-weight: var(--fw-bold);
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

.swap-icon {
  transition: rotate 0.3s ease;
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
  justify-content: space-between;
  align-items: baseline;
  gap: 8px;
  padding: 0 2px;
}

.results-header h2 {
  margin: 0;
  font-family: var(--font-sans);
}

.results-source,
.estimate-note {
  font-size: 13px;
  color: var(--text-secondary);
}

.estimate-note {
  margin: 0;
  padding: 0 2px;
}

.plan-outcome {
  display: flex;
  flex-direction: column;
  gap: 12px;
}

.walk-card {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 14px 16px;
  border: 1px solid var(--border-primary);
  border-radius: 16px;
  background: var(--bg-primary);
  font-variant-numeric: tabular-nums;
}

.walk-card__title {
  font-size: 15px;
  font-weight: var(--fw-semibold);
}

.walk-card__distance {
  font-size: 13px;
  color: var(--text-secondary);
}

.walk-card__time {
  margin-left: auto;
  font-size: 15px;
  font-weight: var(--fw-bold);
}

/* ===== LISTS (trasee, plecări) ===== */
.card-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 6px;
}

/* ===== ROUTES TAB ===== */
.route-row {
  border: 1px solid transparent;
  border-radius: 14px;
  background: var(--bg-primary);
  overflow: hidden;
}

.route-row.active {
  border-color: var(--text-primary);
  box-shadow: 0 0 0 1px var(--text-primary);
}

.route-item {
  display: flex;
  align-items: center;
  gap: 12px;
  width: 100%;
  min-height: 60px;
  padding: 12px;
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
  /* Ecran întreg (lățimea implicită din HomeView e de panou lateral) */
  aside.sidebar {
    width: 100%;
    border-right: none;
  }

  .sidebar-header {
    gap: 8px;
    min-height: 64px;
    padding: calc(10px + env(safe-area-inset-top, 0px)) 16px 10px 8px;
  }

  .icon-btn.close-panel,
  .screen-title,
  .map-btn {
    display: flex;
  }

  .brand-mark,
  .brand-text,
  .plan-title {
    display: none;
  }

  .tab-content {
    padding: 16px 16px calc(24px + var(--safe-bottom));
  }

  /* Formularul ține de antet, pe toată lățimea */
  .plan-form {
    margin: -16px -16px 0;
    padding: 12px 16px 16px;
    border: none;
    border-bottom: 1px solid var(--border-primary);
    border-radius: 0;
    box-shadow: none;
  }

  /* „Când”: pastile, cea activă închisă la culoare */
  .segmented {
    flex-wrap: wrap;
    gap: 8px;
    padding: 0;
    background: none;
  }

  .segmented button {
    flex: 0 0 auto;
    padding: 0 16px;
    border: 1px solid var(--border-primary);
    border-radius: 22px;
    background: var(--bg-primary);
    color: var(--text-primary);
    font-size: 14px;
  }

  .segmented button.active {
    border-color: var(--text-primary);
    background: var(--text-primary);
    color: var(--bg-primary);
    box-shadow: none;
  }
}

/* ===== ECRAN LAT ===== */
/* Marca și starea live sunt în bara de sus a aplicației */
@media (min-width: 768px) {
  .sidebar-header {
    display: none;
  }

  .tab-bar {
    padding-top: 12px;
  }
}

@media (min-width: 768px) and (prefers-reduced-motion: no-preference) {
  .tab-content > *,
  .plan-outcome > * {
    animation: tab-rise 0.2s ease-out;
  }
}

@keyframes tab-rise {
  from { opacity: 0; transform: translateY(8px); }
}

/* Telefoane foarte înguste: doar textul în file */
@media (max-width: 340px) {
  .tab-btn :deep(svg) {
    display: none;
  }
}
</style>
