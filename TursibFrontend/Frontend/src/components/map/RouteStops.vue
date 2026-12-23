<script setup lang="ts">
// Stațiile liniei alese, cu sosirile live în popup. Se folosește în interiorul <l-map>.
import { computed, ref } from 'vue'
import L from 'leaflet'
import { LIcon, LMarker, LPopup } from '@vue-leaflet/vue-leaflet'
import StopPopup from './StopPopup.vue'
import type { Station } from '@/services/apiService'
import type { StationEta } from '@/types/bus'

const props = defineProps<{
  stations: Station[]
  color: string
  /** există poziții live din care putem estima sosiri */
  live: boolean
  getArrivals: (stationId: number) => StationEta[]
}>()

// Popup-urile nu trebuie să intre sub bara de căutare sau sub coloana de butoane
const popupOptions: L.PopupOptions = {
  minWidth: 220,
  maxWidth: 280,
  // pe telefon sus sunt și chip-urile de filtrare
  autoPanPaddingTopLeft: [16, window.innerWidth < 768 ? 130 : 84],
  autoPanPaddingBottomRight: [72, 96]
}

// Sosirile se calculează doar pentru stația al cărei popup e deschis
const openStopId = ref<number | null>(null)
const openStopArrivals = computed(() => openStopId.value === null ? [] : props.getArrivals(openStopId.value))

const isTerminus = (index: number) => index === 0 || index === props.stations.length - 1
</script>

<template>
  <l-marker
    v-for="(station, index) in stations"
    :key="`route-${station.id}`"
    :lat-lng="[station.latitude, station.longitude]"
    :options="{ title: station.name }"
    @popupopen="openStopId = station.id"
    @popupclose="openStopId = null"
  >
    <l-icon
      :icon-size="isTerminus(index) ? [24, 24] : [18, 18]"
      :icon-anchor="isTerminus(index) ? [12, 12] : [9, 9]"
      class-name="map-divicon"
    >
      <div
        class="route-stop"
        :class="{ 'route-stop--terminus': isTerminus(index) }"
        :style="{ '--line': color }"
      ></div>
    </l-icon>
    <l-popup :options="popupOptions">
      <StopPopup
        :name="station.name"
        :arrivals="openStopId === station.id ? openStopArrivals : []"
        :live="live"
      />
    </l-popup>
  </l-marker>
</template>
