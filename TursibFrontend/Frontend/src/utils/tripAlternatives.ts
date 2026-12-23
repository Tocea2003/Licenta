// Variantele oferite pentru o destinație aleasă pe hartă: cele de la server, estimarea locală
// de rezervă, mersul pe jos și intrarea din istoric.

import type { Route, Station } from '@/services/apiService'
import type { TripHistoryItem } from '@/services/tripHistoryService'
import { haversineKm } from '@/utils/geo'

export interface AlternativeSegment {
  type: string
  routeNumber?: string
  routeName?: string
  color?: string
  startStation?: Station
  endStation?: Station
  station?: Station
  /** minute */
  duration: number
  stationCount?: number
  /** metri, doar pentru mersul pe jos */
  distance?: number
  startTime?: string
  endTime?: string
}

export interface Alternative {
  routeId?: number | string
  routeNumber?: string
  /** 'direct', 'transfer' sau 'walk-only' */
  routeType: string
  totalDuration: number
  totalStations?: number
  routeRank: number
  routeCategory: string
  departureTime?: string
  arrivalTime?: string
  segments: AlternativeSegment[]
}

const MAX_ALTERNATIVES = 3
/** Estimarea locală: minute pe stație și pentru schimb. */
const MINUTES_PER_STOP = 3
const TRANSFER_MINUTES = 5
const MAX_LOCAL_TRANSFERS = 2
const WALK_KMH = 5
/** Sub această distanță mersul pe jos e oferit chiar dacă autobuzul e mai rapid. */
const WALKABLE_KM = 3

/** Primele trei variante ale serverului, cele mai rapide întâi, cu rang și etichetă. */
export function rankServerAlternatives(
  routes: Alternative[],
  labels: { fastest: string; noTransfer: string },
): Alternative[] {
  return [...routes]
    .sort((a, b) => (a.totalDuration ?? 0) - (b.totalDuration ?? 0))
    .slice(0, MAX_ALTERNATIVES)
    .map((route, index) => ({
      ...route,
      routeRank: route.routeRank ?? index + 1,
      routeCategory: route.routeCategory || (
        index === 0 ? labels.fastest : route.routeType === 'direct' ? labels.noTransfer : ''
      ),
    }))
}

/** Estimare din stațiile liniilor, când serverul nu răspunde: directe și cel mult două cu schimb. */
export function estimateAlternatives(
  startStationId: number,
  endStationId: number,
  routes: readonly Route[],
  stationsByRoute: ReadonlyMap<number, Station[]>,
  labels: { fastest: string; longer: string } = { fastest: 'fastest', longer: 'scenic' },
): Alternative[] {
  const stationsOf = (route: Route) => stationsByRoute.get(route.id) ?? []
  const indexOf = (stations: Station[], id: number) => stations.findIndex(s => s.id === id)
  const alternatives: Alternative[] = []
  const busSegment = (route: Route, from: Station, to: Station, stationCount: number): AlternativeSegment => ({
    type: 'bus',
    routeNumber: route.routeNumber,
    color: route.color,
    startStation: from,
    endStation: to,
    stationCount,
    duration: stationCount * MINUTES_PER_STOP,
  })

  for (const route of routes) {
    const stations = stationsOf(route)
    const start = indexOf(stations, startStationId)
    const end = indexOf(stations, endStationId)
    if (start === -1 || end === -1 || start === end) continue
    const segment = busSegment(route, stations[start]!, stations[end]!, Math.abs(end - start))
    alternatives.push({
      routeId: route.id,
      routeNumber: route.routeNumber,
      routeType: 'direct',
      totalDuration: segment.duration,
      routeRank: 0,
      routeCategory: '',
      segments: [segment],
    })
  }

  const withStart = routes.filter(r => indexOf(stationsOf(r), startStationId) !== -1)
  const withEnd = routes.filter(r => indexOf(stationsOf(r), endStationId) !== -1)
  let transfers = 0
  for (const first of withStart) {
    const stations1 = stationsOf(first)
    for (const second of withEnd) {
      if (transfers >= MAX_LOCAL_TRANSFERS) break
      if (first.id === second.id) continue
      const stations2 = stationsOf(second)
      const transfer = stations1.find(s1 => stations2.some(s2 => s2.id === s1.id))
      if (!transfer) continue

      const start = indexOf(stations1, startStationId)
      const end = indexOf(stations2, endStationId)
      const leg1 = busSegment(first, stations1[start]!, transfer, Math.abs(indexOf(stations1, transfer.id) - start))
      const leg2 = busSegment(second, transfer, stations2[end]!, Math.abs(end - indexOf(stations2, transfer.id)))
      alternatives.push({
        routeId: `${first.id}-${second.id}`,
        routeNumber: `${first.routeNumber} → ${second.routeNumber}`,
        routeType: 'transfer',
        totalDuration: leg1.duration + leg2.duration + TRANSFER_MINUTES,
        routeRank: 0,
        routeCategory: '',
        segments: [leg1, { type: 'transfer', station: transfer, duration: TRANSFER_MINUTES }, leg2],
      })
      transfers++
    }
  }

  alternatives.sort((a, b) => a.totalDuration - b.totalDuration)
  if (alternatives.length > 0) {
    alternatives[0]!.routeCategory = labels.fastest
    if (alternatives.length > 1) alternatives[alternatives.length - 1]!.routeCategory = labels.longer
  }
  alternatives.forEach((alternative, index) => { alternative.routeRank = index + 1 })
  return alternatives.slice(0, MAX_ALTERNATIVES)
}

/**
 * Adaugă mersul pe jos când distanța e mică sau când nu pierde în fața celui mai rapid autobuz
 * (deci mereu când nu există niciun autobuz).
 */
export function withWalkOption(
  alternatives: readonly Alternative[],
  from: { lat: number; lon: number },
  to: { lat: number; lon: number },
  walkLabel: string,
): Alternative[] {
  const km = haversineKm(from.lat, from.lon, to.lat, to.lon)
  const minutes = Math.round((km / WALK_KMH) * 60)
  const fastestBus = alternatives.length > 0 ? alternatives[0]!.totalDuration : Infinity
  if (!(km < WALKABLE_KM || minutes <= fastestBus)) return [...alternatives]

  const walk: Alternative = {
    routeId: 'walk-only',
    routeNumber: '',
    routeType: 'walk-only',
    totalDuration: minutes,
    routeRank: 0,
    routeCategory: minutes <= fastestBus ? walkLabel : '',
    segments: [{ type: 'walk', duration: minutes, distance: Math.round(km * 1000) }],
  }
  const all = minutes <= fastestBus ? [walk, ...alternatives] : [...alternatives, walk]
  return all.map((alternative, index) => ({ ...alternative, routeRank: index + 1 }))
}

/** Ce păstrăm în istoric despre varianta aleasă. */
export function historyEntry(
  route: Alternative,
  from: { lat: number; lon: number },
  to: { lat: number; lon: number; name: string },
  originLabel: string,
): Omit<TripHistoryItem, 'id' | 'timestamp'> {
  const busSegments = route.segments?.filter(s => s.type === 'bus') ?? []
  return {
    startLocation: originLabel,
    endLocation: to.name,
    startCoords: from,
    endCoords: { lat: to.lat, lon: to.lon },
    routeType: busSegments.length === 1 ? 'direct' : 'transfer',
    routeDetails: {
      busLines: busSegments.map(s => s.routeNumber!),
      totalDuration: route.totalDuration || 0,
      totalStations: route.totalStations || 0,
      transferStation: busSegments.length > 1 ? busSegments[0]!.endStation?.name : undefined,
    },
  }
}
