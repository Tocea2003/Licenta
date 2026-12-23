<template>
  <TripSheet v-if="visible" :label="t('completeRoute')" :view="view" @close="$emit('close')" />
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { useLanguage } from '@/composables/useLanguage'
import TripSheet from '@/components/sidebar/TripSheet.vue'
import { selectedTrip } from '@/components/sidebar/selectedTrip'
import { viewFromPlan, type TripView, type ViewLeg } from '@/components/sidebar/tripView'
import { formatClock, minutesBetween, parseWallClock } from '@/utils/tripPlan'

const { t } = useLanguage()

const props = defineProps<{
  visible: boolean
  startLocation: string
  endLocation: string
  boardingStation: string
  alightingStation: string
  busLine: string
  busColor: string
  busStationsList: string[]
  firstWalkDistance: number
  firstWalkTime: number
  secondWalkDistance: number
  secondWalkTime: number
  busTime: number
  busStationsCount?: number
  busStartTime?: string
  busEndTime?: string
  departureTime?: string
  arrivalTime?: string
}>()

defineEmits<{
  close: []
}>()

/** Varianta din panou, dacă MapView o afișează chiar pe aceea (el o trimite fără ore). */
const plan = computed(() => {
  const trip = selectedTrip.value
  return trip && !props.departureTime
    && trip.type === 'direct'
    && trip.originName === props.startLocation
    && trip.destName === props.endLocation
    && trip.boardingStation.name === props.boardingStation
    && trip.route1Number === props.busLine
    ? trip : null
})

const view = computed<TripView>(() => {
  if (plan.value) return viewFromPlan(plan.value)

  const start = parseWallClock(props.busStartTime)
  const end = parseWallClock(props.busEndTime)
  const departure = parseWallClock(props.departureTime)
  const arrival = parseWallClock(props.arrivalTime)
  const legs: ViewLeg[] = []

  if (props.firstWalkDistance > 0 || props.firstWalkTime > 0) {
    legs.push({
      type: 'walk',
      minutes: props.firstWalkTime || null,
      distanceM: props.firstWalkDistance,
      fromName: props.startLocation,
      toName: props.boardingStation || props.endLocation
    })
  }
  if (props.busLine) {
    legs.push({
      type: 'bus',
      // Fără ore din orar, durata primită e doar o presupunere pe stații: n-o afișăm
      minutes: start !== null && end !== null ? minutesBetween(start, end) : null,
      fromName: props.boardingStation,
      toName: props.alightingStation,
      routeNumber: props.busLine,
      color: props.busColor,
      stationCount: props.busStationsCount || props.busStationsList.length,
      stationNames: props.busStationsList,
      ...(start !== null && { start }),
      ...(end !== null && { end })
    })
  }
  if (props.secondWalkDistance > 0 || props.secondWalkTime > 0) {
    legs.push({
      type: 'walk',
      minutes: props.secondWalkTime || null,
      distanceM: props.secondWalkDistance,
      fromName: props.alightingStation,
      toName: props.endLocation
    })
  }

  return {
    destination: props.endLocation,
    departure: departure !== null ? formatClock(departure) : '',
    arrival: arrival !== null ? formatClock(arrival) : '',
    minutes: departure !== null && arrival !== null
      ? minutesBetween(departure, arrival)
      : props.busLine ? null : props.firstWalkTime || null,
    estimated: false,
    legs
  }
})
</script>
