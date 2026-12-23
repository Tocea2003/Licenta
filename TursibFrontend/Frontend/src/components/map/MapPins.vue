<script setup lang="ts">
// Punctele utilizatorului pe hartă: locația lui, adresa căutată și pinul plasat, cu acțiunile lui.
// Se folosește în interiorul <l-map>.
import { LIcon, LMarker, LPopup } from '@vue-leaflet/vue-leaflet'
import { MapPin, Navigation, Star, X } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'

interface Point {
  lat: number
  lon: number
}

defineProps<{
  userLocation: Point | null
  selectedAddress: (Point & { name: string }) | null
  pinnedLocation: (Point & { name: string }) | null
}>()

defineEmits<{
  navigateHere: []
  departFromHere: []
  addFavorite: []
  closePin: []
}>()

const { t } = useLanguage()
</script>

<template>
  <!-- Marker pentru locația utilizatorului -->
  <l-marker
    v-if="userLocation"
    :lat-lng="[userLocation.lat, userLocation.lon]"
  >
    <l-icon :icon-size="[18, 18]" :icon-anchor="[9, 9]" class-name="map-divicon">
      <div class="user-dot"></div>
    </l-icon>
    <l-popup>
      <strong>{{ t('youAreHere') }}</strong>
    </l-popup>
  </l-marker>

  <!-- Marker pentru adresa selectată -->
  <l-marker
    v-if="selectedAddress"
    :lat-lng="[selectedAddress.lat, selectedAddress.lon]"
  >
    <l-icon :icon-size="[26, 34]" :icon-anchor="[13, 34]" class-name="map-divicon">
      <div class="drop-pin"><MapPin :size="14" aria-hidden="true" /></div>
    </l-icon>
    <l-popup>
      <strong>{{ selectedAddress.name }}</strong>
    </l-popup>
  </l-marker>

  <!-- Pin plasat de utilizator pe hartă -->
  <l-marker
    v-if="pinnedLocation"
    :lat-lng="[pinnedLocation.lat, pinnedLocation.lon]"
  >
    <l-icon :icon-size="[26, 34]" :icon-anchor="[13, 34]" :popup-anchor="[0, -32]" class-name="map-divicon">
      <div class="drop-pin drop-pin--accent"><MapPin :size="14" aria-hidden="true" /></div>
    </l-icon>
    <l-popup :options="{ minWidth: 200, maxWidth: 280 }">
      <div class="pin-popup">
        <div class="pin-popup-address">
          <strong>{{ pinnedLocation.name }}</strong>
        </div>
        <div class="pin-popup-actions">
          <button type="button" class="pin-action-btn pin-action-btn--primary" @click="$emit('navigateHere')">
            <Navigation :size="16" aria-hidden="true" />{{ t('navigateHere') }}
          </button>
          <button type="button" class="pin-action-btn" @click="$emit('departFromHere')">
            <MapPin :size="16" aria-hidden="true" />{{ t('departFromHere') }}
          </button>
          <button type="button" class="pin-action-btn" @click="$emit('addFavorite')">
            <Star :size="16" aria-hidden="true" />{{ t('addToFavoritesAction') }}
          </button>
          <button type="button" class="pin-action-btn pin-action-btn--close" @click="$emit('closePin')">
            <X :size="16" aria-hidden="true" />{{ t('closePin') }}
          </button>
        </div>
      </div>
    </l-popup>
  </l-marker>
</template>
