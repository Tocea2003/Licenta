import type { StationScheduleEntry } from '@/services/apiService'
import type { BusLocation } from '@/types/bus'
import { bucharestClock, serviceDayStartMs } from '@/utils/timetablePositions'

// Logica pură a panoului de plecări dintr-o stație.

export interface Departure {
  key: string
  routeId: number
  routeNumber: string
  routeName: string
  direction: string
  /** momentul plecării din orar (ms) */
  arrivalTime: number
  color: string
}

export interface TimetableGroup {
  key: string
  routeNumber: string
  direction: string
  color: string
  /** ore „HH:MM”, unice, în ordinea din ziua de serviciu */
  times: string[]
}

const FALLBACK_COLOR = '#5f6672'

type DirectionLabel = (directionId: number) => string

/** „HH:MM[:SS]” în minute. GTFS permite ore ≥ 24 pentru cursele de după miezul nopții. */
export function departureMinutes(time: string): number | null {
  const [hours, minutes] = time.split(':')
  if (hours === undefined || minutes === undefined) return null
  const total = parseInt(hours, 10) * 60 + parseInt(minutes, 10)
  return Number.isNaN(total) ? null : total
}

/**
 * Plecările din următoarea oră, din orarul stației. Fiecare intrare spune ziua ei de serviciu
 * (și cursele de ieri de după miezul nopții, și primele de mâine). Fără calendar în feed, aceeași
 * linie și oră pot apărea de mai multe ori: le afișăm o dată.
 */
export function upcomingDepartures(
  schedule: readonly StationScheduleEntry[],
  now: Date,
  directionLabel: DirectionLabel,
  limit = 10
): Departure[] {
  const today = bucharestClock(now.getTime()).date
  const currentMinute = Math.floor(now.getTime() / 60_000) * 60_000
  const departures = new Map<string, Departure>()

  for (const entry of schedule) {
    const minutes = departureMinutes(entry.departureTime)
    if (minutes === null) continue
    const at = serviceDayStartMs(entry.serviceDate ?? today) + minutes * 60_000
    const diffSeconds = (at - currentMinute) / 1000
    if (diffSeconds < 0 || diffSeconds > 3600) continue

    const direction = entry.direction || directionLabel(entry.directionId)
    const key = `${entry.routeNumber}|${direction}|${at}`
    departures.set(key, {
      key,
      routeId: entry.routeId,
      routeNumber: entry.routeNumber,
      routeName: entry.routeName,
      direction,
      arrivalTime: at,
      color: entry.routeColor || FALLBACK_COLOR
    })
  }

  return [...departures.values()].sort((a, b) => a.arrivalTime - b.arrivalTime).slice(0, limit)
}

/** Cele mai frecvente destinații din orarul stației (pentru subtitlul „Spre …”). */
export function mainDestinations(schedule: readonly StationScheduleEntry[], max = 2): string[] {
  const counts = new Map<string, number>()
  for (const entry of schedule) {
    if (entry.direction) counts.set(entry.direction, (counts.get(entry.direction) ?? 0) + 1)
  }
  return [...counts.entries()].sort((a, b) => b[1] - a[1]).slice(0, max).map(([name]) => name)
}

/**
 * Destinația unei linii în această stație. Întoarce null dacă orarul nu o spune fără echivoc:
 * o singură destinație pentru linie, sau una singură pentru sensul autobuzului.
 */
export function headsignFor(
  schedule: readonly StationScheduleEntry[],
  routeId: number,
  directionId?: number
): string | null {
  const onRoute = schedule.filter(entry => entry.routeId === routeId && entry.direction)
  const unique = (entries: typeof onRoute) => {
    const names = new Set(entries.map(entry => entry.direction!))
    return names.size === 1 ? [...names][0]! : null
  }
  return unique(onRoute) ?? unique(onRoute.filter(entry => entry.directionId === directionId))
}

/** Autobuzele live a căror următoare stație e aceasta, cel mai apropiat întâi. */
export function liveArrivals(buses: readonly BusLocation[], stationId: number): BusLocation[] {
  return buses
    .filter(bus => bus.nextStationId === stationId)
    .sort((a, b) => (a.nextStationEta ?? Infinity) - (b.nextStationEta ?? Infinity))
}

/** Toate orele din orarul zilei `today`, grupate pe linie și destinație. */
export function fullTimetable(
  schedule: readonly StationScheduleEntry[],
  directionLabel: DirectionLabel,
  today = bucharestClock(Date.now()).date
): TimetableGroup[] {
  const groups = new Map<string, TimetableGroup & { minutes: Set<number> }>()

  for (const entry of schedule) {
    const minutes = departureMinutes(entry.departureTime)
    if (minutes === null || (entry.serviceDate && entry.serviceDate !== today)) continue
    const direction = entry.direction || directionLabel(entry.directionId)
    const key = `${entry.routeNumber}|${direction}`
    let group = groups.get(key)
    if (!group) {
      group = { key, routeNumber: entry.routeNumber, direction, color: entry.routeColor || FALLBACK_COLOR, times: [], minutes: new Set() }
      groups.set(key, group)
    }
    group.minutes.add(minutes)
  }

  const pad = (n: number) => String(n).padStart(2, '0')
  return [...groups.values()]
    .sort((a, b) => a.routeNumber.localeCompare(b.routeNumber, 'ro', { numeric: true }) || a.direction.localeCompare(b.direction, 'ro'))
    .map(({ minutes, ...group }) => ({
      ...group,
      times: [...new Set([...minutes].sort((a, b) => a - b).map(m => `${pad(Math.floor(m / 60) % 24)}:${pad(m % 60)}`))]
    }))
}
