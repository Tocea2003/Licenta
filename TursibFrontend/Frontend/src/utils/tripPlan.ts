// Logica pură a unei variante de călătorie: orele reale din răspunsul de rutare,
// pașii și ce variante păstrăm în listă.
//
// Orele sunt „ora de pe ceas”, ca în GTFS: le ținem ca milisecunde UTC construite din
// componentele textului (fără fus orar), fiindcă serverul nu trimite un offset consecvent.

import { bucharestClock } from '@/utils/timetablePositions'

const MINUTE = 60_000

/**
 * Semnătura pusă pe ora cerută. Orarul real are secunde întregi, iar estimarea de rezervă
 * a serverului pornește exact de la ora cerută, deci o cursă care poartă semnătura e estimată.
 */
const REQUEST_MARK = '.007'

export interface ApiSegment {
  type: string
  routeId?: number | null
  routeNumber?: string | null
  color?: string | null
  startStation?: { name?: string } | null
  endStation?: { name?: string } | null
  duration?: number
  stationCount?: number
  startTime?: string
  endTime?: string
}

export interface TripLeg {
  type: 'bus' | 'walk'
  /** null când nu știm cât durează. */
  minutes: number | null
  fromName: string
  toName: string
  routeId?: number
  routeNumber?: string
  color?: string
  /** Numărul de stații, cu tot cu cea de urcare și cea de coborâre. */
  stationCount?: number
  /** Ora de pe ceas, doar pentru curse din orar. */
  start?: number
  end?: number
}

export interface Itinerary {
  /** Când pleci de la origine (cu mersul până în stație). */
  departureAt: number
  arrivalAt: number
  /** True când serverul n-a avut orar și a estimat din viteza medie. */
  estimated: boolean
  legs: TripLeg[]
}

/** Ora de pe ceas în Sibiu (orarul e în ora locală, oricare ar fi fusul dispozitivului). */
export const toWallClock = (instant: Date): number => {
  const { date, sec } = bucharestClock(instant.getTime())
  return Date.parse(`${date}T00:00:00Z`) + sec * 1000
}

/** „2026-12-23T20:56:00+02:00” → ora de pe ceas; offsetul e ignorat intenționat. */
export function parseWallClock(value?: string | null): number | null {
  const match = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})(?::(\d{2}))?/.exec(value ?? '')
  if (!match) return null
  const [, year, month, day, hour, minute, second] = match.map(Number)
  if (year! < 2000) return null // DateTime.MinValue: ora nu a fost completată
  return Date.UTC(year!, month! - 1, day!, hour!, minute!, second || 0)
}

/** Data ("YYYY-MM-DD") și ora ("HH:MM") alese în formular, ca oră de pe ceas. */
export const wallClockFrom = (date: string, time: string): number | null => parseWallClock(`${date}T${time}`)

export const formatClock = (wall: number): string => new Date(wall).toISOString().slice(11, 16)

export const formatDay = (wall: number): string => {
  const [, month, day] = new Date(wall).toISOString().slice(0, 10).split('-')
  return `${day}.${month}`
}

export const isSameDay = (a: number, b: number): boolean => new Date(a).toISOString().slice(0, 10) === new Date(b).toISOString().slice(0, 10)

export const minutesBetween = (from: number, to: number): number => Math.round((to - from) / MINUTE)

const floorMinute = (wall: number): number => Math.floor(wall / MINUTE) * MINUTE

/** Ora trimisă serverului: locală, fără fus orar (serverul compară direct cu orarul GTFS). */
export const toRequestDateTime = (wall: number): string =>
  new Date(floorMinute(wall)).toISOString().slice(0, 19) + REQUEST_MARK

export interface ItineraryInput {
  segments: ApiSegment[]
  /** Nu poți pleca înainte (departAt) sau ajunge după (arriveBy) această oră. */
  limitAt: number
  mode: 'departAt' | 'arriveBy'
  walkStartMinutes: number
  walkEndMinutes: number
  totalDuration: number
  originName: string
  destName: string
}

/** Null dacă varianta nu are autobuz sau nu mai poate fi prinsă. */
export function buildItinerary(input: ItineraryInput): Itinerary | null {
  const { segments, mode, walkStartMinutes, walkEndMinutes, originName, destName } = input
  const busIndexes = segments.map((s, i) => (s.type === 'bus' ? i : -1)).filter(i => i >= 0)
  if (!busIndexes.length) return null

  // Mersul de la capete îl calculăm noi (de la adresa reală), deci păstrăm doar ce e între curse.
  const core = segments.slice(busIndexes[0], busIndexes[busIndexes.length - 1]! + 1)
  const firstBus = core[0]!
  const lastBus = core[core.length - 1]!
  const firstStart = parseWallClock(firstBus.startTime)
  const lastEnd = parseWallClock(lastBus.endTime)
  const timed = firstStart !== null && lastEnd !== null
  const estimated = !timed || firstBus.startTime!.includes(REQUEST_MARK)

  const span = timed ? minutesBetween(firstStart, lastEnd) : input.totalDuration
  const limit = floorMinute(input.limitAt)
  const doorToDoor = (walkStartMinutes + span + walkEndMinutes) * MINUTE

  let departureAt: number
  let arrivalAt: number
  if (estimated) {
    departureAt = mode === 'departAt' ? limit : limit - doorToDoor
    arrivalAt = departureAt + doorToDoor
  } else {
    departureAt = floorMinute(firstStart!) - walkStartMinutes * MINUTE
    arrivalAt = floorMinute(lastEnd!) + walkEndMinutes * MINUTE
    if (mode === 'departAt' ? departureAt < limit : arrivalAt > limit) return null
  }

  const legs: TripLeg[] = core.map(segment => {
    const start = estimated ? null : parseWallClock(segment.startTime)
    const end = estimated ? null : parseWallClock(segment.endTime)
    return {
      type: segment.type === 'bus' ? 'bus' : 'walk',
      minutes: start !== null && end !== null ? minutesBetween(start, end) : (segment.duration ?? null),
      fromName: segment.startStation?.name ?? '',
      toName: segment.endStation?.name ?? '',
      ...(segment.type === 'bus' && {
        routeId: segment.routeId ?? 0,
        routeNumber: segment.routeNumber ?? '',
        color: segment.color ?? '#3b82f6',
        stationCount: segment.stationCount ?? 0
      }),
      ...(start !== null && { start }),
      ...(end !== null && { end })
    }
  })

  if (walkStartMinutes > 0) {
    legs.unshift({
      type: 'walk',
      minutes: walkStartMinutes,
      fromName: originName,
      toName: firstBus.startStation?.name ?? '',
      ...(!estimated && { start: departureAt, end: departureAt + walkStartMinutes * MINUTE })
    })
  }
  if (walkEndMinutes > 0) {
    legs.push({
      type: 'walk',
      minutes: walkEndMinutes,
      fromName: lastBus.endStation?.name ?? '',
      toName: destName,
      ...(!estimated && { start: arrivalAt - walkEndMinutes * MINUTE, end: arrivalAt })
    })
  }

  return { departureAt, arrivalAt, estimated, legs }
}

export interface RankableTrip {
  type: 'direct' | 'transfer'
  departureAt: number
  arrivalAt: number
  walkToStartMinutes?: number
  walkToEndMinutes?: number
  boardingStation: { id: number }
  alightingStation: { id: number }
}

const walkOf = (trip: RankableTrip) => (trip.walkToStartMinutes ?? 0) + (trip.walkToEndMinutes ?? 0)
const pairOf = (trip: RankableTrip) => `${trip.boardingStation.id}-${trip.alightingStation.id}`

/**
 * Din toate răspunsurile: pentru fiecare înșiruire de linii păstrăm perechea de stații cu
 * cel mai puțin mers (la egalitate, cea care ajunge prima) și primele ei plecări.
 * Ordine: directe, apoi mai puțin mers, apoi plecare mai devreme.
 */
export function pickResults<T extends RankableTrip>(
  candidates: { key: string; trip: T }[],
  /** `latest`: la „ajung până la”, plecările utile sunt ultimele, nu primele. */
  { perOption = 2, limit = 8, latest = false } = {}
): T[] {
  const groups = new Map<string, T[]>()
  for (const { key, trip } of candidates) {
    const group = groups.get(key)
    if (group) group.push(trip)
    else groups.set(key, [trip])
  }

  const picked = [...groups.values()].flatMap(trips => {
    const best = trips.reduce((a, b) =>
      walkOf(b) < walkOf(a) || (walkOf(b) === walkOf(a) && b.arrivalAt < a.arrivalAt) ? b : a)
    const departures = new Map<number, T>()
    for (const trip of trips) {
      if (pairOf(trip) === pairOf(best)) departures.set(trip.departureAt, trip)
    }
    const sorted = [...departures.values()].sort((a, b) => a.departureAt - b.departureAt)
    return latest ? sorted.slice(-perOption) : sorted.slice(0, perOption)
  })

  return picked
    .sort((a, b) =>
      (a.type === b.type ? 0 : a.type === 'direct' ? -1 : 1)
      || walkOf(a) - walkOf(b)
      || a.departureAt - b.departureAt
      || a.arrivalAt - b.arrivalAt)
    .slice(0, limit)
}

/** Cheia românească „de”: 1 stație, 2–19 stații, 20 de stații. */
export const countForm = (count: number): 'One' | 'Few' | 'Many' => {
  if (count === 1) return 'One'
  const rest = count % 100
  return count === 0 || (rest > 0 && rest < 20) ? 'Few' : 'Many'
}

/** Stațiile parcurse de o cursă (fără cea de urcare). */
export const stopsRidden = (stationCount: number): number => Math.max(1, stationCount - 1)
