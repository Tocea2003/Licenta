<template>
  <div class="pg-body">
    <PageHeader :title="t('favorites')" :subtitle="t('favLocationsSubtitle')" />

    <p
      v-if="notificationMessage"
      class="pg-notice"
      :class="`pg-notice--${notificationMessageType}`"
      :role="notificationMessageType === 'error' ? 'alert' : 'status'"
    >{{ notificationMessage }}</p>

    <PageState
      v-if="!signedIn"
      :icon="LogIn"
      :title="t('pageFavSignInTitle')"
      :message="t('pageFavSignInMessage')"
    >
      <RouterLink to="/login" class="btn btn-primary">{{ t('loginButton') }}</RouterLink>
      <RouterLink to="/signup" class="btn btn-secondary">{{ t('createAccount') }}</RouterLink>
    </PageState>

    <PageSkeleton v-else-if="isLoading" :rows="[64, 64, 64]" />

    <PageState
      v-else-if="loadError"
      variant="error"
      :icon="WifiOff"
      :title="t('pageFavErrorTitle')"
      :message="t(apiErrorMessageKey(loadError) ?? 'pageErrGeneric')"
      retry
      @retry="refreshFavorites"
    />

    <template v-else>
      <ul v-if="orderedFavorites.length > 0" class="favorites-list">
        <li v-for="(favorite, index) in orderedFavorites" :key="favorite.id" class="favorite-item pg-card ux-rise" :style="{ '--ux-i': index }">
          <div class="favorite-row">
          <button type="button" class="favorite-main" @click="navigateToFavorite(favorite)">
            <span class="favorite-icon" :class="`is-${favorite.type}`">
              <component :is="favoriteIconComponent(favorite.icon, favorite.type)" :size="20" aria-hidden="true" />
            </span>
            <span class="favorite-info">
              <span class="favorite-name">{{ favorite.name }}</span>
              <span class="favorite-address">{{ favorite.address }}</span>
            </span>
          </button>
          <button type="button" class="favorite-go" :aria-label="`${t('uxGoHere')}: ${favorite.name}`" @click="planTripTo(favorite)">
            <Navigation :size="18" aria-hidden="true" />{{ t('uxGoHere') }}
          </button>
          </div>
          <div class="favorite-actions">
            <button
              type="button"
              class="action-btn"
              :disabled="notifyingFavoriteId === favorite.id"
              :title="t('enableAlertsForStation')"
              :aria-label="`${t('stnAlerts')}: ${favorite.name}`"
              @click="enableNotificationsForFavorite(favorite)"
            >
              <Bell :size="16" aria-hidden="true" />{{ t('stnAlerts') }}
            </button>
            <button type="button" class="action-btn" :aria-label="`${t('editLocation')}: ${favorite.name}`" @click="editFavorite(favorite)">
              <Pencil :size="16" aria-hidden="true" />{{ t('stnEdit') }}
            </button>
            <button type="button" class="action-btn action-btn--danger" :aria-label="`${t('delete')}: ${favorite.name}`" @click="confirmDelete(favorite)">
              <Trash2 :size="16" aria-hidden="true" />{{ t('delete') }}
            </button>
          </div>
        </li>
      </ul>

      <PageState v-else :icon="MapPin" :title="t('noSavedLocations')" :message="t('addFrequentLocations')" />

      <div class="quick-add">
        <button v-if="!homeFavorite" type="button" class="quick-tile" @click="openAddDialog('home')">
          <Home :size="20" aria-hidden="true" />{{ t('addHome') }}
        </button>
        <button v-if="!workFavorite" type="button" class="quick-tile" @click="openAddDialog('work')">
          <Briefcase :size="20" aria-hidden="true" />{{ t('addWork') }}
        </button>
        <button type="button" class="btn btn-lg pg-btn-ink quick-new" @click="openAddDialog('custom')">
          <Plus :size="18" aria-hidden="true" />{{ t('addNewLocation') }}
        </button>
      </div>
    </template>

    <!-- Adaugă / editează -->
    <div v-if="showDialog" class="dialog-overlay" @click="closeDialog" @keydown.esc.prevent="closeDialog">
      <div class="dialog" role="dialog" aria-modal="true" :aria-label="editingFavorite ? t('editLocation') : t('addLocation')" @click.stop>
        <h2 class="dialog-title">{{ editingFavorite ? t('editLocation') : t('addLocation') }}</h2>

        <label class="field">
          <span class="field-label">{{ t('locationName') }}</span>
          <input
            ref="nameInput"
            v-model="form.name"
            type="text"
            class="input"
            :class="{ 'has-error': nameError }"
            :placeholder="`${t('homeName')}, ${t('workName')}…`"
            maxlength="50"
            :aria-invalid="nameError ? 'true' : undefined"
            @blur="nameTouched = true"
          />
          <span v-if="nameError" class="pg-field-error">{{ nameError }}</span>
        </label>

        <div class="field">
          <label class="field-label" for="fav-address">{{ t('locationAddress') }}</label>
          <input id="fav-address" v-model="form.address" type="text" class="input" :placeholder="t('geoSearchPlaceholder')" @input="searchAddress" autocomplete="off" aria-describedby="fav-address-hint" />
          <span id="fav-address-hint" role="status" :class="addressStatus === 'error' ? 'pg-field-error' : 'pg-field-hint'">{{ addressHint }}</span>
          <div v-if="addressSuggestions.length > 0" class="suggestions">
            <button
              v-for="suggestion in addressSuggestions"
              :key="suggestion.place_id"
              type="button"
              class="suggestion-item"
              @click="selectAddress(suggestion)"
            >
              <MapPin :size="16" aria-hidden="true" />
              <span>{{ suggestion.display_name }}</span>
            </button>
          </div>
        </div>

        <div class="field">
          <span class="field-label">{{ t('icon') }}</span>
          <div class="icon-picker" role="radiogroup" :aria-label="t('icon')">
            <button
              v-for="option in FAVORITE_ICONS"
              :key="option.key"
              type="button"
              role="radio"
              :aria-checked="favoriteIconKey(form.icon) === option.key"
              :aria-label="option.key"
              class="icon-option"
              :class="{ selected: favoriteIconKey(form.icon) === option.key }"
              @click="form.icon = option.key"
            >
              <component :is="option.component" :size="20" aria-hidden="true" />
            </button>
          </div>
        </div>

        <p v-if="saveError" class="pg-notice pg-notice--error" role="alert">{{ saveError }}</p>

        <div class="dialog-actions">
          <button type="button" class="btn btn-secondary" @click="closeDialog">{{ t('cancel') }}</button>
          <button type="button" class="btn btn-primary" :disabled="!canSave || saving" @click="saveFavorite">
            {{ editingFavorite ? t('save') : t('add') }}
          </button>
        </div>
      </div>
    </div>
  </div>
</template>

<script setup lang="ts">
import { ref, computed, nextTick, watch } from 'vue'
import { RouterLink, useRouter } from 'vue-router'
import { useFavorites, type FavoriteLocation } from '@/composables/useFavorites'
import { useLanguage } from '@/composables/useLanguage'
import apiService from '@/services/apiService'
import { enableNotifications } from '@/composables/useNotifications'
import { Bell, Briefcase, Home, LogIn, MapPin, Navigation, Pencil, Plus, Trash2, WifiOff } from 'lucide-vue-next'
import { requestTripTo } from '@/composables/tripRequest'
import '@/assets/motion.css'
import PageHeader from '@/components/page/PageHeader.vue'
import PageSkeleton from '@/components/page/PageSkeleton.vue'
import PageState from '@/components/page/PageState.vue'
import { apiErrorMessageKey } from '@/utils/apiErrors'
import { FAVORITE_ICONS, favoriteIconComponent, favoriteIconKey } from '@/utils/favoriteIcons'

const router = useRouter()
const { t } = useLanguage()

const navigateToFavorite = (favorite: FavoriteLocation) => {
  router.push({
    path: '/',
    query: {
      lat: String(favorite.lat),
      lon: String(favorite.lon),
      zoom: '17',
      label: favorite.name
    }
  })
}

const planTripTo = (favorite: FavoriteLocation) => {
  requestTripTo({ name: favorite.name, lat: favorite.lat, lon: favorite.lon })
  router.push({ path: '/', query: { tab: 'plan' } })
}

const {
  homeFavorite,
  workFavorite,
  customFavorites,
  addFavorite,
  removeFavorite,
  updateFavorite,
  isLoading,
  loadError,
  refreshFavorites
} = useFavorites()

// Favoritele sunt legate de cont: fără token, butoanele de adăugare nu ar face nimic
const hasToken = () => Boolean(localStorage.getItem('token'))
const signedIn = ref(hasToken())
watch(isLoading, () => { signedIn.value = hasToken() })

const showDialog = ref(false)
const editingFavorite = ref<FavoriteLocation | null>(null)
const notifyingFavoriteId = ref<string | null>(null)
const notificationMessage = ref('')
const notificationMessageType = ref<'success' | 'error'>('success')
const cachedStations = ref<Array<{ id: number; name: string; latitude: number; longitude: number }>>([])
const form = ref({
  name: '',
  address: '',
  lat: 0,
  lon: 0,
  type: 'custom' as 'home' | 'work' | 'custom',
  icon: 'pin'
})

const addressSuggestions = ref<any[]>([])
const addressStatus = ref<'idle' | 'searching' | 'none' | 'error'>('idle')
const nameInput = ref<HTMLInputElement | null>(null)
const nameTouched = ref(false)
const saving = ref(false)
const saveError = ref('')

const nameError = computed(() => nameTouched.value && !form.value.name.trim() ? t('pageFavNameRequired') : '')

const addressHint = computed(() => {
  if (addressStatus.value === 'searching') return t('searching')
  if (addressStatus.value === 'none') return t('geoSearchNoResult')
  if (addressStatus.value === 'error') return t('pageFavSearchError')
  return form.value.lat !== 0 ? '' : t('pageFavPickAddress')
})

const resetDialogState = () => {
  if (searchTimeout) clearTimeout(searchTimeout)
  addressSuggestions.value = []
  addressStatus.value = 'idle'
  nameTouched.value = false
  saveError.value = ''
  nextTick(() => nameInput.value?.focus())
}
let searchTimeout: number | null = null

// Acasă, serviciu, apoi restul, în ordinea adăugării
const orderedFavorites = computed(() => [
  ...(homeFavorite.value ? [homeFavorite.value] : []),
  ...(workFavorite.value ? [workFavorite.value] : []),
  ...customFavorites.value
])

const canSave = computed(() => {
  return form.value.name.trim() !== '' && 
         form.value.address.trim() !== '' &&
         form.value.lat !== 0 &&
         form.value.lon !== 0
})

const openAddDialog = (type: 'home' | 'work' | 'custom') => {
  editingFavorite.value = null
  form.value = {
    name: type === 'home' ? t('homeName') : type === 'work' ? t('workName') : '',
    address: '',
    lat: 0,
    lon: 0,
    type,
    icon: type === 'home' ? 'home' : type === 'work' ? 'work' : 'pin'
  }
  showDialog.value = true
  resetDialogState()
}

const editFavorite = (favorite: FavoriteLocation) => {
  editingFavorite.value = favorite
  form.value = {
    name: favorite.name,
    address: favorite.address,
    lat: favorite.lat,
    lon: favorite.lon,
    type: favorite.type,
    icon: favorite.icon
  }
  showDialog.value = true
  resetDialogState()
}

const closeDialog = () => {
  showDialog.value = false
  editingFavorite.value = null
  addressSuggestions.value = []
}

const searchAddress = () => {
  if (searchTimeout) clearTimeout(searchTimeout)

  // Text nou înseamnă alt loc: coordonatele vechi nu mai sunt valabile
  form.value.lat = 0
  form.value.lon = 0

  const query = form.value.address.trim()
  if (query.length < 3) {
    addressSuggestions.value = []
    addressStatus.value = 'idle'
    return
  }

  addressStatus.value = 'searching'
  searchTimeout = setTimeout(async () => {
    try {
      const response = await fetch(
        `https://nominatim.openstreetmap.org/search?format=json&q=${encodeURIComponent(query)}, Sibiu&limit=5`,
        {
          headers: {
            'Accept': 'application/json'
          }
        }
      )
      const data = await response.json()
      addressSuggestions.value = data
      addressStatus.value = data.length > 0 ? 'idle' : 'none'
    } catch (error) {
      console.error('❌ Error searching address:', error)
      addressSuggestions.value = []
      addressStatus.value = 'error'
    }
  }, 300)
}

const selectAddress = (suggestion: any) => {
  form.value.address = suggestion.display_name
  form.value.lat = parseFloat(suggestion.lat)
  form.value.lon = parseFloat(suggestion.lon)
  addressSuggestions.value = []
  addressStatus.value = 'idle'
}

const saveFavorite = async () => {
  if (!canSave.value || saving.value) return
  saving.value = true
  saveError.value = ''

  const changes = {
    name: form.value.name,
    address: form.value.address,
    lat: form.value.lat,
    lon: form.value.lon,
    icon: form.value.icon
  }
  const saved = editingFavorite.value
    ? await updateFavorite(editingFavorite.value.id, changes)
    : await addFavorite({ ...changes, type: form.value.type })

  saving.value = false
  if (saved) closeDialog()
  else saveError.value = t('pageFavSaveError')
}

const confirmDelete = async (favorite: FavoriteLocation) => {
  if (confirm(t('deleteLocationConfirm', 'Delete location?', { name: favorite.name }))) {
    const removed = await removeFavorite(favorite.id)
    if (!removed) setNotificationFeedback(t('pageFavDeleteError'), 'error')
  }
}

const calculateDistanceKm = (lat1: number, lon1: number, lat2: number, lon2: number): number => {
  const R = 6371
  const dLat = (lat2 - lat1) * Math.PI / 180
  const dLon = (lon2 - lon1) * Math.PI / 180
  const a =
    Math.sin(dLat / 2) * Math.sin(dLat / 2) +
    Math.cos(lat1 * Math.PI / 180) *
    Math.cos(lat2 * Math.PI / 180) *
    Math.sin(dLon / 2) * Math.sin(dLon / 2)
  const c = 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a))
  return R * c
}

const findNearestStation = (lat: number, lon: number) => {
  if (cachedStations.value.length === 0) {
    return null
  }

  let nearest = cachedStations.value[0]
  if (!nearest) {
    return null
  }

  let minDistance = calculateDistanceKm(lat, lon, nearest.latitude, nearest.longitude)
  for (const station of cachedStations.value) {
    const distance = calculateDistanceKm(lat, lon, station.latitude, station.longitude)
    if (distance < minDistance) {
      minDistance = distance
      nearest = station
    }
  }

  return { station: nearest, distanceKm: minDistance }
}

const setNotificationFeedback = (message: string, type: 'success' | 'error') => {
  notificationMessage.value = message
  notificationMessageType.value = type

  window.setTimeout(() => {
    notificationMessage.value = ''
  }, 5000)
}

const enableNotificationsForFavorite = async (favorite: FavoriteLocation) => {
  notifyingFavoriteId.value = favorite.id
  try {
    if (cachedStations.value.length === 0) {
      cachedStations.value = await apiService.getStations()
    }

    const nearest = findNearestStation(favorite.lat, favorite.lon)
    if (!nearest) {
      setNotificationFeedback(t('notifNoNearbyStation'), 'error')
      return
    }

    const success = await enableNotifications(nearest.station.id, undefined, { etaThresholdMinutes: 3 })
    if (!success) {
      setNotificationFeedback(t('notifPermissionError'), 'error')
      return
    }

    const distanceMeters = Math.round(nearest.distanceKm * 1000)
    setNotificationFeedback(
      t('notifActivatedFor', '', { name: favorite.name, station: nearest.station.name, distance: String(distanceMeters) }),
      'success'
    )
  } catch {
    setNotificationFeedback(t('notifGenericError'), 'error')
  } finally {
    notifyingFavoriteId.value = null
  }
}
</script>

<style scoped>
.quick-add {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 10px;
}

.quick-tile {
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 8px;
  padding: 14px;
  border: 1px dashed var(--border-secondary);
  border-radius: var(--radius-lg);
  background: var(--bg-primary);
  color: var(--text-primary);
  font: inherit;
  font-size: 15px;
  font-weight: var(--fw-bold);
  text-align: left;
  cursor: pointer;
}

/* Când rămâne o singură casetă (Casă sau Serviciu), ocupă tot rândul */
.quick-tile:first-child:nth-last-child(2) {
  grid-column: 1 / -1;
}

.quick-tile:hover {
  background: var(--bg-tertiary);
}

.quick-tile:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.quick-new {
  grid-column: 1 / -1;
}

.favorites-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 10px;
}

.favorite-row {
  display: flex;
  align-items: center;
  gap: 4px;
  padding-right: 10px;
}

.favorite-main {
  flex: 1;
  min-width: 0;
  display: flex;
  align-items: center;
  gap: 12px;
  min-height: 68px;
  padding: 12px 14px;
  border: none;
  background: none;
  color: var(--text-primary);
  font: inherit;
  text-align: left;
  cursor: pointer;
}

.favorite-main:hover .favorite-name {
  text-decoration: underline;
}

.favorite-main:focus-visible,
.action-btn:focus-visible {
  outline: none;
  box-shadow: inset var(--ring-focus);
}

.favorite-icon {
  width: 44px;
  height: 44px;
  flex-shrink: 0;
  border-radius: 12px;
  background: var(--bg-tertiary);
  color: var(--text-primary);
  display: flex;
  align-items: center;
  justify-content: center;
}

.favorite-icon.is-home,
.favorite-icon.is-work {
  background: var(--bg-inverse);
  color: var(--text-inverse);
}

.favorite-info {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
}

.favorite-name {
  font-size: 16px;
  font-weight: var(--fw-bold);
}

.favorite-address {
  font-size: 13px;
  color: var(--text-secondary);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.favorite-go {
  flex-shrink: 0;
  display: inline-flex;
  align-items: center;
  gap: 6px;
  min-height: 44px;
  padding: 0 12px;
  border: none;
  border-radius: var(--radius-full);
  background: var(--accent-primary-soft);
  color: var(--accent-primary);
  font: inherit;
  font-size: 13px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.favorite-go:hover {
  background: var(--accent-primary);
  color: var(--text-on-accent);
}

.favorite-go:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

/* Acțiunile stau sub linia punctată, ca pe un talon */
.favorite-actions {
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  border-top: 1px dashed var(--border-primary);
}

.action-btn {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: 6px;
  min-height: 44px;
  padding: 0 6px;
  border: none;
  background: transparent;
  color: var(--text-secondary);
  font: inherit;
  font-size: 13px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.action-btn:hover:not(:disabled) {
  background: var(--bg-tertiary);
  color: var(--text-primary);
}

.action-btn--danger:hover:not(:disabled) {
  background: var(--color-danger-soft);
  color: var(--color-danger);
}

.action-btn:disabled {
  opacity: 0.5;
}

/* Dialog */
.dialog-overlay {
  position: fixed;
  inset: 0;
  z-index: 2000;
  display: flex;
  align-items: flex-end;
  justify-content: center;
  background: var(--bg-overlay);
}

.dialog {
  width: 100%;
  max-width: 480px;
  max-height: 90dvh;
  overflow-y: auto;
  display: flex;
  flex-direction: column;
  gap: 16px;
  padding: 20px 16px 24px;
  border-radius: var(--radius-xl) var(--radius-xl) 0 0;
  background: var(--bg-primary);
  color: var(--text-primary);
}

@media (min-width: 768px) {
  .dialog-overlay {
    align-items: center;
  }

  .dialog {
    border-radius: var(--radius-xl);
  }
}

.dialog-title {
  margin: 0;
  font-size: 20px;
  font-weight: var(--fw-bold);
}

.field {
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.field-label {
  font-size: 14px;
  font-weight: var(--fw-bold);
}

.suggestions {
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-md);
  overflow: hidden;
}

.suggestion-item {
  display: flex;
  align-items: flex-start;
  gap: 10px;
  width: 100%;
  min-height: 44px;
  padding: 10px 12px;
  border: none;
  border-bottom: 1px solid var(--border-subtle);
  background: var(--bg-primary);
  color: var(--text-primary);
  font: inherit;
  font-size: 14px;
  text-align: left;
  cursor: pointer;
}

.suggestion-item:last-child {
  border-bottom: none;
}

.suggestion-item:hover {
  background: var(--bg-secondary);
}

.icon-picker {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(44px, 1fr));
  gap: 6px;
}

.icon-option {
  aspect-ratio: 1;
  min-height: 44px;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-md);
  background: var(--bg-primary);
  color: var(--text-primary);
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
}

.icon-option:hover {
  background: var(--bg-tertiary);
}

.icon-option.selected {
  background: var(--bg-inverse);
  border-color: var(--bg-inverse);
  color: var(--text-inverse);
}

.dialog-actions {
  display: flex;
  gap: 8px;
}

.dialog-actions .btn {
  flex: 1;
}
</style>
