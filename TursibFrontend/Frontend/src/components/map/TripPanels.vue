<script setup lang="ts">
// Panourile călătoriei de peste hartă: pașii (direct sau cu schimb), istoricul, indicațiile pe jos
// și lista de variante.
import MultimodalDirections from '@/components/MultimodalDirections.vue'
import TransferRoute from '@/components/TransferRoute.vue'
import TripHistory from '@/components/TripHistory.vue'
import WalkingDirections from '@/components/WalkingDirections.vue'
import AlternativeRoutesPanel from '@/components/AlternativeRoutesPanel.vue'
import type { TripHistoryItem } from '@/services/tripHistoryService'
import type { LatLngTuple } from '@/utils/geo'
import type { Alternative } from '@/utils/tripAlternatives'
import type { MultimodalData, TransferData } from '@/utils/tripView'

type Point = { lat: number; lon: number }

defineProps<{
  showDirections: boolean
  showMultimodal: boolean
  showTransfer: boolean
  showHistory: boolean
  showAlternatives: boolean
  multimodal: MultimodalData
  transfer: TransferData
  alternatives: Alternative[]
  walkingStart: (Point & { name: string }) | null
  walkingEnd: (Point & { name: string }) | null
}>()

defineEmits<{
  closeMultimodal: []
  closeTransfer: []
  closeDirections: []
  closeHistory: []
  closeAlternatives: []
  selectTrip: [trip: TripHistoryItem]
  selectRoute: [route: Alternative]
  walkingRoute: [geometry: LatLngTuple[]]
  snappedCoordinates: [start: Point, end: Point]
}>()
</script>

<template>
  <!-- Panoul multimodal (mers pe jos + autobuz + mers pe jos) -->
  <MultimodalDirections
    v-if="showMultimodal && !showTransfer"
    v-bind="multimodal"
    :visible="showMultimodal"
    @close="$emit('closeMultimodal')"
  />

  <!-- Panoul pentru trasee cu transfer -->
  <TransferRoute
    v-if="showTransfer"
    v-bind="transfer"
    :visible="showTransfer"
    @close="$emit('closeTransfer')"
  />

  <!-- Panoul pentru istoric călătorii -->
  <TripHistory
    :visible="showHistory"
    @close="$emit('closeHistory')"
    @select-trip="$emit('selectTrip', $event)"
  />

  <!-- Panoul de direcții de mers pe jos (pentru căutări simple) -->
  <WalkingDirections
    v-if="!showMultimodal && !showTransfer"
    :visible="showDirections"
    :start-lat="walkingStart?.lat"
    :start-lon="walkingStart?.lon"
    :end-lat="walkingEnd?.lat"
    :end-lon="walkingEnd?.lon"
    :start-name="walkingStart?.name"
    :end-name="walkingEnd?.name"
    @close="$emit('closeDirections')"
    @route-calculated="$emit('walkingRoute', $event)"
    @snapped-coordinates="(start: Point, end: Point) => $emit('snappedCoordinates', start, end)"
  />

  <slot />

  <AlternativeRoutesPanel
    v-if="showAlternatives"
    :routes="alternatives"
    @close="$emit('closeAlternatives')"
    @select-route="$emit('selectRoute', $event)"
  />
</template>
