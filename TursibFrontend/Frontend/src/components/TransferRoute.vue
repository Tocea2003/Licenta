<template>
  <TripSheet v-if="visible" :label="t('routeWithTransfer')" :view="view" @close="$emit('close')" />
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { useLanguage } from '@/composables/useLanguage'
import TripSheet from '@/components/sidebar/TripSheet.vue'
import { selectedTrip } from '@/components/sidebar/selectedTrip'
import { viewFromPlan, type TripView, type ViewLeg } from '@/components/sidebar/tripView'
import { formatClock, minutesBetween, parseWallClock } from '@/utils/tripPlan'

const { t } = useLanguage()

interface Station {
  id: number
  name: string
  latitude: number
  longitude: number
}

const props = defineProps<{
  visible: boolean
  startName: string
  endName: string
  boardingStation: Station | null
  transferStation: Station | null
  transferStation2?: Station | null
  alightingStation: Station | null
  route1Number: string
  route1Color: string
  route1StationsCount: number
  route2Number: string
  route2Color: string
  route2StationsCount: number
  route3Number?: string
  route3Color?: string
  route3StationsCount?: number
  firstWalkDistance: number
  firstWalkTime: number
  busTime1: number
  busTime2: number
  busTime3?: number
  secondWalkDistance: number
  secondWalkTime: number
  bus1StartTime?: string
  bus1EndTime?: string
  bus2StartTime?: string
  bus2EndTime?: string
  bus3StartTime?: string
  bus3EndTime?: string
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
    && trip.type === 'transfer'
    && trip.originName === props.startName
    && trip.destName === props.endName
    && trip.boardingStation.name === props.boardingStation?.name
    && trip.route1Number === props.route1Number
    ? trip : null
})

const busLeg = (
  routeNumber: string, color: string, stationCount: number,
  from: Station | null | undefined, to: Station | null | undefined,
  startTime?: string, endTime?: string
): ViewLeg => {
  const start = parseWallClock(startTime)
  const end = parseWallClock(endTime)
  return {
    type: 'bus',
    // Fără ore din orar, durata primită e doar o presupunere pe stații: n-o afișăm
    minutes: start !== null && end !== null ? minutesBetween(start, end) : null,
    fromName: from?.name ?? '',
    toName: to?.name ?? '',
    routeNumber,
    color,
    stationCount,
    ...(start !== null && { start }),
    ...(end !== null && { end })
  }
}

const view = computed<TripView>(() => {
  if (plan.value) return viewFromPlan(plan.value)

  const hasThirdBus = Boolean(props.route3Number && props.transferStation2)
  const departure = parseWallClock(props.departureTime)
  const arrival = parseWallClock(props.arrivalTime)
  const legs: ViewLeg[] = []

  if (props.firstWalkDistance > 0 || props.firstWalkTime > 0) {
    legs.push({
      type: 'walk',
      minutes: props.firstWalkTime || null,
      distanceM: props.firstWalkDistance,
      fromName: props.startName,
      toName: props.boardingStation?.name ?? ''
    })
  }
  legs.push(busLeg(props.route1Number, props.route1Color, props.route1StationsCount,
    props.boardingStation, props.transferStation, props.bus1StartTime, props.bus1EndTime))
  legs.push(busLeg(props.route2Number, props.route2Color, props.route2StationsCount,
    props.transferStation, hasThirdBus ? props.transferStation2 : props.alightingStation,
    props.bus2StartTime, props.bus2EndTime))
  if (hasThirdBus) {
    legs.push(busLeg(props.route3Number!, props.route3Color ?? '', props.route3StationsCount ?? 0,
      props.transferStation2, props.alightingStation, props.bus3StartTime, props.bus3EndTime))
  }
  if (props.secondWalkDistance > 0 || props.secondWalkTime > 0) {
    legs.push({
      type: 'walk',
      minutes: props.secondWalkTime || null,
      distanceM: props.secondWalkDistance,
      fromName: props.alightingStation?.name ?? '',
      toName: props.endName
    })
  }

  return {
    destination: props.endName,
    departure: departure !== null ? formatClock(departure) : '',
    arrival: arrival !== null ? formatClock(arrival) : '',
    minutes: departure !== null && arrival !== null ? minutesBetween(departure, arrival) : null,
    estimated: false,
    legs
  }
})
</script>
