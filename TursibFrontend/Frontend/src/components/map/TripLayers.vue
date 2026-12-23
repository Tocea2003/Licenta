<script setup lang="ts">
// Tot ce desenează harta pentru o călătorie: indicațiile pe jos, cursele cu contur alb și pinii.
// Se folosește în interiorul <l-map>.
import { computed } from 'vue'
import { LIcon, LMarker, LPolyline, LPopup } from '@vue-leaflet/vue-leaflet'
import type { Station } from '@/services/apiService'
import { useLanguage } from '@/composables/useLanguage'
import type { LatLngTuple } from '@/utils/geo'
import type { MultimodalData, TransferData } from '@/utils/tripView'

const props = defineProps<{
  stations: Station[]
  showDirections: boolean
  showMultimodal: boolean
  showTransfer: boolean
  multimodal: MultimodalData
  transfer: TransferData
  /** primul autobuz sau, în modul indicații, traseul pe jos */
  primaryPath: LatLngTuple[]
  secondBusPath: LatLngTuple[]
  thirdBusPath: LatLngTuple[]
  walkToStartPath: LatLngTuple[]
  walkFromEndPath: LatLngTuple[]
  origin: { lat: number; lon: number } | null
  destination: { lat: number; lon: number; name: string } | null
  snappedStart: { lat: number; lon: number } | null
  snappedEnd: { lat: number; lon: number } | null
  isDark: boolean
}>()

const { t } = useLanguage()

// Mersul pe jos e desenat punctat în culoarea textului; autobuzele în culoarea liniei
const walkLineColor = computed(() => props.isDark ? '#f1efea' : '#16181d')
const segment1Color = computed(() => props.showTransfer ? props.transfer.route1Color : props.multimodal.busColor)

/** Panoul multimodal știe stațiile doar după nume. */
const pointByName = (name: string): [number, number] => {
  const station = props.stations.find(s => s.name === name)
  return [station?.latitude ?? 0, station?.longitude ?? 0]
}
const pointOf = (station: Station | null): [number, number] => [station?.latitude ?? 0, station?.longitude ?? 0]
const boardingPoint = computed(() => props.showTransfer
  ? pointOf(props.transfer.boardingStation)
  : pointByName(props.multimodal.boardingStation))
const alightingPoint = computed(() => props.showTransfer
  ? pointOf(props.transfer.alightingStation)
  : pointByName(props.multimodal.alightingStation))
</script>

<template>
  <!-- Markere pentru coordonatele snapped (puncte exacte pe stradă) -->
  <l-marker
    v-if="snappedStart && showDirections"
    :lat-lng="[snappedStart.lat, snappedStart.lon]"
  >
    <l-icon
      :icon-size="[20, 20]"
      :icon-anchor="[10, 10]"
    >
      <div class="snapped-marker start"></div>
    </l-icon>
    <l-popup>
      <strong>{{ t('routeStart') }}</strong><br>
      <small>{{ t('streetPoint') }}</small>
    </l-popup>
  </l-marker>
  
  <l-marker
    v-if="snappedEnd && showDirections"
    :lat-lng="[snappedEnd.lat, snappedEnd.lon]"
  >
    <l-icon
      :icon-size="[20, 20]"
      :icon-anchor="[10, 10]"
    >
      <div class="snapped-marker end"></div>
    </l-icon>
    <l-popup>
      <strong>{{ t('routeEnd') }}</strong><br>
      <small>{{ t('streetPoint') }}</small>
    </l-popup>
  </l-marker>

  <!-- Indicații doar pe jos (WalkingDirections): linie punctată -->
  <l-polyline
    v-if="primaryPath.length > 0 && showDirections && !showMultimodal && !showTransfer"
    :lat-lngs="primaryPath"
    :color="walkLineColor"
    :weight="5"
    :opacity="0.9"
    :dash-array="'1, 10'"
    line-cap="round"
  />

  <!-- Mers pe jos: origine → stația de urcare -->
  <l-polyline
    v-if="walkToStartPath.length > 0 && (showMultimodal || showTransfer)"
    :lat-lngs="walkToStartPath"
    :color="walkLineColor"
    :weight="4"
    :opacity="0.9"
    :dash-array="'1, 9'"
    line-cap="round"
  />

  <!-- Autobuzul 1, cu contur alb -->
  <l-polyline
    v-if="primaryPath.length > 0 && (showMultimodal || showTransfer)"
    :lat-lngs="primaryPath"
    color="#ffffff"
    :weight="10"
    :opacity="0.95"
    pane="casingPane"
  />
  <l-polyline
    v-if="primaryPath.length > 0 && (showMultimodal || showTransfer)"
    :lat-lngs="primaryPath"
    :color="segment1Color"
    :weight="6"
    :opacity="1"
  />

  <!-- Autobuzul 2 -->
  <l-polyline
    v-if="secondBusPath.length > 0 && showTransfer"
    :lat-lngs="secondBusPath"
    color="#ffffff"
    :weight="10"
    :opacity="0.95"
    pane="casingPane"
  />
  <l-polyline
    v-if="secondBusPath.length > 0 && showTransfer"
    :lat-lngs="secondBusPath"
    :color="transfer.route2Color"
    :weight="6"
    :opacity="1"
  />

  <!-- Autobuzul 3 -->
  <l-polyline
    v-if="thirdBusPath.length > 0 && showTransfer"
    :lat-lngs="thirdBusPath"
    color="#ffffff"
    :weight="10"
    :opacity="0.95"
    pane="casingPane"
  />
  <l-polyline
    v-if="thirdBusPath.length > 0 && showTransfer"
    :lat-lngs="thirdBusPath"
    :color="transfer.route3Color"
    :weight="6"
    :opacity="1"
  />

  <!-- Mers pe jos: stația de coborâre → destinație -->
  <l-polyline
    v-if="walkFromEndPath.length > 0 && (showMultimodal || showTransfer)"
    :lat-lngs="walkFromEndPath"
    :color="walkLineColor"
    :weight="4"
    :opacity="0.9"
    :dash-array="'1, 9'"
    line-cap="round"
  />

  <!-- Marker origine plan -->
  <l-marker
    v-if="(showMultimodal || showTransfer) && origin"
    :lat-lng="[origin.lat, origin.lon]"
  >
    <l-icon :icon-size="[28, 28]" :icon-anchor="[14, 14]">
      <div class="trip-pin origin-pin">
        <div class="pin-bubble">
          <svg viewBox="0 0 24 24" fill="none" stroke="white" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" width="12" height="12">
            <circle cx="12" cy="5" r="2.5"/>
            <path d="M9 22V12l-2-4h10l-2 4v10"/>
            <path d="M9 16h6"/>
          </svg>
        </div>
      </div>
    </l-icon>
    <l-popup><strong>{{ multimodal.startLocation || transfer.startName || t('departureLabel') }}</strong></l-popup>
  </l-marker>

  <!-- Marker stație de urcare -->
  <l-marker
    v-if="(showMultimodal || showTransfer) && (showTransfer ? transfer.boardingStation : multimodal.boardingStation)"
    :lat-lng="boardingPoint"
  >
    <l-icon :icon-size="[26, 35]" :icon-anchor="[13, 35]">
      <div class="trip-pin boarding-pin">
        <div class="pin-bubble">
          <svg viewBox="0 0 24 24" fill="white" width="12" height="12">
            <rect x="3" y="7" width="18" height="10" rx="2"/>
            <path d="M3 11h18" stroke="#3b82f6" stroke-width="1.2" fill="none"/>
            <circle cx="7.5" cy="19" r="1.5" fill="white"/>
            <circle cx="16.5" cy="19" r="1.5" fill="white"/>
            <rect x="7" y="17" width="10" height="4" fill="white" rx="1"/>
            <rect x="7" y="4" width="2" height="3" rx="1" fill="white"/>
            <rect x="15" y="4" width="2" height="3" rx="1" fill="white"/>
          </svg>
        </div>
        <div class="pin-tail boarding-tail"></div>
      </div>
    </l-icon>
    <l-popup>
      <strong style="color:#3b82f6">{{ t('boarding') }}</strong><br>
      {{ showTransfer ? transfer.boardingStation?.name : multimodal.boardingStation }}
    </l-popup>
  </l-marker>

  <!-- Marker stație de schimb -->
  <l-marker
    v-if="showTransfer && transfer.transferStation"
    :lat-lng="[transfer.transferStation.latitude, transfer.transferStation.longitude]"
  >
    <l-icon :icon-size="[36, 36]" :icon-anchor="[18, 18]">
      <div class="trip-pin transfer-pin">
        <div class="pin-bubble">
          <svg viewBox="0 0 24 24" fill="none" stroke="white" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" width="14" height="14">
            <path d="M7 16V4l-4 4M17 8v12l4-4"/>
          </svg>
        </div>
      </div>
    </l-icon>
    <l-popup>
      <strong style="color:#f97316">{{ t('transferLabel') }}</strong><br>
      {{ transfer.transferStation.name }}
    </l-popup>
  </l-marker>

  <!-- Marker stație al doilea transfer (aceeași iconiță) -->
  <l-marker
    v-if="showTransfer && transfer.transferStation2"
    :lat-lng="[transfer.transferStation2.latitude, transfer.transferStation2.longitude]"
  >
    <l-icon :icon-size="[36, 36]" :icon-anchor="[18, 18]">
      <div class="trip-pin transfer-pin secondary-transfer-pin">
        <div class="pin-bubble">
          <svg viewBox="0 0 24 24" fill="none" stroke="white" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round" width="14" height="14">
            <path d="M7 16V4l-4 4M17 8v12l4-4"/>
          </svg>
        </div>
      </div>
    </l-icon>
    <l-popup>
      <strong style="color:#f97316">{{ t('transferLabel2') }}</strong><br>
      {{ transfer.transferStation2.name }}
    </l-popup>
  </l-marker>

  <!-- Marker stație de coborâre -->
  <l-marker
    v-if="(showMultimodal || showTransfer) && (showTransfer ? transfer.alightingStation : multimodal.alightingStation)"
    :lat-lng="alightingPoint"
  >
    <l-icon :icon-size="[26, 35]" :icon-anchor="[13, 35]">
      <div class="trip-pin alighting-pin">
        <div class="pin-bubble">
          <svg viewBox="0 0 24 24" fill="none" stroke="white" stroke-width="2.5" stroke-linecap="round" stroke-linejoin="round" width="12" height="12">
            <polyline points="20 6 9 17 4 12"/>
          </svg>
        </div>
        <div class="pin-tail alighting-tail"></div>
      </div>
    </l-icon>
    <l-popup>
      <strong style="color:#10b981">{{ t('alighting') }}</strong><br>
      {{ showTransfer ? transfer.alightingStation?.name : multimodal.alightingStation }}
    </l-popup>
  </l-marker>

  <!-- Marker destinație plan -->
  <l-marker
    v-if="(showMultimodal || showTransfer) && destination"
    :lat-lng="[destination.lat, destination.lon]"
  >
    <l-icon :icon-size="[30, 41]" :icon-anchor="[15, 41]">
      <div class="trip-pin dest-pin">
        <div class="pin-bubble">
          <svg viewBox="0 0 24 24" fill="none" stroke="white" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" width="13" height="13">
            <path d="M4 15s1-1 4-1 5 2 8 2 4-1 4-1V3s-1 1-4 1-5-2-8-2-4 1-4 1z"/>
            <line x1="4" y1="22" x2="4" y2="15"/>
          </svg>
        </div>
        <div class="pin-tail dest-tail"></div>
      </div>
    </l-icon>
    <l-popup><strong>{{ destination.name }}</strong></l-popup>
  </l-marker>
</template>

<style scoped>
/* Pinii unei călătorii: origine (cerc), urcare/coborâre (stație), transfer, destinație (pătrat) */
.trip-pin {
  display: flex;
  flex-direction: column;
  align-items: center;
  filter: drop-shadow(0 2px 4px rgba(22, 24, 29, 0.25));
}

.pin-bubble {
  display: flex;
  align-items: center;
  justify-content: center;
  border-radius: 50%;
  border: 3px solid #fff;
}

.pin-tail {
  width: 0;
  height: 0;
  border-left: 5px solid transparent;
  border-right: 5px solid transparent;
  margin-top: -1px;
}

.origin-pin .pin-bubble {
  width: 26px;
  height: 26px;
  background: var(--accent-primary);
}

.boarding-pin .pin-bubble,
.alighting-pin .pin-bubble {
  width: 24px;
  height: 24px;
  background: #16181d;
}
.boarding-tail,
.alighting-tail {
  border-top: 9px solid #16181d;
}

.transfer-pin .pin-bubble {
  width: 30px;
  height: 30px;
  background: #e8a100;
}
.transfer-pin .pin-bubble svg {
  stroke: #16181d;
}

.dest-pin .pin-bubble {
  width: 28px;
  height: 28px;
  border-radius: 6px;
  background: #16181d;
}
.dest-tail {
  border-top: 11px solid #16181d;
}
</style>
