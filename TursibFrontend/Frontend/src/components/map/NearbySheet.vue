<script setup lang="ts">
import { computed } from 'vue'
import BottomSheet from './BottomSheet.vue'
import LocationButton from '@/components/LocationButton.vue'
import { useLanguage } from '@/composables/useLanguage'
import { useNearbyDepartures } from '@/composables/useNearbyDepartures'
import type { FavoriteLinesState } from '@/composables/useFavoriteLines'
import type { LocationProblem } from '@/composables/useHomeLocation'
import type { Station } from '@/services/apiService'
import type { LineFilter } from '@/utils/busFilter'
import { localeFor } from '@/utils/locale'
import {
  departureLabel,
  formatDistance,
  NEARBY_RADIUS_M,
  nearbyStops,
  OUT_OF_NETWORK_M,
  walkMinutes,
} from '@/utils/nearby'
import type { SheetSnap } from '@/utils/sheetSnap'

const props = defineProps<{
  snap: SheetSnap
  stations: Station[]
  stationsStatus: 'loading' | 'ready' | 'error'
  userLocation: { lat: number; lon: number } | null
  mapCenter: { lat: number; lon: number }
  locating: boolean
  locationProblem: LocationProblem
  filter: LineFilter
  favoriteState: FavoriteLinesState
  favoriteRouteIds: ReadonlySet<number> | null
  routeColors: Record<number, string>
  routeNumbers: Record<number, string>
  /** avem poziții live de afișat */
  live: boolean
}>()

const emit = defineEmits<{
  'update:snap': [snap: SheetSnap]
  requestLocation: []
  locationFound: [lat: number, lon: number]
  retryStations: []
  retryFavorites: []
  signIn: []
}>()

const { t, currentLanguage } = useLanguage()

const aroundUser = computed(() => {
  if (!props.userLocation) return null
  const found = nearbyStops(props.stations, props.userLocation)
  return found[0] && found[0].distanceM <= OUT_OF_NETWORK_M ? found : null
})
const mode = computed(() => (aroundUser.value ? 'user' : 'center'))
const stops = computed(() => aroundUser.value ?? nearbyStops(props.stations, props.mapCenter))

const onlyRouteIds = computed(() => (props.filter === 'favorites' ? props.favoriteRouteIds : null))
const meta = computed(() => ({ routeColors: props.routeColors, routeNumbers: props.routeNumbers }))
const { rows, retry } = useNearbyDepartures(stops, meta, onlyRouteIds)

// La „Favorite” arătăm doar stațiile unde chiar opresc liniile favorite
const shownRows = computed(() =>
  onlyRouteIds.value ? rows.value.filter(row => row.status !== 'ready' || row.departures.length > 0) : rows.value,
)

const distance = (metres: number) => formatDistance(metres, localeFor(currentLanguage.value))

const summary = computed(() => {
  const count = shownRows.value.length
  if (count === 0) return ''
  const farthest = Math.max(...shownRows.value.map(row => row.distanceM))
  const radius = farthest <= NEARBY_RADIUS_M ? NEARBY_RADIUS_M : farthest
  return t(count === 1 ? 'homeStopsOne' : 'homeStopsMany', '', { count, distance: distance(radius) })
})

const rowMeta = (metres: number) =>
  mode.value === 'user'
    ? t('homeWalk', '', { distance: distance(metres), minutes: walkMinutes(metres) })
    : t('homeFromCenter', '', { distance: distance(metres) })

const locationNote = computed(() => {
  if (mode.value === 'user') return ''
  if (props.locating) return t('homeLocating')
  if (props.userLocation) return t('homeFarLocation')
  if (props.locationProblem === 'denied') return t('homeDeniedLocation')
  return t('homeNoLocation')
})
const canAskLocation = computed(() => !props.locating && !props.userLocation && props.locationProblem !== 'denied')

const favoriteNote = computed(() => {
  if (props.filter !== 'favorites') return ''
  switch (props.favoriteState) {
    case 'login': return t('homeFavoritesLogin')
    case 'loading': return t('homeFavoritesLoading')
    case 'none': return t('homeNoFavorites')
    case 'noLines': return t('homeFavoritesNone')
    case 'error': return t('homeFavoritesError')
    default:
      return shownRows.value.length === 0 && rows.value.length > 0 ? t('homeFavoritesEmptyHere') : ''
  }
})
// Când filtrul nu are linii, lista de stații ar fi doar zgomot
const favoritesBlocked = computed(
  () => props.filter === 'favorites' && ['login', 'none', 'noLines'].includes(props.favoriteState),
)
</script>

<template>
  <BottomSheet
    class="nearby-sheet"
    :snap="snap"
    :label="t('homeSheetLabel')"
    :expand-label="t('homeSheetExpand')"
    :collapse-label="t('homeSheetCollapse')"
    @update:snap="emit('update:snap', $event)"
  >
    <template #floating>
      <LocationButton @location-found="(lat: number, lon: number) => emit('locationFound', lat, lon)" />
    </template>

    <template #header>
      <div class="nearby-title">
        <h2>{{ mode === 'user' ? t('homeNearYou') : t('homeNearCenter') }}</h2>
        <span v-if="summary" class="nearby-title__summary">{{ summary }}</span>
      </div>
    </template>

    <p v-if="favoriteNote" class="nearby-note" role="status">
      <span>{{ favoriteNote }}</span>
      <button v-if="favoriteState === 'login'" type="button" class="nearby-note__btn" @click="emit('signIn')">
        {{ t('loginButton') }}
      </button>
      <button v-else-if="favoriteState === 'error'" type="button" class="nearby-note__btn" @click="emit('retryFavorites')">
        {{ t('retry') }}
      </button>
    </p>

    <div v-if="stationsStatus === 'error' && stations.length === 0" class="nearby-state" role="alert">
      <p>{{ t('homeStopsError') }}</p>
      <button type="button" class="nearby-note__btn" @click="emit('retryStations')">{{ t('retry') }}</button>
    </div>
    <div v-else-if="stationsStatus === 'loading' && stations.length === 0" class="nearby-state" role="status">
      <p>{{ t('homeLoadingStops') }}</p>
      <span v-for="n in 2" :key="n" class="nearby-skeleton" aria-hidden="true"></span>
    </div>
    <div v-else-if="stations.length === 0" class="nearby-state" role="status">
      <p>{{ t('homeNoStops') }}</p>
    </div>
    <template v-else>
      <p v-if="locationNote" class="nearby-note">
        <span>{{ locationNote }}</span>
        <button v-if="canAskLocation" type="button" class="nearby-note__btn" @click="emit('requestLocation')">
          {{ t('homeUseLocation') }}
        </button>
      </p>

      <ul v-if="!favoritesBlocked" class="nearby-list">
        <li v-for="row in shownRows" :key="row.station.id" class="nearby-stop">
          <router-link :to="`/station/${row.station.id}`" class="nearby-stop__head">
            <span class="nearby-stop__name">{{ row.station.name }}</span>
            <span class="nearby-stop__meta">{{ rowMeta(row.distanceM) }}</span>
          </router-link>

          <ul v-if="row.departures.length" class="nearby-chips">
            <li v-for="departure in row.departures" :key="departure.routeId" class="nearby-chip">
              <span class="line-pill" :style="{ background: departure.color }">{{ departure.routeNumber }}</span>
              {{ departureLabel(departure) }}
              <template v-if="departure.live">
                <span class="nearby-dot" aria-hidden="true"></span>
                <span class="sr-only">{{ t('homeLiveTime') }}</span>
              </template>
            </li>
          </ul>
          <p v-else-if="row.status === 'loading'" class="nearby-stop__state">{{ t('homeLoadingTimes') }}</p>
          <p v-else-if="row.status === 'error'" class="nearby-stop__state">
            {{ t('homeTimesError') }}
            <button type="button" class="nearby-note__btn" @click="retry">{{ t('retry') }}</button>
          </p>
          <p v-else class="nearby-stop__state">{{ t('homeNoDepartures') }}</p>
        </li>
      </ul>
    </template>

    <template #footer>
      <p class="nearby-legend">
        <span v-if="live" class="nearby-dot" aria-hidden="true"></span>
        {{ live ? t('homeLegendLive') : t('homeLegendScheduled') }}
      </p>
    </template>
  </BottomSheet>
</template>

<style scoped>
.nearby-title {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 12px;
  padding: 6px 20px 10px;
}
.nearby-title h2 {
  margin: 0;
  font-family: var(--font-display);
  font-size: 20px;
  font-weight: var(--fw-bold);
  line-height: 1.25;
}
.nearby-title__summary {
  color: var(--text-secondary);
  font-size: 13px;
  white-space: nowrap;
}

.nearby-note {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 4px 12px;
  margin: 0;
  padding: 0 20px 8px;
  color: var(--text-secondary);
  font-size: 13px;
}
.nearby-note__btn {
  min-height: 44px;
  padding: 0;
  border: none;
  background: none;
  color: var(--accent-primary);
  font: inherit;
  font-size: 14px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.nearby-state {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 8px;
  padding: 0 20px 8px;
  font-size: 14px;
}
.nearby-state p { margin: 0; }
.nearby-skeleton {
  width: 100%;
  height: 40px;
  border-radius: 8px;
  background: var(--bg-secondary);
}

.nearby-list,
.nearby-chips {
  margin: 0;
  padding: 0;
  list-style: none;
}
.nearby-list { padding: 0 20px; }

.nearby-stop {
  padding-bottom: 12px;
  border-top: 1px solid var(--border-subtle);
}

.nearby-stop__head {
  display: flex;
  align-items: baseline;
  justify-content: space-between;
  gap: 12px;
  min-height: 44px;
  padding: 12px 0 8px;
  color: var(--text-primary);
  text-decoration: none;
}
.nearby-stop__head:hover { text-decoration: none; }
.nearby-stop__head:focus-visible {
  outline: none;
  border-radius: 8px;
  box-shadow: var(--ring-focus);
}
.nearby-stop__name {
  min-width: 0;
  overflow: hidden;
  font-size: 16px;
  font-weight: var(--fw-bold);
  white-space: nowrap;
  text-overflow: ellipsis;
}
.nearby-stop__meta {
  color: var(--text-secondary);
  font-size: 13px;
  white-space: nowrap;
}
.nearby-stop__state {
  margin: 0;
  color: var(--text-secondary);
  font-size: 13px;
}

.nearby-chips {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}
.nearby-chip {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 4px 8px 4px 4px;
  border-radius: 8px;
  background: var(--bg-secondary);
  font-size: 14px;
  font-weight: var(--fw-bold);
}
.nearby-chip .line-pill {
  min-width: 24px;
  height: 22px;
  padding: 0 6px;
  border-radius: 5px;
  font-size: 13px;
}

.nearby-dot {
  width: 6px;
  height: 6px;
  flex-shrink: 0;
  border-radius: 50%;
  background: var(--live);
}

.nearby-legend {
  display: flex;
  flex-shrink: 0;
  align-items: center;
  gap: 6px;
  margin: 0;
  padding: 6px 20px 8px;
  color: var(--text-secondary);
  font-size: 12px;
}

.sr-only {
  position: absolute;
  width: 1px;
  height: 1px;
  overflow: hidden;
  clip: rect(0 0 0 0);
  white-space: nowrap;
}

.nearby-sheet :deep(.location-button) {
  width: 48px;
  height: 48px;
  border-radius: 14px;
  box-shadow: 0 4px 12px rgba(22, 24, 29, 0.16);
}
.nearby-sheet :deep(.location-button svg) {
  width: 22px;
  height: 22px;
}
</style>
