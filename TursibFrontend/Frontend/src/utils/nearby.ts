// Logica pură din spatele panoului „Lângă tine”: stații apropiate, plecări din orar și sosiri live.
import type { StationScheduleEntry } from '@/services/apiService'
import type { BusLocation } from '@/types/bus'
import { haversineKm, type GeoPoint } from '@/utils/geo'
import { isStaleBus, timestampToMs } from '@/utils/liveBuses'
import { DELAYED_AFTER_SECONDS } from '@/utils/mapStatus'

export const NEARBY_RADIUS_M = 400
export const NEARBY_MIN_STOPS = 3
export const NEARBY_MAX_STOPS = 6
/** Peste această distanță de cea mai apropiată stație, utilizatorul nu e „lângă” rețea. */
export const OUT_OF_NETWORK_M = 3000
/** Mers pe jos: 80 m pe minut (4,8 km/h), în linie dreaptă. */
export const WALK_M_PER_MIN = 80
/** Cât în viitor căutăm următoarea plecare din orar. */
export const DEPARTURE_WINDOW_MIN = 180
/** Până aici afișăm „N min”, mai târziu ora. */
export const COUNTDOWN_LIMIT_MIN = 30
export const MAX_LINES_PER_STOP = 6

export interface NearbyStop<S extends GeoPoint = GeoPoint> {
  station: S
  distanceM: number
}

/** Stațiile din raza dată; dacă sunt prea puține, completăm cu cele mai apropiate. */
export function nearbyStops<S extends GeoPoint>(
  stations: readonly S[],
  point: { lat: number; lon: number },
  { radiusM = NEARBY_RADIUS_M, min = NEARBY_MIN_STOPS, max = NEARBY_MAX_STOPS } = {},
): NearbyStop<S>[] {
  const sorted = stations
    .map(station => ({
      station,
      distanceM: haversineKm(point.lat, point.lon, station.latitude, station.longitude) * 1000,
    }))
    .sort((a, b) => a.distanceM - b.distanceM)
  const inRadius = sorted.filter(stop => stop.distanceM <= radiusM).length
  return sorted.slice(0, Math.min(max, Math.max(min, inRadius)))
}

export const walkMinutes = (distanceM: number): number => Math.max(1, Math.ceil(distanceM / WALK_M_PER_MIN))

/** „120 m”, „1,4 km” (rotunjit la 10 m sub un kilometru). */
export function formatDistance(distanceM: number, locale: string): string {
  const rounded = Math.round(distanceM / 10) * 10
  if (rounded < 1000) return `${rounded} m`
  return `${new Intl.NumberFormat(locale, { maximumFractionDigits: 1 }).format(distanceM / 1000)} km`
}

const sibiuClock = new Intl.DateTimeFormat('en-GB', {
  timeZone: 'Europe/Bucharest',
  hourCycle: 'h23',
  hour: '2-digit',
  minute: '2-digit',
})

/** Minute de la miezul nopții în Sibiu (orarul GTFS e în ora locală, nu în cea a dispozitivului). */
export function sibiuMinutes(now: number): number {
  const [hours, minutes] = sibiuClock.format(new Date(now)).split(':')
  return Number(hours) * 60 + Number(minutes)
}

/** „HH:MM(:SS)” → minute; GTFS permite ore ≥ 24 pentru cursele de după miezul nopții. */
export function parseGtfsMinutes(time: string): number | null {
  const match = /^(\d{1,2}):(\d{2})/.exec(time.trim())
  if (!match) return null
  return Number(match[1]) * 60 + Number(match[2])
}

export const formatClockMinutes = (minutes: number): string => {
  const inDay = ((minutes % 1440) + 1440) % 1440
  return `${String(Math.floor(inDay / 60)).padStart(2, '0')}:${String(inDay % 60).padStart(2, '0')}`
}

export interface Departure {
  routeId: number
  routeNumber: string
  color: string
  /** minute până la plecare */
  inMinutes: number
  /** ora din orar, „HH:MM”; lipsește la sosirile live */
  clock?: string
  live: boolean
}

export interface LineMeta {
  routeColors: Record<number, string>
  routeNumbers: Record<number, string>
}

const FALLBACK_COLOR = '#5f6672'

/** Următoarea plecare din orar pentru fiecare linie, în fereastra dată. */
export function scheduledDepartures(
  schedule: readonly StationScheduleEntry[],
  nowMinutes: number,
  meta: LineMeta,
  windowMin = DEPARTURE_WINDOW_MIN,
): Departure[] {
  const next = new Map<number, Departure>()
  for (const entry of schedule) {
    const at = parseGtfsMinutes(entry.departureTime)
    if (at === null) continue
    // azi, coada de ieri de după miezul nopții (ore ≥ 24) sau primele curse de mâine
    const waits = [at - nowMinutes, at - nowMinutes - 1440, at - nowMinutes + 1440].filter(
      wait => wait >= 0 && wait <= windowMin,
    )
    if (waits.length === 0) continue
    const inMinutes = Math.min(...waits)
    const current = next.get(entry.routeId)
    if (current && current.inMinutes <= inMinutes) continue
    next.set(entry.routeId, {
      routeId: entry.routeId,
      routeNumber: entry.routeNumber,
      color: entry.routeColor || meta.routeColors[entry.routeId] || FALLBACK_COLOR,
      inMinutes,
      clock: formatClockMinutes(at),
      live: false,
    })
  }
  return [...next.values()]
}

/** Predicția digital twin-ului pentru o stație (GET /api/twin/stops/{id}/predictions). */
export interface StopPrediction {
  routeId: number
  etaSec: number
}

/**
 * Timpii cu adevărat live pentru o stație: predicțiile twin-ului și ETA-ul raportat de autobuzele
 * care au stația ca următoare oprire. Nu estimăm nimic din distanță.
 */
export function liveDepartures(
  stopId: number,
  buses: readonly BusLocation[],
  predictions: readonly StopPrediction[],
  meta: LineMeta,
  now: number,
): Departure[] {
  const soonest = new Map<number, { seconds: number; routeNumber?: string }>()
  const offer = (routeId: number, seconds: number, routeNumber?: string) => {
    const current = soonest.get(routeId)
    if (!current || seconds < current.seconds) soonest.set(routeId, { seconds, routeNumber })
  }

  for (const prediction of predictions) {
    if (Number.isFinite(prediction.etaSec) && prediction.etaSec >= 0) offer(prediction.routeId, prediction.etaSec)
  }
  const predicted = new Set(soonest.keys())

  for (const bus of buses) {
    if (bus.nextStationId !== stopId || predicted.has(bus.routeId)) continue
    const eta = bus.nextStationEta
    if (typeof eta !== 'number' || !Number.isFinite(eta) || eta < 0) continue
    const seenAt = timestampToMs(bus.timestamp)
    if (seenAt === null || isStaleBus(bus, now, DELAYED_AFTER_SECONDS)) continue
    offer(bus.routeId, Math.max(0, eta - (now - seenAt) / 1000), bus.routeNumber)
  }

  return [...soonest].map(([routeId, { seconds, routeNumber }]) => ({
    routeId,
    routeNumber: routeNumber || meta.routeNumbers[routeId] || String(routeId),
    color: meta.routeColors[routeId] || FALLBACK_COLOR,
    inMinutes: Math.floor(seconds / 60),
    live: true,
  }))
}

/** Un singur rând pe linie (live înlocuiește orarul), cele mai apropiate primele. */
export function mergeDepartures(scheduled: Departure[], live: Departure[], max = MAX_LINES_PER_STOP): Departure[] {
  const byRoute = new Map(scheduled.map(departure => [departure.routeId, departure]))
  for (const departure of live) byRoute.set(departure.routeId, departure)
  return [...byRoute.values()]
    .sort((a, b) => a.inMinutes - b.inMinutes || a.routeNumber.localeCompare(b.routeNumber, undefined, { numeric: true }))
    .slice(0, max)
}

export function departureLabel(departure: Departure): string {
  if (departure.inMinutes < 1) return '<1 min'
  if (departure.inMinutes <= COUNTDOWN_LIMIT_MIN || !departure.clock) return `${departure.inMinutes} min`
  return departure.clock
}
