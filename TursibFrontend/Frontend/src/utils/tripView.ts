// Ce arată panourile de călătorie de pe hartă, construit din planul planificatorului
// sau din varianta aleasă în lista de alternative.

import type { PlanResult } from '@/components/Sidebar.vue'
import type { Station } from '@/services/apiService'
import type { Alternative, AlternativeSegment } from '@/utils/tripAlternatives'

const BUS_BLUE = '#3b82f6'
const BUS_GREEN = '#10b981'
const BUS_RED = '#dc2626'
/** Planificatorul nu dă durata fiecărei curse: o estimăm din numărul de stații. */
const PLAN_MINUTES_PER_STOP = 2

/** Proprietățile panoului MultimodalDirections. */
export interface MultimodalData {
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
  busStationsCount: number
  busStartTime: string
  busEndTime: string
  departureTime: string
  arrivalTime: string
}

/** Proprietățile panoului TransferRoute. */
export interface TransferData {
  startName: string
  endName: string
  boardingStation: Station | null
  transferStation: Station | null
  transferStation2: Station | null
  alightingStation: Station | null
  route1Number: string
  route1Color: string
  route1StationsCount: number
  route2Number: string
  route2Color: string
  route2StationsCount: number
  route3Number: string
  route3Color: string
  route3StationsCount: number
  firstWalkDistance: number
  firstWalkTime: number
  busTime1: number
  busTime2: number
  busTime3: number
  secondWalkDistance: number
  secondWalkTime: number
  bus1StartTime: string
  bus1EndTime: string
  bus2StartTime: string
  bus2EndTime: string
  bus3StartTime: string
  bus3EndTime: string
  departureTime: string
  arrivalTime: string
}

export const emptyMultimodalData = (): MultimodalData => ({
  startLocation: '',
  endLocation: '',
  boardingStation: '',
  alightingStation: '',
  busLine: '',
  busColor: BUS_BLUE,
  busStationsList: [],
  firstWalkDistance: 0,
  firstWalkTime: 0,
  secondWalkDistance: 0,
  secondWalkTime: 0,
  busTime: 0,
  busStationsCount: 0,
  busStartTime: '',
  busEndTime: '',
  departureTime: '',
  arrivalTime: '',
})

export const emptyTransferData = (): TransferData => ({
  startName: '',
  endName: '',
  boardingStation: null,
  transferStation: null,
  transferStation2: null,
  alightingStation: null,
  route1Number: '',
  route1Color: BUS_BLUE,
  route1StationsCount: 0,
  route2Number: '',
  route2Color: BUS_BLUE,
  route2StationsCount: 0,
  route3Number: '',
  route3Color: BUS_RED,
  route3StationsCount: 0,
  firstWalkDistance: 0,
  firstWalkTime: 0,
  busTime1: 0,
  busTime2: 0,
  busTime3: 0,
  secondWalkDistance: 0,
  secondWalkTime: 0,
  bus1StartTime: '',
  bus1EndTime: '',
  bus2StartTime: '',
  bus2EndTime: '',
  bus3StartTime: '',
  bus3EndTime: '',
  departureTime: '',
  arrivalTime: '',
})

export interface BusLeg {
  routeId: number
  from: Station
  to: Station
}

const busSegmentsOf = (plan: PlanResult) => (plan.busSegments ?? []).filter(segment => segment.routeId > 0)

/** Stațiile de schimb ale planului; a doua există doar cu trei autobuze. */
export function planTransfers(plan: PlanResult, stations: readonly Station[]) {
  const [first, second, third] = busSegmentsOf(plan)
  const byName = (name?: string) => (name ? stations.find(s => s.name === name) ?? null : null)
  return {
    first: plan.transferStation ?? byName(first?.endStationName),
    second: third ? byName(second?.endStationName) : null,
  }
}

/** Cursele de desenat, câte una pentru fiecare dintre cele cel mult trei autobuze (null = lipsește). */
export function planBusLegs(plan: PlanResult, stations: readonly Station[]): [BusLeg | null, BusLeg | null, BusLeg | null] {
  const [first, second, third] = busSegmentsOf(plan)
  const transfers = planTransfers(plan, stations)
  const leg = (routeId: number, from: Station | null, to: Station | null): BusLeg | null =>
    routeId > 0 && from && to ? { routeId, from, to } : null
  const isTransfer = plan.type === 'transfer'

  return [
    leg(first?.routeId ?? plan.route1Id, plan.boardingStation, transfers.first ?? plan.alightingStation),
    isTransfer
      ? leg(second?.routeId ?? plan.route2Id ?? 0, transfers.first, transfers.second ?? plan.alightingStation)
      : null,
    isTransfer ? leg(third?.routeId ?? 0, transfers.second, plan.alightingStation) : null,
  ]
}

export function multimodalFromPlan(plan: PlanResult): MultimodalData {
  return {
    ...emptyMultimodalData(),
    startLocation: plan.originName,
    endLocation: plan.destName,
    boardingStation: plan.boardingStation.name,
    alightingStation: plan.alightingStation.name,
    busLine: plan.route1Number,
    busColor: plan.route1Color || BUS_BLUE,
    busStationsList: [plan.boardingStation.name, plan.alightingStation.name],
    firstWalkTime: plan.walkToStartMinutes ?? 0,
    secondWalkTime: plan.walkToEndMinutes ?? 0,
    busTime: plan.stationsBetween * PLAN_MINUTES_PER_STOP,
    busStationsCount: plan.stationsBetween ?? 0,
  }
}

export function transferFromPlan(plan: PlanResult, stations: readonly Station[]): TransferData {
  const [, second, third] = busSegmentsOf(plan)
  const transfers = planTransfers(plan, stations)
  const route2Stations = second?.stationCount ?? plan.route2StationsCount ?? 0
  const route3Stations = third?.stationCount ?? 0

  return {
    ...emptyTransferData(),
    startName: plan.originName,
    endName: plan.destName,
    boardingStation: plan.boardingStation,
    transferStation: transfers.first,
    transferStation2: transfers.second,
    alightingStation: plan.alightingStation,
    route1Number: plan.route1Number,
    route1Color: plan.route1Color || BUS_BLUE,
    route1StationsCount: plan.route1StationsCount ?? 0,
    route2Number: second?.routeNumber || plan.route2Number || '',
    route2Color: second?.color || plan.route2Color || BUS_GREEN,
    route2StationsCount: route2Stations,
    route3Number: third?.routeNumber || '',
    route3Color: third?.color || BUS_RED,
    route3StationsCount: route3Stations,
    firstWalkTime: plan.walkToStartMinutes ?? 0,
    busTime1: (plan.route1StationsCount ?? 0) * PLAN_MINUTES_PER_STOP,
    busTime2: route2Stations * PLAN_MINUTES_PER_STOP,
    busTime3: route3Stations * PLAN_MINUTES_PER_STOP,
    secondWalkTime: plan.walkToEndMinutes ?? 0,
  }
}

export interface PlaceLabels {
  yourLocation: string
  theDestination: string
}

/** Varianta „doar pe jos”. */
export function walkOnlyData(route: Alternative, labels: PlaceLabels, destinationName: string): MultimodalData {
  const walk = route.segments[0]
  return {
    ...emptyMultimodalData(),
    startLocation: labels.yourLocation,
    endLocation: destinationName,
    busColor: '',
    firstWalkDistance: walk?.distance || 0,
    firstWalkTime: walk?.duration || 0,
  }
}

/** Varianta cu un singur autobuz. */
export function directData(route: Alternative, bus: AlternativeSegment, labels: PlaceLabels): MultimodalData {
  return {
    ...emptyMultimodalData(),
    startLocation: labels.yourLocation,
    endLocation: labels.theDestination,
    boardingStation: bus.startStation!.name,
    alightingStation: bus.endStation!.name,
    busLine: bus.routeNumber!,
    busColor: bus.color || BUS_BLUE,
    busStationsList: [bus.startStation!.name, bus.endStation!.name],
    busTime: bus.duration || 0,
    busStationsCount: bus.stationCount || 0,
    busStartTime: bus.startTime || '',
    busEndTime: bus.endTime || '',
    departureTime: route.departureTime || '',
    arrivalTime: route.arrivalTime || '',
  }
}

/** Varianta cu două sau trei autobuze. */
export function transferFromAlternative(route: Alternative, labels: PlaceLabels): TransferData {
  const [first, second, third] = route.segments.filter(s => s.type === 'bus')
  const transfer = route.segments.find(s => s.type === 'transfer')
  const last = third ?? second!

  return {
    ...emptyTransferData(),
    startName: labels.yourLocation,
    endName: labels.theDestination,
    boardingStation: first!.startStation!,
    transferStation: transfer?.station || first!.endStation!,
    transferStation2: third ? second!.endStation! : null,
    alightingStation: last.endStation!,
    route1Number: first!.routeNumber!,
    route1Color: first!.color || BUS_BLUE,
    route1StationsCount: first!.stationCount || 0,
    route2Number: second!.routeNumber!,
    route2Color: second!.color || BUS_GREEN,
    route2StationsCount: second!.stationCount || 0,
    route3Number: third?.routeNumber || '',
    route3Color: third?.color || BUS_RED,
    route3StationsCount: third?.stationCount || 0,
    busTime1: first!.duration || 0,
    busTime2: second!.duration || 0,
    busTime3: third?.duration || 0,
    bus1StartTime: first!.startTime || '',
    bus1EndTime: first!.endTime || '',
    bus2StartTime: second!.startTime || '',
    bus2EndTime: second!.endTime || '',
    bus3StartTime: third?.startTime || '',
    bus3EndTime: third?.endTime || '',
    departureTime: route.departureTime || '',
    arrivalTime: route.arrivalTime || '',
  }
}
