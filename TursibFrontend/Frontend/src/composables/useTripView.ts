// Călătoria desenată pe hartă: indicațiile pe jos până la o stație, planul primit din
// planificator sau varianta aleasă, cu liniile și datele panourilor lor.

import { ref, shallowRef } from 'vue'
import type { PlanResult } from '@/components/Sidebar.vue'
import apiService, { type Station } from '@/services/apiService'
import { buildBusSegmentPath, buildWalkingPath } from '@/services/tripGeometry'
import type { LatLngTuple } from '@/utils/geo'
import type { Alternative, AlternativeSegment } from '@/utils/tripAlternatives'
import {
  directData,
  emptyMultimodalData,
  emptyTransferData,
  multimodalFromPlan,
  planBusLegs,
  transferFromAlternative,
  transferFromPlan,
  walkOnlyData,
} from '@/utils/tripView'

export interface Place {
  lat: number
  lon: number
  name: string
}

export interface TripViewOptions {
  stations: () => Station[]
  /** încadrează punctele în porțiunea de hartă neacoperită */
  fit: (points: LatLngTuple[]) => void
  /** s-au deschis indicațiile pe jos */
  onDirectionsOpened: () => void
  onDirectionsClosed: () => void
  /** s-a închis panoul unei călătorii */
  onTripClosed: () => void
  t: (key: string) => string
}

export function useTripView(options: TripViewOptions) {
  const showDirections = ref(false)
  const showMultimodal = ref(false)
  const showTransfer = ref(false)
  const multimodalData = ref(emptyMultimodalData())
  const transferData = ref(emptyTransferData())

  const walkingStart = ref<Place | null>(null)
  const walkingEnd = ref<Place | null>(null)
  const snappedStart = ref<{ lat: number; lon: number } | null>(null)
  const snappedEnd = ref<{ lat: number; lon: number } | null>(null)

  /** primul autobuz al călătoriei sau, în modul indicații, traseul pe jos */
  const primaryPath = shallowRef<LatLngTuple[]>([])
  const secondBusPath = shallowRef<LatLngTuple[]>([])
  const thirdBusPath = shallowRef<LatLngTuple[]>([])
  const walkToStartPath = shallowRef<LatLngTuple[]>([])
  const walkFromEndPath = shallowRef<LatLngTuple[]>([])

  /** capetele călătoriei (nu ale stațiilor) */
  const origin = ref<{ lat: number; lon: number } | null>(null)
  const destination = ref<Place | null>(null)

  const labels = () => ({ yourLocation: options.t('yourLocation'), theDestination: options.t('theDestination') })
  const stationPoint = (station: Station) => ({ lat: station.latitude, lon: station.longitude })

  function clearPaths() {
    primaryPath.value = []
    secondBusPath.value = []
    thirdBusPath.value = []
    walkToStartPath.value = []
    walkFromEndPath.value = []
  }

  function clearDirections() {
    walkingStart.value = null
    walkingEnd.value = null
    snappedStart.value = null
    snappedEnd.value = null
  }

  async function drawPlan(plan: PlanResult) {
    clearPaths()
    showMultimodal.value = false
    showTransfer.value = false
    showDirections.value = false

    const { boardingStation: boarding, alightingStation: alighting } = plan
    const planOrigin = { lat: plan.originLat, lon: plan.originLon }
    const planDestination = { lat: plan.destLat, lon: plan.destLon, name: plan.destName }
    const points: LatLngTuple[] = []

    // Mers pe jos până la stație doar dacă originea e o adresă
    if (plan.walkToStartMinutes && plan.walkToStartMinutes > 0) {
      walkToStartPath.value = await buildWalkingPath(planOrigin, stationPoint(boarding))
      points.push(...walkToStartPath.value)
    } else {
      points.push([plan.originLat, plan.originLon])
    }

    const busPaths = [primaryPath, secondBusPath, thirdBusPath]
    for (const [index, leg] of planBusLegs(plan, options.stations()).entries()) {
      if (!leg) continue
      const path = await buildBusSegmentPath(leg.routeId, leg.from, leg.to)
      if (path.length === 0) continue
      busPaths[index]!.value = path
      points.push(...path)
    }

    if (plan.walkToEndMinutes && plan.walkToEndMinutes > 0) {
      walkFromEndPath.value = await buildWalkingPath(stationPoint(alighting), planDestination)
      points.push(...walkFromEndPath.value)
    } else {
      points.push([plan.destLat, plan.destLon])
    }

    origin.value = planOrigin
    destination.value = planDestination

    if (plan.type === 'direct') {
      multimodalData.value = multimodalFromPlan(plan)
      showMultimodal.value = true
    } else if (plan.type === 'transfer' && plan.transferStation) {
      transferData.value = transferFromPlan(plan, options.stations())
      showTransfer.value = true
    }

    options.fit(points)
  }

  /** Geometria unei curse din lista de alternative, care își numește doar linia. */
  async function alternativeBusPath(bus: AlternativeSegment): Promise<LatLngTuple[]> {
    const routes = await apiService.getRoutes()
    const route = routes.find(r => r.routeNumber === bus.routeNumber)
    return route ? buildBusSegmentPath(route.id, bus.startStation!, bus.endStation!) : []
  }

  async function walkToAndFrom(first: Station, last: Station) {
    if (!origin.value || !destination.value) return
    walkToStartPath.value = await buildWalkingPath(origin.value, stationPoint(first))
    walkFromEndPath.value = await buildWalkingPath(stationPoint(last), destination.value)
  }

  async function drawWalkOnly(route: Alternative) {
    if (!origin.value || !destination.value) return
    walkToStartPath.value = await buildWalkingPath(origin.value, destination.value)
    multimodalData.value = walkOnlyData(route, labels(), destination.value.name)
    showMultimodal.value = true
    showTransfer.value = false
    if (walkToStartPath.value.length > 0) options.fit(walkToStartPath.value)
  }

  async function drawDirect(route: Alternative, bus: AlternativeSegment) {
    const routes = await apiService.getRoutes()
    const found = routes.find(r => r.routeNumber === bus.routeNumber)
    if (!found) return
    const busPath = await buildBusSegmentPath(found.id, bus.startStation!, bus.endStation!)
    await walkToAndFrom(bus.startStation!, bus.endStation!)
    const points = [...walkToStartPath.value, ...busPath, ...walkFromEndPath.value]

    primaryPath.value = busPath
    multimodalData.value = directData(route, bus, labels())
    showMultimodal.value = true
    if (points.length > 0) options.fit(points)
  }

  async function drawTransfers(route: Alternative, buses: AlternativeSegment[]) {
    const busPaths: LatLngTuple[][] = []
    for (const bus of buses.slice(0, 3)) busPaths.push(await alternativeBusPath(bus))
    await walkToAndFrom(buses[0]!.startStation!, (buses[2] ?? buses[1]!).endStation!)
    const points = [...walkToStartPath.value, ...busPaths.flat(), ...walkFromEndPath.value]

    primaryPath.value = busPaths[0]!
    secondBusPath.value = busPaths[1]!
    thirdBusPath.value = busPaths[2] ?? []
    transferData.value = transferFromAlternative(route, labels())
    showTransfer.value = true
    showMultimodal.value = false
    if (points.length > 0) options.fit(points)
  }

  async function drawAlternative(route: Alternative) {
    clearPaths()
    if (!route.segments || route.segments.length === 0) return
    const buses = route.segments.filter(s => s.type === 'bus')

    if (buses.length === 0) {
      if (route.routeType === 'walk-only') await drawWalkOnly(route)
      return
    }
    try {
      if (buses.length === 1) await drawDirect(route, buses[0]!)
      else await drawTransfers(route, buses)
    } catch {
      // fără geometrie nu deschidem panoul
    }
  }

  function openDirections(start: Place, station: Station) {
    walkingStart.value = start
    walkingEnd.value = { ...stationPoint(station), name: station.name }
    showDirections.value = true
    options.onDirectionsOpened()
    options.fit([[start.lat, start.lon], [station.latitude, station.longitude]])
  }

  function setDirectionsPath(path: LatLngTuple[]) {
    primaryPath.value = path
  }

  function setSnapped(start: { lat: number; lon: number }, end: { lat: number; lon: number }) {
    snappedStart.value = start
    snappedEnd.value = end
  }

  function closeDirections() {
    showDirections.value = false
    primaryPath.value = []
    clearDirections()
    options.onDirectionsClosed()
  }

  function closeTrip() {
    clearPaths()
    clearDirections()
    options.onTripClosed()
  }

  function closeMultimodal() {
    showMultimodal.value = false
    closeTrip()
    multimodalData.value = emptyMultimodalData()
  }

  function closeTransfer() {
    showTransfer.value = false
    closeTrip()
    transferData.value = emptyTransferData()
  }

  return {
    showDirections, showMultimodal, showTransfer, multimodalData, transferData,
    walkingStart, walkingEnd, snappedStart, snappedEnd,
    primaryPath, secondBusPath, thirdBusPath, walkToStartPath, walkFromEndPath,
    origin, destination,
    drawPlan, drawAlternative, openDirections, setDirectionsPath, setSnapped,
    closeDirections, closeMultimodal, closeTransfer,
  }
}
