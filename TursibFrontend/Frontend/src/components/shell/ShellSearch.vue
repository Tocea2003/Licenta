<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, useTemplateRef, watch, type Component } from 'vue'
import { Briefcase, Bus, History, Home, MapPin, Search, Star, X } from 'lucide-vue-next'
import apiService, { type Route, type Station } from '@/services/apiService'
import { searchAddresses, type GeocodingResult } from '@/services/geocodingService'
import { useLanguage } from '@/composables/useLanguage'
import { useFavorites } from '@/composables/useFavorites'
import { useRecentSearches, type RecentSearch } from '@/composables/useRecentSearches'
import { useStatistics } from '@/composables/useStatistics'
import { expectList } from '@/components/sidebar/requests'
import { normalizeSearch, searchByName } from '@/utils/searchText'
import { useDismiss } from './useDismiss'
import './shell.css'

export interface ShellPlace {
  lat: number
  lon: number
  name: string
}

const props = defineProps<{
  stations: Station[]
  stationsStatus: 'loading' | 'ready' | 'error'
}>()

const emit = defineEmits<{
  station: [station: Station]
  line: [routeId: number]
  place: [place: ShellPlace]
  retryStations: []
}>()

const { t } = useLanguage()
const { favorites } = useFavorites()
const { latestSearches, addRecentSearch, clearRecentSearches } = useRecentSearches()
const { incrementSearches, recordStationUsage } = useStatistics()

const query = ref('')
const open = ref(false)
const activeIndex = ref(0)
const root = useTemplateRef<HTMLElement>('root')
const input = useTemplateRef<HTMLInputElement>('input')
useDismiss(root, open)

// Liniile se cer abia la prima folosire a căutării
const routes = ref<Route[]>([])
let routesRequested = false
const loadRoutes = async () => {
  if (routesRequested) return
  routesRequested = true
  try {
    routes.value = expectList(await apiService.getRoutes())
  } catch {
    routesRequested = false // următorul focus reîncearcă
  }
}

// Adresele vin de la Nominatim, deci așteptăm o pauză din tastat
const ADDRESS_MIN_CHARS = 3
const addresses = ref<GeocodingResult[]>([])
const searching = ref(false)
let addressTimer: number | undefined
let addressRequest = 0

watch(query, value => {
  activeIndex.value = 0
  window.clearTimeout(addressTimer)
  const request = ++addressRequest
  addresses.value = []
  const needle = value.trim()
  searching.value = needle.length >= ADDRESS_MIN_CHARS
  if (!searching.value) return
  addressTimer = window.setTimeout(async () => {
    let found: GeocodingResult[] = []
    try {
      found = await searchAddresses(needle)
    } catch {
      found = []
    }
    if (request !== addressRequest) return
    addresses.value = found.slice(0, 5)
    searching.value = false
  }, 500)
})
onUnmounted(() => window.clearTimeout(addressTimer))

interface Option {
  key: string
  title: string
  sub?: string
  icon?: Component
  route?: Route
  select: () => void
}

const goToStation = (station: Station) => {
  incrementSearches()
  recordStationUsage(station.id)
  addRecentSearch({
    query: station.name,
    type: 'station',
    result: { name: station.name, lat: station.latitude, lon: station.longitude, stationId: station.id }
  })
  emit('station', station)
}

const goToPlace = (place: ShellPlace) => {
  incrementSearches()
  addRecentSearch({ query: place.name, type: 'address', result: place })
  emit('place', place)
}

const stationOption = (station: Station): Option => ({
  key: `station-${station.id}`,
  title: station.name,
  icon: Bus,
  select: () => goToStation(station)
})

const recentOption = (recent: RecentSearch): Option | null => {
  const { stationId, lat, lon, name } = recent.result
  const station = stationId ? props.stations.find(s => s.id === stationId) : undefined
  let select: () => void
  if (station) select = () => goToStation(station)
  else if (lat !== undefined && lon !== undefined) select = () => goToPlace({ lat, lon, name })
  else return null
  return { key: `recent-${recent.id}`, title: name, icon: station ? Bus : History, select }
}

/** Numărul exact de linie vine primul. */
const matchingRoutes = (needle: string): Route[] => routes.value
  .filter(route => normalizeSearch(route.routeNumber).startsWith(needle) || normalizeSearch(route.name).includes(needle))
  .sort((a, b) => Number(normalizeSearch(b.routeNumber) === needle) - Number(normalizeSearch(a.routeNumber) === needle))
  .slice(0, 4)

const groups = computed(() => {
  const needle = normalizeSearch(query.value)
  // Favoritele rămân în memorie după deconectare: nu le mai arătăm. `open` reface verificarea.
  const signedIn = open.value && !!localStorage.getItem('token')
  const list: { id: string; label: string; options: Option[] }[] = needle
    ? [
        {
          id: 'lines',
          label: t('shellLines'),
          options: matchingRoutes(needle).map(route => ({
            key: `route-${route.id}`,
            title: route.name,
            route,
            select: () => { incrementSearches(); emit('line', route.id) }
          }))
        },
        { id: 'stations', label: t('stationsSection'), options: searchByName(props.stations, query.value, 6).map(stationOption) },
        {
          id: 'addresses',
          label: t('addresses'),
          options: addresses.value.map((result, index) => ({
            key: `address-${index}`,
            title: result.displayName,
            sub: [result.addressDetails.suburb, result.addressDetails.city].filter(Boolean).join(', '),
            icon: MapPin,
            select: () => goToPlace({ lat: result.lat, lon: result.lon, name: result.displayName })
          }))
        }
      ]
    : [
        {
          id: 'favorites',
          label: t('favorites'),
          options: (signedIn ? favorites.value.slice(0, 3) : []).map(favorite => ({
            key: `favorite-${favorite.id}`,
            title: favorite.name,
            icon: favorite.type === 'home' ? Home : favorite.type === 'work' ? Briefcase : Star,
            select: () => goToPlace({ lat: favorite.lat, lon: favorite.lon, name: favorite.name })
          }))
        },
        {
          id: 'recent',
          label: t('recentSearches'),
          options: latestSearches.value.slice(0, 5).map(recentOption).filter((o): o is Option => o !== null)
        }
      ]
  return list.filter(group => group.options.length > 0)
})

const options = computed(() => groups.value.flatMap(group => group.options))
const activeKey = computed(() => options.value[activeIndex.value]?.key)
const optionId = (key: string) => `shell-option-${key}`

const stationsNote = computed(() => {
  if (!query.value.trim() || props.stations.length > 0) return ''
  return props.stationsStatus === 'loading' ? t('planLoadingStops') : t('mapStopsUnavailable')
})
const emptyNote = computed(() =>
  query.value.trim() && !options.value.length && !searching.value && !stationsNote.value ? t('noResultsFound') : '')
const panelVisible = computed(() =>
  open.value && (options.value.length > 0 || searching.value || !!stationsNote.value || !!emptyNote.value))

const choose = (option: Option) => {
  option.select()
  query.value = ''
  activeIndex.value = 0
  open.value = false
  input.value?.blur()
}

const openPanel = () => {
  open.value = true
  void loadRoutes()
}

const move = (step: number) => {
  open.value = true
  const count = options.value.length
  if (!count) return
  activeIndex.value = (activeIndex.value + step + count) % count
  const key = activeKey.value
  if (key) document.getElementById(optionId(key))?.scrollIntoView?.({ block: 'nearest' })
}

const onEnter = () => {
  const option = options.value[activeIndex.value]
  if (open.value && option) choose(option)
}

const clear = () => {
  query.value = ''
  input.value?.focus()
}

const onEscape = (event: KeyboardEvent) => {
  event.preventDefault() // nu închide și pagina din panou
  if (query.value) query.value = ''
  else {
    open.value = false
    input.value?.blur()
  }
}

// „/” sau Ctrl/⌘+K sar în căutare
const onShortcut = (event: KeyboardEvent) => {
  if (event.defaultPrevented) return
  const slash = event.key === '/' && !event.ctrlKey && !event.metaKey && !event.altKey
  const combo = (event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'k'
  if (!slash && !combo) return
  // focusul nu iese dintr-o fereastră modală deschisă (bilet, dialog, tur)
  if (document.querySelector('[aria-modal="true"]')) return
  const target = event.target as HTMLElement | null
  if (slash && target?.closest?.('input, textarea, select, [contenteditable="true"]')) return
  event.preventDefault()
  input.value?.focus()
}
onMounted(() => document.addEventListener('keydown', onShortcut))
onUnmounted(() => document.removeEventListener('keydown', onShortcut))
</script>

<template>
  <div ref="root" class="shell-search" role="search">
    <div class="shell-search__field">
      <Search :size="18" class="shell-search__icon" aria-hidden="true" />
      <input
        ref="input"
        v-model="query"
        type="text"
        role="combobox"
        class="shell-search__input"
        :placeholder="t('shellSearchPlaceholder')"
        :aria-label="t('shellSearchPlaceholder')"
        aria-autocomplete="list"
        aria-controls="shell-search-list"
        :aria-expanded="panelVisible"
        :aria-activedescendant="panelVisible && activeKey ? optionId(activeKey) : undefined"
        autocomplete="off"
        spellcheck="false"
        @focus="openPanel"
        @click="openPanel"
        @input="open = true"
        @keydown.down.prevent="move(1)"
        @keydown.up.prevent="move(-1)"
        @keydown.enter.prevent="onEnter"
        @keydown.esc="onEscape"
      />
      <button v-if="query" type="button" class="shell-search__clear" :aria-label="t('shellSearchClear')" @click="clear">
        <X :size="16" aria-hidden="true" />
      </button>
      <kbd v-else class="shell-search__kbd" aria-hidden="true">/</kbd>
    </div>

    <Transition name="shell-drop">
      <div v-show="panelVisible" class="shell-search__panel">
        <div id="shell-search-list" role="listbox" :aria-label="t('shellSearchResults')">
          <div v-for="group in groups" :key="group.id" role="group" :aria-label="group.label" class="shell-search__group">
            <div class="shell-search__heading" aria-hidden="true">{{ group.label }}</div>
            <!-- mousedown.prevent: focusul rămâne în câmp până la click -->
            <div
              v-for="option in group.options"
              :id="optionId(option.key)"
              :key="option.key"
              role="option"
              class="shell-search__option"
              :class="{ active: option.key === activeKey }"
              :aria-selected="option.key === activeKey"
              @mousedown.prevent
              @mousemove="activeIndex = options.findIndex(o => o.key === option.key)"
              @click="choose(option)"
            >
              <span v-if="option.route" class="line-pill" :style="{ background: option.route.color || '#5f6672' }">{{ option.route.routeNumber }}</span>
              <component :is="option.icon" v-else :size="18" class="shell-search__option-icon" aria-hidden="true" />
              <span class="shell-search__option-text">
                <span class="shell-search__option-title">{{ option.title }}</span>
                <span v-if="option.sub" class="shell-search__option-sub">{{ option.sub }}</span>
              </span>
            </div>
          </div>
        </div>

        <p v-if="stationsNote" class="shell-search__note" role="status">
          {{ stationsNote }}
          <button v-if="stationsStatus === 'error'" type="button" class="shell-search__link" @mousedown.prevent @click="emit('retryStations')">{{ t('retry') }}</button>
        </p>
        <p v-if="searching" class="shell-search__note" role="status">{{ t('searching') }}</p>
        <p v-else-if="emptyNote" class="shell-search__note" role="status">{{ emptyNote }}</p>
        <button
          v-if="!query && groups.some(g => g.id === 'recent')"
          type="button"
          class="shell-search__link shell-search__link--footer"
          @mousedown.prevent
          @click="clearRecentSearches()"
        >{{ t('clearAll') }}</button>
      </div>
    </Transition>
  </div>
</template>

<style scoped>
.shell-search {
  position: relative;
  flex: 1 1 280px;
  min-width: 0;
  max-width: 480px;
}

.shell-search__field {
  display: flex;
  align-items: center;
  gap: 10px;
  height: 44px;
  padding: 0 8px 0 14px;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-md);
  background: var(--bg-secondary);
  transition: var(--transition-colors), box-shadow 0.2s ease;
}

.shell-search__field:focus-within {
  border-color: var(--border-focus);
  background: var(--bg-primary);
  box-shadow: var(--ring-focus), var(--shadow-md);
}

.shell-search__icon {
  flex-shrink: 0;
  color: var(--text-secondary);
}

.shell-search__input {
  flex: 1;
  min-width: 0;
  height: 100%;
  border: none;
  background: transparent;
  color: var(--text-primary);
  font: inherit;
  font-size: 15px;
  outline: none;
  text-overflow: ellipsis;
}

.shell-search__input::placeholder { color: var(--text-secondary); }

.shell-search__clear {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 42px;
  height: 42px;
  flex-shrink: 0;
  margin-right: -7px;
  border: none;
  border-radius: var(--radius-md);
  background: none;
  color: var(--text-secondary);
  cursor: pointer;
}

.shell-search__clear:focus-visible,
.shell-search__link:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.shell-search__kbd {
  flex-shrink: 0;
  min-width: 24px;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-sm);
  background: var(--bg-primary);
  color: var(--text-secondary);
  font: inherit;
  font-size: 12px;
  font-weight: var(--fw-semibold);
  line-height: 22px;
  text-align: center;
}

.shell-search__panel {
  position: absolute;
  top: calc(100% + 8px);
  left: 0;
  right: 0;
  z-index: 10;
  min-width: 320px;
  max-height: min(520px, calc(100dvh - var(--shell-bar-height, 64px) - 24px));
  overflow-y: auto;
  padding: 6px;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-lg);
  background: var(--bg-elevated);
  box-shadow: var(--shadow-xl);
}

.shell-search__heading {
  padding: 8px 10px 4px;
  font-size: 12px;
  font-weight: var(--fw-bold);
  letter-spacing: 0.06em;
  text-transform: uppercase;
  color: var(--text-secondary);
}

.shell-search__option {
  display: flex;
  align-items: center;
  gap: 12px;
  min-height: 44px;
  padding: 6px 10px;
  border-radius: var(--radius-md);
  cursor: pointer;
}

.shell-search__option.active { background: var(--accent-primary-soft); }

.shell-search__option-icon {
  flex-shrink: 0;
  color: var(--text-secondary);
}

.shell-search__option-text {
  display: flex;
  flex-direction: column;
  min-width: 0;
}

.shell-search__option-title {
  font-size: 14px;
  font-weight: var(--fw-semibold);
}

.shell-search__option-sub {
  font-size: 12px;
  color: var(--text-secondary);
}

.shell-search__note {
  margin: 0;
  padding: 10px;
  font-size: 14px;
  color: var(--text-secondary);
}

.shell-search__link {
  min-height: 44px;
  padding: 0 10px;
  border: none;
  border-radius: var(--radius-md);
  background: none;
  color: var(--accent-primary);
  font: inherit;
  font-size: 14px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.shell-search__link--footer { width: 100%; }

@media (max-width: 1099px) {
  .shell-search__kbd { display: none; }
}
</style>
