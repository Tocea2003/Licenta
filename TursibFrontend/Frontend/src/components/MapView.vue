<template>

  <div class="map-container" :class="nearbySheetVisible ? `map-container--sheet-${sheetSnap === 'collapsed' ? 'collapsed' : 'half'}` : ''">
    <!-- Buton pentru ascunderea/afișarea sidebar-ului -->
    <!-- Pe telefon planificatorul se deschide din bara de jos și din căutare -->
    <button
      v-if="!isPhone"
      type="button"
      @click="showSidebar = !showSidebar; emit('sidebarToggle', showSidebar)"
      class="sidebar-toggle-btn"
      :title="showSidebar ? t('hideSidebar') : t('showSidebar')"
      :aria-label="showSidebar ? t('hideSidebar') : t('showSidebar')"
      :aria-expanded="showSidebar"
    >
      <PanelLeftClose v-if="showSidebar" :size="20" aria-hidden="true" />
      <PanelLeftOpen v-else :size="20" aria-hidden="true" />
    </button>

    <!-- Enhanced Search pentru stații și adrese -->
    <EnhancedSearch
      v-if="isPhone || (showSidebar && !(showDirections || showMultimodal || showTransfer))"
      :stations="allStations"
      :phone="isPhone"
      :placeholder="isPhone ? t('homeSearchPlaceholder') : ''"
      :show-plan-link="isPhone"
      @plan-requested="emit('openPlanner')"
      :user-location="userLocation"
      :trip-mode="tripMode"
      :directions-active="showDirections || showMultimodal || showTransfer"
      @station-selected="handleStationSelected"
      @station-notification-requested="handleStationNotificationRequested"
      @address-selected="handleAddressSelected"
      @walking-directions-requested="handleWalkingDirectionsRequested"
      @multimodal-route-requested="handleMultimodalRouteRequested"
      @route-search-requested="handleRouteSearchRequested"
    >
      <template v-if="isPhone" #trailing>
        <AccountButton
          :username="currentUser?.username ?? ''"
          :is-authenticated="isAuthenticated"
          :is-admin="isAdmin"
          :is-dark="isDarkMode"
          @menu="handleMenuAction"
          @toggle-language="toggleLanguage"
          @toggle-dark="toggleDarkMode"
        />
      </template>
    </EnhancedSearch>

    <LineFilterChips
      v-if="nearbySheetVisible"
      :model-value="lineFilter"
      @update:model-value="selectLineFilter"
    />

    <NearbySheet
      v-if="nearbySheetVisible"
      v-model:snap="sheetSnap"
      :stations="allStations"
      :stations-status="stationsStatus"
      :user-location="userLocation"
      :map-center="viewCenter"
      :locating="locating"
      :location-problem="locationProblem"
      :filter="lineFilter"
      :favorite-state="favoriteState"
      :favorite-route-ids="favoriteRouteIds"
      :route-colors="routeColors"
      :route-numbers="routeNumbers"
      :live="hasLivePositions"
      @request-location="locate"
      @location-found="handleLocationFound"
      @retry-stations="emit('retryStations')"
      @retry-favorites="retryFavoriteLines"
      @sign-in="router.push('/login')"
    />

    <MapControls
      v-if="!isPhone"
      :show-all-buses="showAllBuses"
      :is-dark="isDarkMode"
      :is-authenticated="isAuthenticated"
      :is-admin="isAdmin"
      @location-found="handleLocationFound"
      @toggle-buses="showAllBuses = !showAllBuses"
      @toggle-language="toggleLanguage"
      @toggle-dark="toggleDarkMode"
      @zoom-in="map?.leafletObject?.zoomIn()"
      @zoom-out="map?.leafletObject?.zoomOut()"
      @menu="handleMenuAction"
    />

    <!-- Toast Notifications -->
    <transition name="toast">
      <div v-if="toastMessage" class="toast-notification" :class="'toast--' + toastType">
        {{ toastMessage }}
      </div>
    </transition>

    <MapStatusDock
      :status="liveStatus"
      :title="statusText.title"
      :detail="statusText.detail"
      :api-state="apiState"
      :needs-reload="needsReload"
      :route="shownRoute"
      :compact="showDirections || showMultimodal || showTransfer"
      :timetable="timetableMode"
      :timetable-running="timetable.running.value"
      @close-route="closeRouteView"
      @retry="checkApi"
      @reload="reloadPage"
      @toggle-timetable="toggleTimetable"
    >
      <BusCard
        v-if="busCard"
        ref="busCardRef"
        v-bind="busCard"
        :following="selection.following.value"
        @close="selection.deselect"
        @follow="selection.following.value ? selection.stopFollowing() : selection.resume()"
      />
    </MapStatusDock>

    <div
      v-if="notificationFeedback"
      class="notification-feedback"
      :class="notificationFeedback.type"
      role="status"
      aria-live="polite"
    >
      {{ notificationFeedback.message }}
    </div>
    
    <TripPanels
      :show-directions="showDirections"
      :show-multimodal="showMultimodal"
      :show-transfer="showTransfer"
      :show-history="showTripHistory"
      :show-alternatives="showAlternatives"
      :multimodal="multimodalData"
      :transfer="transferData"
      :alternatives="alternativeRoutes"
      :walking-start="walkingStart"
      :walking-end="walkingEnd"
      @close-multimodal="closeMultimodal"
      @close-transfer="closeTransfer"
      @close-directions="closeDirections"
      @close-history="showTripHistory = false"
      @close-alternatives="showAlternatives = false"
      @select-trip="handleTripSelected"
      @select-route="handleAlternativeRouteSelected"
      @walking-route="setDirectionsPath"
      @snapped-coordinates="setSnapped"
    >
      <!-- Panel pentru stații apropiate (înlocuiește markerele Leaflet) -->
      <NearbyStationsPanel
        :visible="showNearbyStations"
        :stations="nearbyStations"
        :active-notification-station-id="getNotificationSettings().enabled ? getNotificationSettings().stationId : null"
        :active-notification-route-id="getNotificationSettings().enabled ? getNotificationSettings().routeId : null"
        :get-station-e-t-as="getStationETAs"
        :live-available="hasLivePositions"
        @close="showNearbyStations = false"
        @toggleNotification="handleNotificationToggle"
      />
    </TripPanels>

    <l-map

      v-if="isReady"

      ref="map"

      :zoom="zoom"

      :center="center"

      :options="mapOptions"

      style="height: 100%; width: 100%"

      @ready="onMapReady"

    >

      <!-- Layer-ul de tile-uri (harta de bază) -->

      <l-tile-layer
        :url="tileUrl"
        :attribution="attribution"
        class-name="map-tiles"
      />

      <MapPins
        :user-location="userLocation"
        :selected-address="selectedAddress"
        :pinned-location="pinnedLocation"
        @navigate-here="pinNavigateHere"
        @depart-from-here="pinSearchFrom"
        @add-favorite="pinAddFavorite"
        @close-pin="pinClose"
      />

      <!-- Stațiile traseului ales, cu sosirile live în popup -->
      <RouteStops
        :stations="stations"
        :color="effectiveRouteColor"
        :live="hasLivePositions"
        :get-arrivals="getStationETAs"
      />

      <!-- Linia traseului ales și numele stațiilor sunt desenate imperativ (useRouteLayer) -->

      <TripLayers
        :stations="allStations"
        :show-directions="showDirections"
        :show-multimodal="showMultimodal"
        :show-transfer="showTransfer"
        :multimodal="multimodalData"
        :transfer="transferData"
        :primary-path="primaryPath"
        :second-bus-path="secondBusPath"
        :third-bus-path="thirdBusPath"
        :walk-to-start-path="walkToStartPath"
        :walk-from-end-path="walkFromEndPath"
        :origin="origin"
        :destination="destination"
        :snapped-start="snappedStart"
        :snapped-end="snappedEnd"
        :is-dark="isDarkMode"
      />

      <!-- Autobuzele LIVE sunt gestionate imperativ (watch pe liveBuses) pentru animație smooth -->

    </l-map>

  </div>

</template>



<script setup lang="ts">

import { ref, shallowRef, computed, onMounted, onActivated, onUnmounted, watch, nextTick, toRef } from 'vue'
import { useRouter, useRoute } from 'vue-router'

import { LMap, LTileLayer } from '@vue-leaflet/vue-leaflet'

import L from 'leaflet'
import { PanelLeftClose, PanelLeftOpen } from 'lucide-vue-next'

import MapControls, { type MapMenuAction } from './map/MapControls.vue'
import MapStatusDock from './map/MapStatusDock.vue'
import MapPins from './map/MapPins.vue'
import RouteStops from './map/RouteStops.vue'
import TripLayers from './map/TripLayers.vue'
import TripPanels from './map/TripPanels.vue'
import AccountButton from './map/AccountButton.vue'
import LineFilterChips from './map/LineFilterChips.vue'
import NearbySheet from './map/NearbySheet.vue'
import BusCard from './map/BusCard.vue'
import { useRouteLayer } from '@/composables/useRouteLayer'
import { useBusSelection } from '@/composables/useBusSelection'
import { useTimetableBuses } from '@/composables/useTimetableBuses'
import { NO_INSETS, tripFitPadding, type Insets } from '@/utils/mapCamera'
import { useMediaQuery, PHONE_QUERY } from '@/composables/useMediaQuery'
import { useHomeLocation } from '@/composables/useHomeLocation'
import { useFavoriteLines } from '@/composables/useFavoriteLines'
import { filterBuses, type LineFilter } from '@/utils/busFilter'
import { busesForMap } from '@/utils/mapBuses'
import { useBusLayer } from '@/composables/useBusLayer'
import { useBusCard } from '@/composables/useBusCard'
import { useRouteCatalog } from '@/composables/useRouteCatalog'
import { useMapLiveStatus } from '@/composables/useMapLiveStatus'
import { OUT_OF_NETWORK_M } from '@/utils/nearby'
import { SHEET_COLLAPSED_PX, SHEET_HALF_PX, type SheetSnap } from '@/utils/sheetSnap'
import EnhancedSearch from './EnhancedSearch.vue'
import NearbyStationsPanel from './NearbyStationsPanel.vue'
import type { Station } from '@/services/apiService'
import type { PlanResult } from './Sidebar.vue'
import { useNotifications, checkBusNotifications } from '@/composables/useNotifications'
import { authService } from '@/services/adminService'
import { useDarkMode } from '@/composables/useDarkMode'
import { useLanguage } from '@/composables/useLanguage'
import { reverseGeocode } from '@/services/geocodingService'
import { useFavorites } from '@/composables/useFavorites'
import type { BusLocation, StationEta } from '@/types/bus'
import { computeStationEtas } from '@/utils/liveBuses'
import { useLiveBusesStore } from '@/stores/liveBuses'
import { throttle } from '@/utils/throttle'
import { haversineKm, type LatLngTuple } from '@/utils/geo'
import { useTripView } from '@/composables/useTripView'
import { useTripSearch } from '@/composables/useTripSearch'
import '@/assets/map-leaflet.css'

const router = useRouter()

// Dark mode
const { isDarkMode, toggleDarkMode } = useDarkMode()
const { currentLanguage, toggleLanguage, t } = useLanguage()

// Navigation functions
const goToFavorites = () => {
  if (!isAuthenticated.value) {
    showToast(t('loginRequired'), 'error')
    return
  }
  router.push('/favorites')
}

const goToStatistics = () => {
  router.push('/statistics')
}

const goToTickets = () => {
  router.push('/tickets')
}

const goToSettings = () => {
  router.push('/settings')
}

const goToAdmin = () => {
  router.push('/admin/routes')
}

// User authentication state
const isAuthenticated = ref(false)
const currentUser = ref<{ username: string; role: string } | null>(null)

// Check if user is admin
const isAdmin = computed(() => {
  const user = currentUser.value
  const hasAdminRole = user?.role?.toLowerCase() === 'admin'
  return isAuthenticated.value && hasAdminRole
})

const checkAuthStatus = () => {
  isAuthenticated.value = authService.isAuthenticated()
  currentUser.value = authService.getUser()
}

const handleLogout = () => {
  authService.logout()
  isAuthenticated.value = false
  currentUser.value = null
}

const handleMenuAction = (action: MapMenuAction) => {
  const actions: Record<MapMenuAction, () => void> = {
    favorites: goToFavorites,
    tickets: goToTickets,
    statistics: goToStatistics,
    settings: goToSettings,
    history: () => { showTripHistory.value = !showTripHistory.value },
    admin: goToAdmin,
    login: () => { router.push('/login') },
    logout: handleLogout
  }
  actions[action]()
}

// Notifications
const { 
  enableNotifications, 
  disableNotifications, 
  getNotificationSettings,
  checkNotificationSupport
} = useNotifications()

// Check authentication on mount and periodically
let authCheckIntervalId: ReturnType<typeof setInterval> | null = null

onMounted(() => {
  // Initial auth check
  checkAuthStatus()

  // Check notifications support
  checkNotificationSupport()

  // Check auth status every 2 seconds to detect login changes
  authCheckIntervalId = setInterval(() => {
    checkAuthStatus()
  }, 2000)
})

onUnmounted(() => {
  if (authCheckIntervalId !== null) clearInterval(authCheckIntervalId)
})

// Also check when component becomes active (after navigation, keep-alive)
onActivated(() => {
  checkAuthStatus()
  nextTick(() => {
    if (map.value && map.value.leafletObject) {
      map.value.leafletObject.invalidateSize()
    }
  })
})

// Force map refresh when returning to home route (panel closes)
const currentRoute = useRoute()
watch(() => currentRoute.path, (newPath) => {
  if (newPath === '/') {
    nextTick(() => {
      if (map.value?.leafletObject) {
        map.value.leafletObject.invalidateSize()
        busLayer.ensureAttached()
      }
    })
  }
})

// Am scos 'leaflet/dist/leaflet.css' de aici, deoarece este deja în main.ts


// API Base URL

// Props

interface Props {

  stations?: Station[]

  allStations?: Station[]

  routeColor?: string

  selectedRouteId?: number | null

  tripPlan?: PlanResult | null

  stationsStatus?: 'loading' | 'ready' | 'error'

}



const props = withDefaults(defineProps<Props>(), {

  stations: () => [],

  allStations: () => [],

  routeColor: '#2563eb', // Albastru

  selectedRouteId: null,

  tripPlan: null,

  stationsStatus: 'ready'

})

// Emit events
const emit = defineEmits<{
  routeSelected: [routeId: number, stations: Station[]]
  sidebarToggle: [visible: boolean]
  pinSetOrigin: [location: { lat: number; lon: number; name: string }]
  pinSetDestination: [location: { lat: number; lon: number; name: string }]
  openPlanner: []
  retryStations: []
}>()

// State pentru a verifica dacă componenta este gata

const isReady = ref(false)

const map = ref<any>(null)
/** instanța Leaflet, disponibilă după ce harta e gata */
const leaflet = shallowRef<L.Map | null>(null)
const pendingMapCenter = ref<[number, number] | null>(null)
const pendingMapZoom = ref<number>(13)

// State pentru locația utilizatorului
const userLocation = ref<{lat: number, lon: number} | null>(null)

// State pentru adresa selectată
const selectedAddress = ref<{lat: number, lon: number, name: string} | null>(null)

// State pentru pin pe hartă
const pinnedLocation = ref<{lat: number, lon: number, name: string} | null>(null)
const { addFavorite } = useFavorites()

// State pentru afișarea panelului cu stații apropiate
const showNearbyStations = ref(false)
const notificationFeedback = ref<{ message: string; type: 'success' | 'error' | 'info' } | null>(null)
let notificationFeedbackTimeout: number | null = null

const showAllBuses = ref(false)

// Toast notifications
const toastMessage = ref('')
const toastType = ref<'success' | 'error' | 'info'>('success')
let toastTimeout: ReturnType<typeof setTimeout> | null = null

const showToast = (message: string, type: 'success' | 'error' | 'info' = 'success') => {
  toastMessage.value = message
  toastType.value = type
  if (toastTimeout) clearTimeout(toastTimeout)
  toastTimeout = setTimeout(() => { toastMessage.value = '' }, 3000)
}

// Închide traseul afișat: linia, stațiile și estomparea celorlalte autobuze
const closeRouteView = () => {
  routePath.value = []
  if (props.selectedRouteId != null) emit('routeSelected', 0, [])
}

// State pentru afișarea/ascunderea sidebar-ului
const showSidebar = ref(window.innerWidth >= 768)
const tripMode = ref(false)


// Cache pentru stații apropiate
let nearbyStationsCache: any[] = []
let nearbyStationsCacheKey = ''

// Computed pentru a afișa cele mai apropiate 10 stații când utilizatorul își găsește locația
// Optimizat cu cache
const nearbyStations = computed(() => {
  // Doar dacă utilizatorul a activat afișarea și nu e selectat un traseu
  if (!showNearbyStations.value || (props.stations && props.stations.length > 0)) {
    return []
  }
  
  // Trebuie să avem locația utilizatorului
  if (!userLocation.value?.lat || !userLocation.value?.lon) {
    return []
  }
  
  // Cache key bazat pe locația utilizatorului (rotunjit la 4 decimale)
  const cacheKey = `${userLocation.value.lat.toFixed(4)}-${userLocation.value.lon.toFixed(4)}`
  if (cacheKey === nearbyStationsCacheKey && nearbyStationsCache.length > 0) {
    return nearbyStationsCache
  }
  
  const userLat = userLocation.value.lat
  const userLon = userLocation.value.lon
  const allStations = props.allStations || []
  
  // Calculare optimizată - evităm map și folosim for loop
  const stationsWithDistance: Array<typeof allStations[0] & { distance: number }> = []
  
  for (let i = 0; i < allStations.length; i++) {
    const station = allStations[i]
    if (!station || typeof station.latitude !== 'number' || typeof station.longitude !== 'number') {
      continue
    }
    const distance = haversineKm(userLat, userLon, station.latitude, station.longitude)
    stationsWithDistance.push({ ...station, distance })
  }
  
  // Sortăm și luăm primele 10
  stationsWithDistance.sort((a, b) => a.distance - b.distance)
  const result = stationsWithDistance.slice(0, 10)
  
  // Salvăm în cache
  nearbyStationsCache = result
  nearbyStationsCacheKey = cacheKey
  
  return result
})

// Autobuze live: o singură subscripție partajată (stores/liveBuses).
// Sursa e încă Firebase; când trece pe SignalR, MapView nu se schimbă.
const liveBusesStore = useLiveBusesStore()
onMounted(() => liveBusesStore.subscribe())
onUnmounted(() => liveBusesStore.unsubscribe())

// Autobuzul ales: evidențiat, urmărit până când utilizatorul trage harta
const busCardRef = ref<InstanceType<typeof BusCard> | null>(null)
const selection = useBusSelection({
  map: leaflet,
  buses: () => liveBusesStore.buses,
  insets: () => cameraInsets(),
  onLost: () => showToast(t('liveBusGone'), 'info')
})

/** Încadrează o călătorie în porțiunea de hartă neacoperită de panoul cu pașii ei. */
const fitTrip = (points: LatLngTuple[]) => {
  const target = leaflet.value
  if (!target) return
  const size = target.getSize()
  target.fitBounds(L.latLngBounds(points), tripFitPadding(size.x, size.y, isPhone.value))
}

// Călătoria desenată (indicații, plan, variante) și căutarea de pe hartă
const tripView = useTripView({
  stations: () => props.allStations,
  fit: fitTrip,
  onDirectionsOpened: () => selection.stopFollowing(),
  onDirectionsClosed: () => { selectedAddress.value = null },
  onTripClosed: () => {
    routePath.value = []
    selectedAddress.value = null
    emit('routeSelected', 0, [])
  },
  t
})
const {
  showDirections, showMultimodal, showTransfer, multimodalData, transferData,
  walkingStart, walkingEnd, snappedStart, snappedEnd,
  primaryPath, secondBusPath, thirdBusPath, walkToStartPath, walkFromEndPath,
  origin, destination,
  openDirections: handleWalkingDirectionsRequested, setDirectionsPath, setSnapped,
  closeDirections, closeMultimodal, closeTransfer
} = tripView

const tripSearch = useTripSearch({ view: tripView, stations: () => props.allStations, t })
const {
  alternatives: alternativeRoutes,
  showAlternatives,
  showHistory: showTripHistory,
  searchFromHistory: handleTripSelected,
  select: handleAlternativeRouteSelected
} = tripSearch

const handleMultimodalRouteRequested = async (
  from: { lat: number; lon: number },
  to: { lat: number; lon: number; name: string }
) => {
  await tripSearch.search(from, to)
}

/** Cât acoperă cardul (sus) și panoul cu bara de jos pe telefon. */
const cameraInsets = (): Insets => {
  if (!isPhone.value) return NO_INSETS
  const card = (busCardRef.value?.$el as HTMLElement | undefined)?.getBoundingClientRect()
  const container = leaflet.value?.getContainer().getBoundingClientRect()
  return {
    ...NO_INSETS,
    top: card?.height && container ? card.bottom - container.top : PHONE_TOP_PX,
    bottom: PHONE_NAV_PX + (nearbySheetVisible.value ? SHEET_COLLAPSED_PX : 0)
  }
}

// ========================
// ECRANUL PRINCIPAL PE TELEFON: filtre, panoul „Lângă tine”, locația
// ========================
const isPhone = useMediaQuery(PHONE_QUERY)
const lineFilter = ref<LineFilter>('all')
const sheetSnap = ref<SheetSnap>('half')

/** Bara de jos și zona de sus (căutare + filtre) care acoperă harta pe telefon. */
const PHONE_NAV_PX = 76
const PHONE_TOP_PX = 126

/** Centrul porțiunii de hartă rămase vizibile. */
const viewCenter = ref({ lat: 45.797, lon: 24.1523 })

// Panourile de călătorie au nevoie de tot ecranul
const nearbySheetVisible = computed(() =>
  isPhone.value && !showDirections.value && !showMultimodal.value && !showTransfer.value &&
  !showAlternatives.value && !showTripHistory.value && !showNearbyStations.value
)

const favoritesFilterActive = computed(() => isPhone.value && lineFilter.value === 'favorites')
const {
  state: favoriteState,
  filterIds: favoriteRouteIds,
  retry: retryFavoriteLines
} = useFavoriteLines(favoritesFilterActive, toRef(() => props.allStations), isAuthenticated)

const selectLineFilter = (filter: LineFilter) => {
  lineFilter.value = filter
  // Explicația unui filtru gol stă în panou, deci îl deschidem dacă e strâns
  if (filter === 'favorites' && sheetSnap.value === 'collapsed') sheetSnap.value = 'half'
}

const userIsNearNetwork = computed(() => {
  const user = userLocation.value
  return !!user && props.allStations.some(
    station => haversineKm(user.lat, user.lon, station.latitude, station.longitude) * 1000 <= OUT_OF_NETWORK_M
  )
})

// Autobuzele care primesc marker (vezi utils/mapBuses)
const liveBuses = computed(() => busesForMap(liveBusesStore.buses, {
  phone: isPhone.value,
  userLocation: userLocation.value,
  selectedRouteId: props.selectedRouteId ?? null,
  showAll: showAllBuses.value,
  filter: lineFilter.value,
  context: mapFilterContext,
  chosen: selection.bus.value
}))

const mapFilterContext = () => ({
  favoriteRouteIds: favoriteRouteIds.value,
  center: userIsNearNetwork.value ? userLocation.value : viewCenter.value,
  selectedRouteId: props.selectedRouteId ?? null,
})

watch(() => props.selectedRouteId, routeId => {
  if (routeId == null) return
  // Pe telefon strângem panoul ca linia să se vadă
  if (isPhone.value) sheetSnap.value = 'collapsed'
  if (selection.bus.value && selection.bus.value.routeId !== routeId) selection.deselect()
})

const selectBus = (id: string) => {
  pinnedLocation.value = null
  if (isPhone.value) sheetSnap.value = 'collapsed'
  selection.select(id)
}

// Culorile și numerele liniilor; aceeași cerere verifică și serverul
const { routeColors, routeNumbers, apiState, checkApi, needsReload } =
  useRouteCatalog(() => props.allStations?.length ?? 0)
const reloadPage = () => window.location.reload()

// Prospețimea datelor live și ceasurile hărții
const { now, secondNow, liveStatus, hasLivePositions, statusText } = useMapLiveStatus({
  store: liveBusesStore,
  selectedRouteId: () => props.selectedRouteId ?? null,
  routeNumbers,
  apiState,
  checkApi
})

// Markerii autobuzelor live (Leaflet imperativ, pentru animație lină)
const busLayer = useBusLayer({
  map: () => map.value?.leafletObject,
  buses: liveBuses,
  selectedRouteId: () => props.selectedRouteId ?? null,
  selectedId: selection.selectedId,
  routeColors,
  now,
  showMultimodal: () => showMultimodal.value,
  showTransfer: () => showTransfer.value,
  showAlternatives: () => showAlternatives.value,
  onSelect: selectBus,
  onHidden: () => selection.deselect(),
  t
})

const busCard = useBusCard({
  bus: selection.bus,
  source: () => liveBusesStore.source,
  now: secondNow,
  routeColors,
  language: () => currentLanguage.value,
  t
})

// ========================
// MAP READY + CLICK
// ========================

// Apelat când harta Leaflet e complet inițializată
const onMapReady = (mapInstance: any) => {
  // Conturul alb al traseelor stă într-un pane sub liniile colorate (overlayPane = 400)
  if (!mapInstance.getPane('casingPane')) {
    mapInstance.createPane('casingPane').style.zIndex = '390'
  }

  // Cât se schimbă zoom-ul, markerii nu își mai animă separat deplasarea
  const container: HTMLElement = mapInstance.getContainer()
  mapInstance.on('zoomstart', () => container.classList.add('map-zooming'))
  // și la `moveend`: un zoom întrerupt nu mai emite `zoomend`
  mapInstance.on('zoomend moveend', () => requestAnimationFrame(() => container.classList.remove('map-zooming')))
  leaflet.value = mapInstance

  if (pendingMapCenter.value) {
    mapInstance.setView(pendingMapCenter.value, pendingMapZoom.value, { animate: false })
    pendingMapCenter.value = null
  }

  mapInstance.on('moveend', updateViewCenter)
  updateViewCenter()

  mapInstance.on('click', async (e: any) => {
    // cu un autobuz ales, prima apăsare pe hartă doar închide cardul
    if (selection.selectedId.value !== null) {
      selection.deselect()
      return
    }
    const { lat, lng } = e.latlng
    pinnedLocation.value = { lat, lon: lng, name: t('loadingAddress') }
    const address = await reverseGeocode(lat, lng)
    pinnedLocation.value = { lat, lon: lng, name: address }
  })
}


// Centrul hărții: Sibiu (Piața Mare)

const center = ref<[number, number]>([45.7970, 24.1523])

const zoom = ref(13)

onMounted(() => {
  delete (L.Icon.Default.prototype as any)._getIconUrl
  L.Icon.Default.mergeOptions({
    iconRetinaUrl: 'https://unpkg.com/leaflet@1.9.4/dist/images/marker-icon-2x.png',
    iconUrl: 'https://unpkg.com/leaflet@1.9.4/dist/images/marker-icon.png',
    shadowUrl: 'https://unpkg.com/leaflet@1.9.4/dist/images/marker-shadow.png',
  })

  // Hartă ready imediat
  setTimeout(() => {
    isReady.value = true
  }, 50)
})

// Traseul ales folosește culoarea reală a liniei, ca eticheta și autobuzele
const effectiveRouteColor = computed(() =>
  (props.selectedRouteId != null && routeColors.value[props.selectedRouteId]) || props.routeColor || '#2547c9'
)

const routeLayer = useRouteLayer({
  map: leaflet,
  stations: () => props.stations,
  routeId: () => props.selectedRouteId ?? null,
  color: () => effectiveRouteColor.value,
  visible: () => !showMultimodal.value,
  padding: () => isPhone.value
    ? { topLeft: [32, PHONE_TOP_PX + 64], bottomRight: [32, PHONE_NAV_PX + SHEET_COLLAPSED_PX + 24] }
    : { topLeft: [48, 64], bottomRight: [88, 112] },
  beforeFit: () => selection.stopFollowing()
})
const routePath = routeLayer.path

// Fără poziții live oferim estimări din orar, ca strat separat, oprit implicit
const timetable = useTimetableBuses({
  map: leaflet,
  color: routeId => routeColors.value[routeId] || '#5f6672',
  line: routeId => routeNumbers.value[routeId] ?? '?',
  filter: vehicles => isPhone.value ? filterBuses(vehicles, lineFilter.value, mapFilterContext()) : vehicles,
  selectedRouteId: () => props.selectedRouteId ?? null,
  hidden: () => showMultimodal.value || showTransfer.value || showAlternatives.value,
  t
})

const timetableMode = computed(() => {
  const state = timetable.state.value
  if (showMultimodal.value || showTransfer.value || showAlternatives.value) return 'none'
  if (state === 'on' || state === 'loading' || state === 'failed') return state
  const noLivePositions = liveBusesStore.buses.length === 0 &&
    ['stale', 'empty', 'disconnected'].includes(liveStatus.value)
  // fără lista liniilor nu am ști ce numere să scriem pe insigne
  const linesKnown = Object.keys(routeNumbers.value).length > 0
  return state === 'off' && noLivePositions && linesKnown && apiState.value !== 'down' ? 'offer' : 'none'
})

const toggleTimetable = () => {
  if (timetable.state.value === 'off') void timetable.enable()
  else timetable.disable()
}

// Pozițiile live și cele estimate nu stau niciodată amestecate pe hartă
watch(hasLivePositions, live => {
  if (!live || (timetable.state.value !== 'on' && timetable.state.value !== 'loading')) return
  timetable.disable()
  showToast(t('liveTimetableEnded'), 'info')
})

const shownRoute = computed(() => {
  if (routePath.value.length === 0 || showMultimodal.value || showTransfer.value) return null
  const id = props.selectedRouteId
  return {
    label: id == null ? t('mapRoute') : routeNumbers.value[id] ?? String(id),
    color: effectiveRouteColor.value
  }
})

// Watch pentru monitorizarea autobuzelor și trimiterea notificărilor.
// Throttle (nu debounce): pozițiile vin la ~500 ms, deci un debounce de 3 s nu ar rula niciodată.
// Rulează cel mult o dată la 3 s, cu un apel final pe ultimele date.
let cachedMonitoredStation: Station | null = null
let cachedMonitoredStationId: number | null = null

const checkArrivalNotifications = throttle((buses: BusLocation[]) => {
  const notificationSettings = getNotificationSettings()
  
  if (!notificationSettings.enabled || !notificationSettings.stationId) {
    cachedMonitoredStation = null
    cachedMonitoredStationId = null
    return
  }
  
  // Cache pentru stația monitorizată
  if (cachedMonitoredStationId !== notificationSettings.stationId) {
    cachedMonitoredStation = props.allStations?.find(
      s => s.id === notificationSettings.stationId
    ) || null
    cachedMonitoredStationId = notificationSettings.stationId
  }
  
  if (cachedMonitoredStation && buses.length > 0) {
    // Conversie eficientă - reutilizăm obiectele dacă sunt deja în format corect
    const busLocations = buses.map(bus => ({
      id: bus.id,
      latitude: bus.latitude,
      longitude: bus.longitude,
      routeId: bus.routeId,
      speed: bus.speed,
      occupancy: (bus as any).occupancy
    }))
    
    checkBusNotifications(busLocations, cachedMonitoredStation)
  }
}, 3000)

// Alertele urmăresc toate autobuzele, nu doar cele lăsate de filtrele hărții
watch(() => liveBusesStore.buses, buses => checkArrivalNotifications(buses))
onUnmounted(() => checkArrivalNotifications.cancel())

const mapOptions = {

  // butoanele de zoom sunt în coloana de comenzi (MapControls)
  zoomControl: false,

  attributionControl: true

}



const attribution = '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>'

// Hartă de bază: tile-urile OpenStreetMap, estompate prin filtru CSS (vezi .map-tiles)
// ca să nu concureze cu liniile și autobuzele. Pe dark, filtrul le inversează.
const tileUrl = 'https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png'

// ---- Harta vizibilă pe telefon e între filtre și panoul de jos ----
function updateViewCenter() {
  const leaflet = map.value?.leafletObject
  if (!leaflet) return
  const size = leaflet.getSize()
  const offset = isPhone.value ? (PHONE_NAV_PX + SHEET_HALF_PX - PHONE_TOP_PX) / 2 : 0
  const point = leaflet.containerPointToLatLng([size.x / 2, size.y / 2 - offset])
  viewCenter.value = { lat: point.lat, lon: point.lng }
}

/** Centrul de cerut hărții ca punctul să apară deasupra panoului, nu sub el. */
function aboveSheet(lat: number, lon: number, atZoom: number): [number, number] {
  const leaflet = map.value?.leafletObject
  if (!leaflet || !nearbySheetVisible.value) return [lat, lon]
  const covered = sheetSnap.value === 'collapsed' ? SHEET_COLLAPSED_PX : SHEET_HALF_PX
  const point = leaflet.project([lat, lon], atZoom)
  point.y += (PHONE_NAV_PX + covered - PHONE_TOP_PX) / 2
  const target = leaflet.unproject(point, atZoom)
  return [target.lat, target.lng]
}

// Metodă pentru a centra harta pe o anumită locație

const centerMap = (lat: number, lon: number, newZoom: number = 15) => {

  selection.stopFollowing()

  const target = aboveSheet(lat, lon, newZoom)

  center.value = target

  zoom.value = newZoom

  pendingMapCenter.value = target
  pendingMapZoom.value = newZoom

  if (map.value?.leafletObject) {
    map.value.leafletObject.setView(target, newZoom, { animate: true })
    pendingMapCenter.value = null
  }

}

// ========== PIN ACTIONS ==========

const pinNavigateHere = () => {
  if (!pinnedLocation.value) return
  const dest = { lat: pinnedLocation.value.lat, lon: pinnedLocation.value.lon, name: pinnedLocation.value.name }
  pinnedLocation.value = null
  emit('pinSetDestination', dest)
}

const pinSearchFrom = () => {
  if (!pinnedLocation.value) return
  const loc = { lat: pinnedLocation.value.lat, lon: pinnedLocation.value.lon, name: pinnedLocation.value.name }
  pinnedLocation.value = null
  emit('pinSetOrigin', loc)
}

const pinAddFavorite = async () => {
  if (!pinnedLocation.value) return
  if (!isAuthenticated.value) {
    showToast(t('loginRequired'), 'error')
    return
  }
  const result = await addFavorite({
    name: pinnedLocation.value.name,
    address: pinnedLocation.value.name,
    lat: pinnedLocation.value.lat,
    lon: pinnedLocation.value.lon,
    type: 'custom',
    icon: 'pin'
  })
  if (result) {
    showToast(t('addedToFavorites'), 'success')
  }
  pinnedLocation.value = null
}

const pinClose = () => {
  pinnedLocation.value = null
}

// Handler pentru locația găsită de LocationButton
const handleLocationFound = (lat: number, lon: number) => {
  userLocation.value = { lat, lon }
  // Pe telefon stațiile apropiate sunt deja în panoul de jos, deci rămânem puțin mai depărtați
  const locationZoom = isPhone.value ? 16 : 18
  centerMap(lat, lon, locationZoom)

  // Reaplică centrul după ce markerul și layout-ul sunt actualizate.
  nextTick(() => {
    window.setTimeout(() => {
      centerMap(lat, lon, locationZoom)
    }, 200)
  })

  // Activează automat panelul cu stații apropiate
  if (!isPhone.value) showNearbyStations.value = true
}

/** O locație aflată fără să fie cerută mută harta doar dacă nu strică ce privește utilizatorul. */
const applySilentLocation = (lat: number, lon: number) => {
  userLocation.value = { lat, lon }
  const inSibiu = haversineKm(lat, lon, 45.797, 24.1523) < 15
  const busy = pinnedLocation.value || selectedAddress.value || props.selectedRouteId != null || props.tripPlan
  if (inSibiu && !busy) centerMap(lat, lon, 16)
}

const { locating, problem: locationProblem, locate, locateIfAllowed } =
  useHomeLocation(handleLocationFound, applySilentLocation)
onMounted(() => {
  if (isPhone.value) void locateIfAllowed()
})

// Handler pentru stația selectată din EnhancedSearch
const handleStationSelected = (station: Station) => {
  pinnedLocation.value = null
  sheetSnap.value = 'collapsed'
  centerMap(station.latitude, station.longitude, 16)
}

const handleStationNotificationRequested = async (station: Station) => {
  centerMap(station.latitude, station.longitude, 17)
  showNearbyStations.value = true
  await handleNotificationToggle({ stationId: station.id })
}

// Handler pentru adresa selectată
const handleAddressSelected = (location: { lat: number; lon: number; name: string }) => {
  selectedAddress.value = location
  sheetSnap.value = 'collapsed'
  pinnedLocation.value = null
  centerMap(location.lat, location.lon, 15)
}

const showAddressLocation = (location: { lat: number; lon: number; name: string }) => {
  sheetSnap.value = 'collapsed'
  pinnedLocation.value = { lat: location.lat, lon: location.lon, name: location.name }
  centerMap(location.lat, location.lon, 17)
}

// Planul ales în planificatorul din Sidebar
watch(() => props.tripPlan, plan => {
  if (plan) void tripView.drawPlan(plan)
}, { deep: true })

// Set trip mode
const setTripMode = (enabled: boolean) => {
  tripMode.value = enabled
}

const showNotificationFeedback = (
  message: string,
  type: 'success' | 'error' | 'info' = 'info'
) => {
  notificationFeedback.value = { message, type }

  if (notificationFeedbackTimeout) {
    clearTimeout(notificationFeedbackTimeout)
  }

  notificationFeedbackTimeout = window.setTimeout(() => {
    notificationFeedback.value = null
    notificationFeedbackTimeout = null
  }, 4200)
}

// Handle route search request from EnhancedSearch
const handleRouteSearchRequested = async (
  origin: { lat: number; lon: number; name: string },
  destination: { lat: number; lon: number; name: string }
) => {
  
  // fără numele originii: călătoria pornește de la un punct
  await handleMultimodalRouteRequested(
    { lat: origin.lat, lon: origin.lon },
    destination
  )
}

// Expunem metoda pentru a putea fi apelată din componenta părinte
defineExpose({
  centerMap,
  showAddressLocation,
  setTripMode,
  setSidebarOpen: (open: boolean) => { showSidebar.value = open },
  invalidateSize: () => {
    // Forțează recalcularea dimensiunii hărții
    // map.value este componenta <l-map>, leafletObject este instanța Leaflet reală
    if (map.value && map.value.leafletObject) {
      map.value.leafletObject.invalidateSize()
    }
  }
})

// Handler pentru notificări
const handleNotificationToggle = async (payload: { stationId: number; routeId?: number }) => {
  const { stationId, routeId } = payload

  try {
    const notificationSettings = getNotificationSettings()
    const routeMatches = (routeId ?? null) === (notificationSettings.routeId ?? null)
    
    if (notificationSettings.enabled && notificationSettings.stationId === stationId && routeMatches) {
      // Dezactivează notificările
      disableNotifications()
      showNotificationFeedback(t('notifActiveAllLines'), 'info')
    } else {
      if (!('Notification' in window)) {
        showNotificationFeedback(t('notifPermissionError'), 'error')
        return
      }

      const success = await enableNotifications(stationId, routeId)

      if (success) {
        showNotificationFeedback(
          routeId
            ? t('notifActiveForStation', '', { routeId: String(routeId) })
            : t('notifActiveAllLines'),
          'success'
        )
      } else {
        showNotificationFeedback(t('notifPermissionError'), 'error')
      }
    }
  } catch {
    showNotificationFeedback(t('notifGenericError'), 'error')
  }
}

// ETA pentru autobuzele care vin spre o stație (logica pură e în utils/liveBuses).
// Folosește toate autobuzele live, nu doar cele desenate pe hartă.
const getStationETAs = (stationId: number): StationEta[] => {
  const buses = liveBusesStore.buses
  const station = props.allStations?.find(s => s.id === stationId)
    ?? props.stations?.find(s => s.id === stationId)
  if (!station) return []

  const busLines = new Map(buses.map(b => [b.routeId, b.routeNumber]))
  return computeStationEtas(station, buses, {
    routeColors: routeColors.value,
    routeLabel: routeId => busLines.get(routeId) || String(routeId)
  })
}
</script>

<style scoped>
.map-container {
  height: 100dvh;
  width: 100%;
  position: relative;
  overflow: hidden;
  background: var(--map-ground);
}

/* Asigură-te că Leaflet își încarcă corect iconițele */
:deep(.leaflet-container) {
  font-family: var(--font-sans);
  height: 100% !important;
  width: 100% !important;
  background: var(--map-ground);
}

:deep(.leaflet-control-attribution) {
  background: color-mix(in srgb, var(--bg-primary) 82%, transparent);
  color: var(--text-secondary);
}

:deep(.leaflet-control-attribution a) {
  color: var(--accent-primary);
}

/* Pe telefon atribuirea stă deasupra barei de navigare și a panoului de jos */
.map-container--sheet-collapsed { --sheet-cover: 96px; }
.map-container--sheet-half { --sheet-cover: min(340px, calc(100dvh - 160px)); }

@media (max-width: 767px) {
  :deep(.leaflet-bottom) {
    bottom: calc(max(var(--nav-height), calc(59px + var(--safe-bottom))) + var(--sheet-cover, 0px));
  }
}

.sidebar-toggle-btn {
  position: fixed;
  top: 16px;
  left: 16px;
  z-index: 1100;
  background: var(--bg-primary);
  color: var(--text-primary);
  border: 1px solid var(--border-subtle);
  border-radius: var(--radius-md);
  width: 44px;
  height: 44px;
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
  box-shadow: var(--shadow-md);
  transition: var(--transition-colors);
}

.sidebar-toggle-btn:hover {
  background: var(--bg-tertiary);
}

.sidebar-toggle-btn:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus), var(--shadow-md);
}

/* Toast Notifications */
.toast-notification {
  position: fixed;
  top: 80px;
  left: 50%;
  transform: translateX(-50%);
  width: max-content;
  max-width: calc(100vw - 32px);
  padding: 12px 20px;
  border-radius: var(--radius-md);
  font-size: 15px;
  font-weight: var(--fw-semibold);
  z-index: 9999;
  box-shadow: var(--shadow-lg);
  pointer-events: none;
  background: var(--bg-inverse);
  color: var(--text-inverse);
}

.toast--success { background: var(--color-success); color: #fff; }
.toast--error { background: var(--color-danger); color: #fff; }
.toast--info { background: var(--bg-inverse); color: var(--text-inverse); }

.toast-enter-active, .toast-leave-active {
  transition: opacity 0.3s, transform 0.3s;
}
.toast-enter-from, .toast-leave-to {
  opacity: 0;
  transform: translate(-50%, -20px);
}

/* Confirmarea alertelor de sosire */
.notification-feedback {
  position: fixed;
  top: 80px;
  left: 50%;
  transform: translateX(-50%);
  z-index: 1400;
  width: max-content;
  max-width: calc(100vw - 32px);
  padding: 10px 16px;
  border-radius: var(--radius-md);
  font-size: 13px;
  font-weight: var(--fw-semibold);
  box-shadow: var(--shadow-lg);
  border: 1px solid currentColor;
}

.notification-feedback.success {
  background: var(--color-success-soft);
  color: var(--color-success);
}

.notification-feedback.error {
  background: var(--color-danger-soft);
  color: var(--color-danger);
}

.notification-feedback.info {
  background: var(--color-info-soft);
  color: var(--color-info);
}
</style>
