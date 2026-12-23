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
      @zoom-in="zoomIn"
      @zoom-out="zoomOut"
      @menu="handleMenuAction"
    />

    <MapNotices :toast="toast" :feedback="notificationFeedback" />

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
      @select-trip="tripSearch.searchFromHistory"
      @select-route="tripSearch.select"
      @walking-route="setDirectionsPath"
      @snapped-coordinates="setSnapped"
    >
      <!-- Panel pentru stații apropiate (înlocuiește markerele Leaflet) -->
      <NearbyStationsPanel
        :visible="showNearbyStations"
        :stations="nearbyStations"
        :active-notification-station-id="getNotificationSettings().enabled ? getNotificationSettings().stationId : null"
        :active-notification-route-id="getNotificationSettings().enabled ? getNotificationSettings().routeId : null"
        :get-station-e-t-as="arrivalsFor"
        :live-available="hasLivePositions"
        @close="showNearbyStations = false"
        @toggleNotification="toggleNotification"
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
        @navigate-here="navigateToPin"
        @depart-from-here="departFromPin"
        @add-favorite="addPinToFavorites"
        @close-pin="closePin"
      />

      <!-- Stațiile traseului ales, cu sosirile live în popup -->
      <RouteStops
        :stations="stations"
        :color="effectiveRouteColor"
        :live="hasLivePositions"
        :get-arrivals="arrivalsFor"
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

      <!-- Autobuzele LIVE sunt desenate imperativ (useBusLayer), pentru animație lină -->
    </l-map>
  </div>
</template>

<script setup lang="ts">
// Harta principală. Aici doar legăm părțile: camera, datele live, călătoria desenată și
// panourile; logica fiecăreia e în composables/, iar markup-ul în components/map/.
import { computed, nextTick, onActivated, onMounted, onUnmounted, ref, shallowRef, toRef, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { LMap, LTileLayer } from '@vue-leaflet/vue-leaflet'
import L from 'leaflet'
import { PanelLeftClose, PanelLeftOpen } from 'lucide-vue-next'

import MapControls from './map/MapControls.vue'
import MapStatusDock from './map/MapStatusDock.vue'
import MapNotices from './map/MapNotices.vue'
import MapPins from './map/MapPins.vue'
import RouteStops from './map/RouteStops.vue'
import TripLayers from './map/TripLayers.vue'
import TripPanels from './map/TripPanels.vue'
import AccountButton from './map/AccountButton.vue'
import LineFilterChips from './map/LineFilterChips.vue'
import NearbySheet from './map/NearbySheet.vue'
import BusCard from './map/BusCard.vue'
import EnhancedSearch from './EnhancedSearch.vue'
import NearbyStationsPanel from './NearbyStationsPanel.vue'
import type { PlanResult } from './Sidebar.vue'
import type { Station } from '@/services/apiService'
import { useArrivalAlerts } from '@/composables/useArrivalAlerts'
import { useBusCard } from '@/composables/useBusCard'
import { useBusLayer } from '@/composables/useBusLayer'
import { useBusSelection } from '@/composables/useBusSelection'
import { useDarkMode } from '@/composables/useDarkMode'
import { useLanguage } from '@/composables/useLanguage'
import { useMapAccount } from '@/composables/useMapAccount'
import { useMapCamera } from '@/composables/useMapCamera'
import { useMapLiveStatus } from '@/composables/useMapLiveStatus'
import { useMapLocation } from '@/composables/useMapLocation'
import { useMapNotices } from '@/composables/useMapNotices'
import { useMapPins } from '@/composables/useMapPins'
import { usePhoneHome } from '@/composables/usePhoneHome'
import { useRouteCatalog } from '@/composables/useRouteCatalog'
import { useRouteLayer } from '@/composables/useRouteLayer'
import { useTimetableBuses } from '@/composables/useTimetableBuses'
import { useTripSearch } from '@/composables/useTripSearch'
import { useTripView } from '@/composables/useTripView'
import { useLiveBusesStore } from '@/stores/liveBuses'
import { filterBuses } from '@/utils/busFilter'
import { busesForMap } from '@/utils/mapBuses'
import { nearestStations } from '@/utils/mapStations'
import { routeFitPadding } from '@/utils/phoneLayout'
import '@/assets/map-leaflet.css'

interface Props {
  /** stațiile liniei alese */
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
  routeColor: '#2563eb',
  selectedRouteId: null,
  tripPlan: null,
  stationsStatus: 'ready'
})

const emit = defineEmits<{
  routeSelected: [routeId: number, stations: Station[]]
  sidebarToggle: [visible: boolean]
  pinSetOrigin: [location: { lat: number; lon: number; name: string }]
  pinSetDestination: [location: { lat: number; lon: number; name: string }]
  openPlanner: []
  retryStations: []
}>()

const router = useRouter()
const { isDarkMode, toggleDarkMode } = useDarkMode()
const { currentLanguage, toggleLanguage, t } = useLanguage()

const selectedRouteId = () => props.selectedRouteId ?? null
const allStationsRef = toRef(() => props.allStations)

/** componenta <l-map> */
const map = shallowRef<{ leafletObject?: L.Map } | null>(null)
const busCardRef = ref<InstanceType<typeof BusCard> | null>(null)
const isReady = ref(false)
const showSidebar = ref(window.innerWidth >= 768)
const tripMode = ref(false)
const showAllBuses = ref(false)
const showNearbyStations = ref(false)

// Ordinea contează: watch-urile din composables citesc imediat ce e declarat mai sus.
const { toast, feedback: notificationFeedback, showToast, showFeedback } = useMapNotices()

const { isAuthenticated, currentUser, isAdmin, handleMenuAction } = useMapAccount({
  onToggleHistory: () => { showTripHistory.value = !showTripHistory.value },
  onLoginRequired: () => showToast(t('loginRequired'), 'error')
})

// Autobuze live: o singură subscripție partajată (stores/liveBuses)
const liveBusesStore = useLiveBusesStore()
onMounted(() => liveBusesStore.subscribe())
onUnmounted(() => liveBusesStore.unsubscribe())

// Culorile și numerele liniilor; aceeași cerere verifică și serverul
const { routeColors, routeNumbers, apiState, checkApi, needsReload } =
  useRouteCatalog(() => props.allStations.length)
const reloadPage = () => window.location.reload()

// Ecranul principal de pe telefon
const {
  isPhone, lineFilter, sheetSnap, selectLineFilter, collapseSheet, filterContext,
  favoriteState, favoriteRouteIds, retryFavoriteLines
} = usePhoneHome({
  stations: allStationsRef,
  isAuthenticated,
  userLocation: () => userLocation.value,
  viewCenter: () => viewCenter.value,
  selectedRouteId
})

const camera = useMapCamera({
  component: map,
  isPhone,
  sheet: () => nearbySheetVisible.value ? sheetSnap.value : null,
  card: () => busCardRef.value?.$el as HTMLElement | undefined,
  beforeMove: () => selection.stopFollowing()
})
const { leaflet, center, zoom, viewCenter, centerMap, zoomIn, zoomOut, invalidateSize } = camera

// Autobuzul ales: evidențiat, urmărit până când utilizatorul trage harta
const selection = useBusSelection({
  map: leaflet,
  buses: () => liveBusesStore.buses,
  insets: camera.insets,
  onLost: () => showToast(t('liveBusGone'), 'info')
})

// Călătoria desenată (indicații, plan, variante) și căutarea de pe hartă
const tripView = useTripView({
  stations: () => props.allStations,
  fit: camera.fitTrip,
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
const { alternatives: alternativeRoutes, showAlternatives, showHistory: showTripHistory } = tripSearch

// Planul ales în planificatorul din Sidebar
watch(() => props.tripPlan, plan => {
  if (plan) void tripView.drawPlan(plan)
}, { deep: true })

// Panourile de călătorie au nevoie de tot ecranul
const nearbySheetVisible = computed(() =>
  isPhone.value && !showDirections.value && !showMultimodal.value && !showTransfer.value &&
  !showAlternatives.value && !showTripHistory.value && !showNearbyStations.value
)

const { userLocation, locating, locationProblem, locate, handleLocationFound } = useMapLocation({
  isPhone,
  centerMap,
  busy: () => !!(pinnedLocation.value || selectedAddress.value || selectedRouteId() != null || props.tripPlan),
  onShowNearby: () => { showNearbyStations.value = true }
})

const {
  pinnedLocation, selectedAddress, dropPin, closePin, navigateToPin, departFromPin, addPinToFavorites
} = useMapPins({
  isAuthenticated,
  notify: showToast,
  onDestination: place => emit('pinSetDestination', place),
  onOrigin: place => emit('pinSetOrigin', place),
  t
})

// Cele mai apropiate 10 stații de utilizator, cât nu e ales un traseu
const nearbyStations = computed(() =>
  showNearbyStations.value && props.stations.length === 0
    ? nearestStations(userLocation.value, props.allStations)
    : []
)

// Prospețimea datelor live și ceasurile hărții
const { now, secondNow, liveStatus, hasLivePositions, statusText } = useMapLiveStatus({
  store: liveBusesStore,
  selectedRouteId,
  routeNumbers,
  apiState,
  checkApi
})

// Autobuzele care primesc marker (vezi utils/mapBuses)
const liveBuses = computed(() => busesForMap(liveBusesStore.buses, {
  phone: isPhone.value,
  userLocation: userLocation.value,
  selectedRouteId: selectedRouteId(),
  showAll: showAllBuses.value,
  filter: lineFilter.value,
  context: filterContext,
  chosen: selection.bus.value
}))

watch(selectedRouteId, routeId => {
  if (routeId == null) return
  collapseSheet() // ca linia să se vadă
  if (selection.bus.value && selection.bus.value.routeId !== routeId) selection.deselect()
})

const selectBus = (id: string) => {
  pinnedLocation.value = null
  collapseSheet()
  selection.select(id)
}

// Cu tastatura: focusul intră în card, altfel rămâne pe markerul din spatele lui
const selectBusByKeyboard = (id: string) => {
  selectBus(id)
  void nextTick(() => (busCardRef.value?.$el as HTMLElement | undefined)?.querySelector('button')?.focus())
}

// Markerii autobuzelor live (Leaflet imperativ, pentru animație lină)
const busLayer = useBusLayer({
  map: () => map.value?.leafletObject,
  buses: liveBuses,
  selectedRouteId,
  selectedId: selection.selectedId,
  routeColors,
  now,
  showMultimodal: () => showMultimodal.value,
  showTransfer: () => showTransfer.value,
  showAlternatives: () => showAlternatives.value,
  onSelect: selectBus,
  onKeyboardSelect: selectBusByKeyboard,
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

// Traseul ales folosește culoarea reală a liniei, ca eticheta și autobuzele
const effectiveRouteColor = computed(() =>
  (props.selectedRouteId != null && routeColors.value[props.selectedRouteId]) || props.routeColor || '#2547c9'
)

const { path: routePath } = useRouteLayer({
  map: leaflet,
  stations: () => props.stations,
  routeId: selectedRouteId,
  color: () => effectiveRouteColor.value,
  visible: () => !showMultimodal.value,
  padding: () => routeFitPadding(isPhone.value),
  beforeFit: () => selection.stopFollowing()
})

// Închide traseul afișat: linia, stațiile și estomparea celorlalte autobuze
const closeRouteView = () => {
  routePath.value = []
  if (props.selectedRouteId != null) emit('routeSelected', 0, [])
}

const shownRoute = computed(() => {
  if (routePath.value.length === 0 || showMultimodal.value || showTransfer.value) return null
  const id = props.selectedRouteId
  return {
    label: id == null ? t('mapRoute') : routeNumbers.value[id] ?? String(id),
    color: effectiveRouteColor.value
  }
})

// Fără poziții live oferim estimări din orar, ca strat separat, oprit implicit
const timetable = useTimetableBuses({
  map: leaflet,
  color: routeId => routeColors.value[routeId] || '#5f6672',
  line: routeId => routeNumbers.value[routeId] ?? '?',
  filter: vehicles => isPhone.value ? filterBuses(vehicles, lineFilter.value, filterContext()) : vehicles,
  selectedRouteId,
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

const {
  getNotificationSettings, toggle: toggleNotification, arrivalsFor
} = useArrivalAlerts({
  buses: () => liveBusesStore.buses,
  allStations: () => props.allStations,
  routeStations: () => props.stations,
  routeColors: () => routeColors.value,
  notify: showFeedback,
  t
})

// ---- Alegerile din căutare ----
const handleStationSelected = (station: Station) => {
  pinnedLocation.value = null
  sheetSnap.value = 'collapsed'
  centerMap(station.latitude, station.longitude, 16)
}

const handleStationNotificationRequested = async (station: Station) => {
  centerMap(station.latitude, station.longitude, 17)
  showNearbyStations.value = true
  await toggleNotification({ stationId: station.id })
}

const handleAddressSelected = (location: { lat: number; lon: number; name: string }) => {
  selectedAddress.value = location
  sheetSnap.value = 'collapsed'
  pinnedLocation.value = null
  centerMap(location.lat, location.lon, 15)
}

const handleMultimodalRouteRequested = async (
  from: { lat: number; lon: number },
  to: { lat: number; lon: number; name: string }
) => {
  await tripSearch.search(from, to)
}

/** Ca mai sus, dar fără numele originii: călătoria pornește de la un punct. */
const handleRouteSearchRequested = (
  from: { lat: number; lon: number; name: string },
  to: { lat: number; lon: number; name: string }
) => handleMultimodalRouteRequested({ lat: from.lat, lon: from.lon }, to)

// ---- Harta ----
const mapOptions = {
  // butoanele de zoom sunt în coloana de comenzi (MapControls)
  zoomControl: false,
  attributionControl: true
}

const attribution = '&copy; <a href="https://www.openstreetmap.org/copyright">OpenStreetMap</a>'
// Tile-urile OpenStreetMap, estompate prin filtru CSS (vezi .map-tiles) ca să nu concureze
// cu liniile și autobuzele; pe dark filtrul le inversează.
const tileUrl = 'https://{s}.tile.openstreetmap.org/{z}/{x}/{y}.png'

const onMapReady = (instance: L.Map) => {
  camera.onReady(instance)
  instance.on('click', (event: L.LeafletMouseEvent) => {
    // cu un autobuz ales, prima apăsare pe hartă doar închide cardul
    if (selection.selectedId.value !== null) {
      selection.deselect()
      return
    }
    void dropPin(event.latlng.lat, event.latlng.lng)
  })
}

onMounted(() => {
  delete (L.Icon.Default.prototype as { _getIconUrl?: unknown })._getIconUrl
  L.Icon.Default.mergeOptions({
    iconRetinaUrl: 'https://unpkg.com/leaflet@1.9.4/dist/images/marker-icon-2x.png',
    iconUrl: 'https://unpkg.com/leaflet@1.9.4/dist/images/marker-icon.png',
    shadowUrl: 'https://unpkg.com/leaflet@1.9.4/dist/images/marker-shadow.png'
  })
  // Hartă ready imediat
  setTimeout(() => { isReady.value = true }, 50)
})

// La întoarcerea pe hartă (panoul se închide) Leaflet trebuie să-și recalculeze dimensiunea
onActivated(() => { void nextTick(invalidateSize) })
const currentRoute = useRoute()
watch(() => currentRoute.path, path => {
  if (path !== '/') return
  void nextTick(() => {
    if (!map.value?.leafletObject) return
    invalidateSize()
    busLayer.ensureAttached()
  })
})

// ---- Pentru HomeView ----
const showAddressLocation = (location: { lat: number; lon: number; name: string }) => {
  sheetSnap.value = 'collapsed'
  pinnedLocation.value = { lat: location.lat, lon: location.lon, name: location.name }
  centerMap(location.lat, location.lon, 17)
}

defineExpose({
  centerMap,
  showAddressLocation,
  setTripMode: (enabled: boolean) => { tripMode.value = enabled },
  setSidebarOpen: (open: boolean) => { showSidebar.value = open },
  invalidateSize
})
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
</style>
