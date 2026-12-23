// Poziții ESTIMATE din orar (nu live): unde ar trebui să fie fiecare cursă acum, pe geometria ei.
// Logică pură, fără Vue/Leaflet. Datele vin din GET /api/twin/network?date= (Tursib.Transit, ADR-004).

import { BUCHAREST_TZ } from '@/utils/marey'
import { bearingDeg, haversineKm, type LatLngTuple } from '@/utils/geo'

/** Forma JSON a rețelei unei zile de serviciu (TransitNetworkDto, schemaVersion 1). */
export interface NetworkDto {
  schemaVersion: number
  serviceDate: string
  stops: { id: number; name: string; lat: number; lon: number }[]
  /** `coords` = [lat0, lon0, lat1, lon1, …] */
  shapes: { id: string; coords: number[] }[]
  patterns: { id: string; routeId: number; directionId: number; shapeId: string; stopIds: number[]; stopDistM: number[] }[]
  /** ore în secunde de la începutul zilei de serviciu (pot trece de 86 400) */
  trips: { id: string; routeId: number; directionId: number; patternId: string; arr: number[]; dep: number[] }[]
}

export interface PreparedShape {
  points: LatLngTuple[]
  /** distanța de la primul punct, în metri */
  cumulative: number[]
}

export interface PreparedTrip {
  id: string
  routeId: number
  directionId: number
  shape: PreparedShape
  stopNames: string[]
  stopDistM: number[]
  arr: number[]
  dep: number[]
}

export interface PreparedNetwork {
  serviceDate: string
  trips: PreparedTrip[]
}

export interface TimetableVehicle {
  /** stabil cât trăiește cursa: data de serviciu + id-ul cursei */
  id: string
  routeId: number
  directionId: number
  latitude: number
  longitude: number
  heading: number
  destination: string
  nextStopName: string
  /** ora programată la următoarea stație, în secunde de serviciu */
  nextStopSec: number
}

const clockFormat = new Intl.DateTimeFormat('en-US', {
  timeZone: BUCHAREST_TZ,
  hourCycle: 'h23',
  year: 'numeric',
  month: '2-digit',
  day: '2-digit',
  hour: '2-digit',
  minute: '2-digit',
  second: '2-digit',
})

/** Data locală (Europe/Bucharest) și secundele de la miezul nopții, ca `ServiceClock` din backend. */
export function bucharestClock(nowMs: number): { date: string; sec: number } {
  const parts = clockFormat.formatToParts(new Date(nowMs))
  const get = (type: string) => parts.find(part => part.type === type)?.value ?? '00'
  return {
    date: `${get('year')}-${get('month')}-${get('day')}`,
    sec: Number(get('hour')) * 3600 + Number(get('minute')) * 60 + Number(get('second')),
  }
}

/** `yyyy-MM-dd` mutat cu un număr de zile. */
export function shiftDate(date: string, days: number): string {
  const moved = new Date(Date.parse(`${date}T00:00:00Z`) + days * 86_400_000)
  return moved.toISOString().slice(0, 10)
}

/**
 * Momentul (ms) de la care se numără orele GTFS ale unei zile: prânzul local minus 12 ore.
 * E miezul nopții, în afară de cele două zile în care se schimbă ora.
 */
export function serviceDayStartMs(serviceDate: string): number {
  const noonUtc = Date.parse(`${serviceDate}T12:00:00Z`)
  // la prânz decalajul e deja cel de după schimbarea orei
  const offsetMs = (bucharestClock(noonUtc).sec - 43_200) * 1000
  return noonUtc - offsetMs - 43_200_000
}

/** Momentul `nowMs` în secunde ale zilei de serviciu `serviceDate` (peste 86 400 după miezul nopții). */
export function serviceSecAt(nowMs: number, serviceDate: string): number {
  return Math.floor((nowMs - serviceDayStartMs(serviceDate)) / 1000)
}

function prepareShape(coords: number[]): PreparedShape | null {
  const points: LatLngTuple[] = []
  const cumulative: number[] = []
  for (let i = 0; i + 1 < coords.length; i += 2) {
    const point: LatLngTuple = [coords[i]!, coords[i + 1]!]
    if (!Number.isFinite(point[0]) || !Number.isFinite(point[1])) return null
    const previous = points[points.length - 1]
    // la fel ca ShapeGeometry: punctele identice consecutive se comasează
    if (previous && previous[0] === point[0] && previous[1] === point[1]) continue
    cumulative.push(previous ? cumulative[cumulative.length - 1]! + haversineKm(...previous, ...point) * 1000 : 0)
    points.push(point)
  }
  return points.length >= 2 ? { points, cumulative } : null
}

/** Validează și pregătește rețeaua (distanțe cumulate o singură dată). Aruncă dacă forma e necunoscută. */
export function prepareNetwork(dto: NetworkDto): PreparedNetwork {
  if (dto?.schemaVersion !== 1 || !/^\d{4}-\d{2}-\d{2}$/.test(dto.serviceDate ?? '') ||
    ![dto.stops, dto.shapes, dto.patterns, dto.trips].every(Array.isArray)) {
    throw new Error('Unsupported network payload')
  }
  const names = new Map(dto.stops.map(stop => [stop.id, stop.name]))
  const shapes = new Map<string, PreparedShape>()
  for (const shape of dto.shapes) {
    const prepared = prepareShape(shape.coords)
    if (prepared) shapes.set(shape.id, prepared)
  }
  const patterns = new Map(dto.patterns.map(pattern => [pattern.id, pattern]))

  const trips: PreparedTrip[] = []
  for (const trip of dto.trips) {
    const pattern = patterns.get(trip.patternId)
    const shape = pattern && shapes.get(pattern.shapeId)
    if (!pattern || !shape) continue
    const count = pattern.stopIds.length
    if (count < 2 || pattern.stopDistM.length !== count || trip.arr.length !== count || trip.dep.length !== count) continue
    trips.push({
      id: trip.id,
      routeId: trip.routeId,
      directionId: trip.directionId,
      shape,
      stopNames: pattern.stopIds.map(id => names.get(id) ?? ''),
      stopDistM: pattern.stopDistM,
      arr: trip.arr,
      dep: trip.dep,
    })
  }
  return { serviceDate: dto.serviceDate, trips }
}

/** Indexul ultimei valori ≤ `value` într-un șir nedescrescător (0 dacă toate sunt mai mari). */
function lastAtOrBefore(values: readonly number[], value: number): number {
  let lo = 0
  let hi = values.length - 1
  while (lo < hi) {
    const mid = (lo + hi + 1) >> 1
    if (values[mid]! <= value) lo = mid
    else hi = mid - 1
  }
  return lo
}

/**
 * Unde e cursa la secunda `sec`: distanța pe geometrie și următoarea stație.
 * Null în afara cursei. Între două stații mișcarea e uniformă, în stație stă pe loc.
 */
export function tripProgress(trip: PreparedTrip, sec: number): { distM: number; nextIndex: number } | null {
  const last = trip.arr.length - 1
  if (sec < trip.dep[0]! || sec > trip.arr[last]!) return null
  // ultima stație din care (după orar) a plecat
  const i = lastAtOrBefore(trip.dep, sec)
  const next = Math.min(i + 1, last)
  const from = trip.stopDistM[i]!
  const travel = trip.arr[next]! - trip.dep[i]!
  const ratio = travel > 0 ? Math.min(1, (sec - trip.dep[i]!) / travel) : 1
  return { distM: from + (trip.stopDistM[next]! - from) * ratio, nextIndex: next }
}

/** Punctul și direcția de mers la `distM` metri de începutul geometriei. */
export function pointAt(shape: PreparedShape, distM: number): { latitude: number; longitude: number; heading: number } {
  const { points, cumulative } = shape
  const i = Math.min(lastAtOrBefore(cumulative, distM), points.length - 2)
  const a = points[i]!
  const b = points[i + 1]!
  const length = cumulative[i + 1]! - cumulative[i]!
  const ratio = length > 0 ? Math.min(1, Math.max(0, (distM - cumulative[i]!) / length)) : 0
  return {
    latitude: a[0] + (b[0] - a[0]) * ratio,
    longitude: a[1] + (b[1] - a[1]) * ratio,
    heading: bearingDeg(a[0], a[1], b[0], b[1]),
  }
}

/** Toate cursele în desfășurare la momentul `nowMs`, din una sau mai multe zile de serviciu. */
export function timetableVehicles(
  networks: readonly PreparedNetwork[],
  nowMs: number,
  include: (routeId: number) => boolean = () => true,
): TimetableVehicle[] {
  const vehicles: TimetableVehicle[] = []
  for (const network of networks) {
    const sec = serviceSecAt(nowMs, network.serviceDate)
    for (const trip of network.trips) {
      if (!include(trip.routeId)) continue
      const progress = tripProgress(trip, sec)
      if (!progress) continue
      vehicles.push({
        id: `${network.serviceDate}:${trip.id}`,
        routeId: trip.routeId,
        directionId: trip.directionId,
        ...pointAt(trip.shape, progress.distM),
        destination: trip.stopNames[trip.stopNames.length - 1]!,
        nextStopName: trip.stopNames[progress.nextIndex]!,
        nextStopSec: trip.arr[progress.nextIndex]!,
      })
    }
  }
  return vehicles
}
