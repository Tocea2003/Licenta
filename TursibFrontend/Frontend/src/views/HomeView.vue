<script setup lang="ts">
import { computed, ref, onMounted, watch, nextTick } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import Sidebar from '../components/Sidebar.vue'
import MapView from '../components/MapView.vue'
import BottomNav from '@/components/BottomNav.vue'
import { PHONE_QUERY, useMediaQuery } from '@/composables/useMediaQuery'
import apiService, { type Station } from '../services/apiService'
import { expectList, withTimeout } from '@/components/sidebar/requests'
import type { PlanResult } from '../components/Sidebar.vue'

const selectedStations = ref<Station[]>([])
const selectedRouteId = ref<number | null>(null)
const allStations = ref<Station[]>([])
const sidebarVisible = ref(window.innerWidth >= 768)
const activeTripPlan = ref<PlanResult | null>(null)
const mapRef = ref<any>(null)
const sidebarRef = ref<any>(null)

const vueRoute = useRoute()
const router = useRouter()

// Pe ecrane late, paginile secundare (bilete, stație…) stau în coloana panoului, lângă hartă
const isPhone = useMediaQuery(PHONE_QUERY)
const pageInColumn = computed(() => !isPhone.value && vueRoute.path !== '/')
const columnOpen = computed(() => sidebarVisible.value || pageInColumn.value)

const openPlanner = () => {
  sidebarVisible.value = true
  nextTick(() => {
    sidebarRef.value?.openPlanTab()
  })
}

// „Plecări” e tabul de orar al panoului
const openDepartures = () => {
  sidebarVisible.value = true
  nextTick(() => {
    sidebarRef.value?.openScheduleTab()
  })
}

watch(() => vueRoute.query.tab, (tab) => {
  if (tab !== 'plan' && tab !== 'departures') return
  if (tab === 'plan') openPlanner()
  else openDepartures()
  nextTick(() => router.replace({ query: {} }))
}, { immediate: true })

watch(() => vueRoute.query, (query) => {
  if (query.lat && query.lon) {
    const lat = parseFloat(query.lat as string)
    const lon = parseFloat(query.lon as string)
    const zoom = query.zoom ? parseInt(query.zoom as string) : 17
    if (!isNaN(lat) && !isNaN(lon)) {
      nextTick(() => {
        if (mapRef.value?.showAddressLocation) {
          mapRef.value.showAddressLocation({ lat, lon, name: (query.label as string) || '' })
        } else if (mapRef.value?.centerMap) {
          mapRef.value.centerMap(lat, lon, zoom)
        }
        router.replace({ query: {} })
      })
    }
  }
})

// Mapare culori pentru fiecare traseu
const routeColors: Record<number, string> = {
  1: '#FF0000',  // Linia 1 - Roșu
  2: '#0000FF',  // Linia 11 - Albastru
  3: '#00AA00'   // Linia 2 - Verde
}

const stationsStatus = ref<'loading' | 'ready' | 'error'>('loading')
let stationsInFlight = false

const loadAllStations = async () => {
  if (stationsInFlight) return
  stationsInFlight = true
  stationsStatus.value = 'loading'
  try {
    allStations.value = expectList(await withTimeout(apiService.getStations()))
    stationsStatus.value = 'ready'
  } catch {
    stationsStatus.value = 'error'
  } finally {
    stationsInFlight = false
  }
}

const handleRouteSelected = (routeId: number, stations: Station[]) => {
  selectedStations.value = stations
  selectedRouteId.value = routeId || null

  if (stations.length > 0 && mapRef.value && typeof mapRef.value.centerMap === 'function') {
    const firstStation = stations[0]
    if (!firstStation) return
    mapRef.value.centerMap(firstStation.latitude, firstStation.longitude, 14)
  }
}

const handlePlanSelected = (plan: PlanResult) => {
  activeTripPlan.value = plan
}

const handleLocationSelected = (location: { lat: number; lon: number; name: string }) => {
  if (mapRef.value && typeof mapRef.value.showAddressLocation === 'function') {
    mapRef.value.showAddressLocation(location)
    return
  }

  if (mapRef.value && typeof mapRef.value.centerMap === 'function') {
    mapRef.value.centerMap(location.lat, location.lon, 17)
  }
}

const handlePinSetOrigin = (location: { lat: number; lon: number; name: string }) => {
  sidebarVisible.value = true
  nextTick(() => {
    sidebarRef.value?.setPlanOrigin(location)
  })
}

const handlePinSetDestination = (location: { lat: number; lon: number; name: string }) => {
  sidebarVisible.value = true
  nextTick(() => {
    sidebarRef.value?.setPlanDestination(location)
  })
}

// Handler pentru toggle sidebar
const handleSidebarToggle = (visible: boolean) => {
  sidebarVisible.value = visible
}

const closeSidebarOnMobile = () => {
  if (window.innerWidth < 768) {
    sidebarVisible.value = false
  }
}

// Watch pentru schimbări în vizibilitatea sidebar-ului
watch(sidebarVisible, (visible) => {
  // Butonul de pe hartă trebuie să știe și când panoul e deschis/închis de aici
  mapRef.value?.setSidebarOpen?.(visible)
})

watch(columnOpen, () => {
  // Single call after the sidebar CSS transition ends (~350ms)
  setTimeout(() => {
    if (mapRef.value && typeof mapRef.value.invalidateSize === 'function') {
      mapRef.value.invalidateSize()
    }
  }, 350)
})

// Ce folosește bara de sus (App.vue)
const activeTab = computed<string>(() => sidebarRef.value?.activeTab ?? 'plan')

const showLine = (routeId: number) => {
  sidebarVisible.value = true
  nextTick(() => {
    sidebarRef.value?.openRoute(routeId)
  })
}

defineExpose({
  activeTab,
  stations: allStations,
  stationsStatus,
  retryStations: loadAllStations,
  showAddress: handleLocationSelected,
  showLine
})

onMounted(() => {
  loadAllStations()
})
</script>

<template>
  <div class="app-container" :class="{ 'app-container--page': pageInColumn }">
    <!-- Overlay pentru închiderea sidebar-ului pe mobile -->
    <div
      v-if="sidebarVisible"
      class="mobile-overlay"
      @click="closeSidebarOnMobile"
    />

    <!-- Sidebar cu trasee și stații -->
    <Sidebar
      ref="sidebarRef"
      class="sidebar"
      :class="{ 'sidebar-hidden': !columnOpen, 'sidebar-visible': columnOpen }"
      :all-stations="allStations"
      :stations-status="stationsStatus"
      :inert="!columnOpen || pageInColumn"
      @retry-stations="loadAllStations"
      @close="closeSidebarOnMobile"
      @route-selected="handleRouteSelected"
      @plan-selected="handlePlanSelected"
      @location-selected="handleLocationSelected"
    />

    <!-- Harta ocupă restul ecranului -->
    <div class="map-wrapper">
      <MapView
        ref="mapRef"
        :stations="selectedStations"
        :all-stations="allStations"
        :stations-status="stationsStatus"
        @open-planner="openPlanner"
        @retry-stations="loadAllStations"
        :route-color="selectedRouteId ? routeColors[selectedRouteId] : '#2563eb'"
        :selected-route-id="selectedRouteId"
        :trip-plan="activeTripPlan"
        @route-selected="handleRouteSelected"
        @sidebar-toggle="handleSidebarToggle"
        @pin-set-origin="handlePinSetOrigin"
        @pin-set-destination="handlePinSetDestination"
      />
    </div>

    <!-- Bottom Navigation -->
    <BottomNav />
  </div>
</template>

<style scoped>
/* Container (folosit pentru layout) */
.app-container {
  position: relative;
  height: 100dvh;
  width: 100%;
  display: flex;
  overflow: hidden;
  background: var(--bg-secondary);
}

/* Panoul planificatorului, lipit de marginea stângă (design Semnal) */
.sidebar {
  flex-shrink: 0;
  width: 380px;
  height: 100dvh;
  z-index: 100;
  transition: width 0.3s cubic-bezier(0.4, 0, 0.2, 1), transform 0.3s cubic-bezier(0.4, 0, 0.2, 1);
  position: relative;
}

.sidebar.sidebar-hidden {
  width: 0;
  min-width: 0;
  box-shadow: none;
  overflow: hidden;
}

/* Overlay - ascuns pe desktop */
.mobile-overlay {
  display: none;
}

/* Map Wrapper */
.map-wrapper {
  flex: 1;
  height: 100dvh;
  position: relative;
  min-width: 0;
  overflow: hidden;
}

/* Desktop - adaugă padding bottom pentru bottom nav */
@media (min-width: 769px) {
  .app-container {
    padding-bottom: 0;
  }
}

/* Ecran lat: sub bara de sus din App.vue, cu panoul de 420px */
@media (min-width: 768px) {
  /* înălțimea vine din `top`/`bottom` ale fundalului fix */
  .app-container {
    height: auto;
  }

  .app-container > .sidebar,
  .app-container > .map-wrapper {
    height: auto;
  }

  .app-container > .sidebar {
    width: var(--shell-panel-width, 420px);
  }

  .app-container > .sidebar.sidebar-hidden {
    width: 0;
  }

  /* `contain` face din hartă reperul elementelor `position: fixed` din MapView,
     altfel butoanele ei ar ajunge peste bara de sus și peste panou */
  .map-wrapper {
    contain: layout;
  }

  .map-wrapper :deep(.map-container) {
    height: 100%;
  }

  /* Căutarea, limba și tema sunt în bara de sus */
  .map-wrapper :deep(.enhanced-search-container) {
    display: none;
  }

  /* regulă separată: un browser fără `:has` o ignoră doar pe aceasta */
  .map-wrapper :deep(.map-controls .control-group:has(.more-wrapper) > .control-btn--text),
  .map-wrapper :deep(.map-controls .control-group:has(.more-wrapper) > .control-btn--text + .control-btn) {
    display: none;
  }

  /* Panourile plutitoare de pe hartă se măsoară după hartă, nu după toată fereastra */
  .map-wrapper :deep(.trip-history-panel),
  .map-wrapper :deep(.alternatives-panel),
  .map-wrapper :deep(.nearby-panel) {
    max-height: calc(100% - 100px);
    max-width: calc(100% - 88px);
  }

  /* Cu o pagină deschisă în coloană, butonul de ascundere a panoului n-are ce ascunde */
  .app-container--page .map-wrapper :deep(.sidebar-toggle-btn) {
    display: none;
  }
}

@media (min-width: 768px) and (prefers-reduced-motion: reduce) {
  .app-container > .sidebar {
    transition: none;
  }
}

/* Mobile styles - ascunde sidebar, afișează bottom nav */
@media (max-width: 767px) {
  .sidebar {
    position: fixed;
    left: 0;
    top: 0;
    margin: 0;
    height: 100dvh;
    border-radius: 0;
    width: min(400px, 92vw);
    z-index: 1001;
    transform: translateX(-100%);
  }
  
  .sidebar.sidebar-visible {
    transform: translateX(0);
  }
  
  .map-wrapper {
    width: 100%;
    padding-bottom: 70px; /* Space pentru bottom nav */
  }
  
  /* Overlay când sidebar e deschis pe mobile */
  .mobile-overlay {
    display: block;
    position: fixed;
    inset: 0;
    background: var(--bg-overlay);
    z-index: 1150;
    animation: fadeIn 0.3s ease;
  }

  @keyframes fadeIn {
    from { opacity: 0; }
    to { opacity: 1; }
  }

  .sidebar {
    z-index: 1200;
  }
}
</style>
