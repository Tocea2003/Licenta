import { describe, expect, it } from 'vitest'
import {
  buildItinerary,
  countForm,
  formatClock,
  parseWallClock,
  pickResults,
  toRequestDateTime,
  wallClockFrom,
  type ApiSegment,
  type ItineraryInput,
  toWallClock
} from '@/utils/tripPlan'

const at = (time: string) => wallClockFrom('2026-12-23', time)!

const bus = (start: string, end: string, extra: Partial<ApiSegment> = {}): ApiSegment => ({
  type: 'bus',
  routeId: 1,
  routeNumber: '1',
  startStation: { name: 'Cibin' },
  endStation: { name: 'Gara' },
  stationCount: 5,
  duration: 16,
  startTime: `2026-12-23T${start}`,
  endTime: `2026-12-23T${end}`,
  ...extra
})

const input = (segments: ApiSegment[], extra: Partial<ItineraryInput> = {}): ItineraryInput => ({
  segments,
  limitAt: at('20:50'),
  mode: 'departAt',
  walkStartMinutes: 4,
  walkEndMinutes: 2,
  totalDuration: 16,
  originName: 'Acasă',
  destName: 'Birou',
  ...extra
})

describe('tripPlan', () => {
  it('reads the clock time and ignores any offset', () => {
    expect(formatClock(parseWallClock('2026-12-23T20:56:00+02:00')!)).toBe('20:56')
    expect(formatClock(parseWallClock('2026-12-23T20:56:00Z')!)).toBe('20:56')
    expect(parseWallClock('0001-01-01T00:00:00')).toBeNull()
  })

  it('asks for local time with the estimate marker', () => {
    expect(toRequestDateTime(at('20:05') + 42_000)).toBe('2026-12-23T20:05:00.007')
  })

  it('takes departure and arrival from the timetable, plus the walking', () => {
    const trip = buildItinerary(input([bus('20:56:00', '21:12:00')]))!

    expect(trip.estimated).toBe(false)
    expect([formatClock(trip.departureAt), formatClock(trip.arrivalAt)]).toEqual(['20:52', '21:14'])
    expect(trip.legs.map(leg => leg.type)).toEqual(['walk', 'bus', 'walk'])
    expect(trip.legs[1]!.minutes).toBe(16)
  })

  it('drops a bus you cannot walk to in time, or one that arrives too late', () => {
    expect(buildItinerary(input([bus('20:52:00', '21:12:00')]))).toBeNull()
    expect(buildItinerary(input([bus('20:56:00', '21:12:00')], { mode: 'arriveBy', limitAt: at('21:10') }))).toBeNull()
  })

  it('marks the server fallback as estimated and gives it no bus times', () => {
    const trip = buildItinerary(input([bus('20:54:00.007', '21:10:00.007')]))!

    expect(trip.estimated).toBe(true)
    expect([formatClock(trip.departureAt), formatClock(trip.arrivalAt)]).toEqual(['20:50', '21:12'])
    expect(trip.legs.every(leg => leg.start === undefined)).toBe(true)
  })

  it('replaces the server walk at the ends but keeps the one between buses', () => {
    const walk = (from: string, to: string): ApiSegment => ({ type: 'walk', duration: 3, startTime: from, endTime: to })
    const trip = buildItinerary(input([
      walk('2026-12-23T20:53:00', '2026-12-23T20:56:00'),
      bus('20:56:00', '21:00:00'),
      walk('2026-12-23T21:00:00', '2026-12-23T21:03:00'),
      bus('21:05:00', '21:12:00', { routeNumber: '5' })
    ]))!

    expect(trip.legs.map(leg => leg.type)).toEqual(['walk', 'bus', 'walk', 'bus', 'walk'])
  })

  it('keeps the two next departures of the stop pair with the least walking', () => {
    const trip = (departure: string, walk: number, boardingId = 1) => ({
      type: 'direct' as const,
      departureAt: at(departure),
      arrivalAt: at(departure) + 600_000,
      walkToStartMinutes: walk,
      boardingStation: { id: boardingId },
      alightingStation: { id: 9 }
    })
    const picked = pickResults([
      { key: 'D-1', trip: trip('21:30', 2) },
      { key: 'D-1', trip: trip('21:00', 2) },
      { key: 'D-1', trip: trip('21:00', 2) },
      { key: 'D-1', trip: trip('21:45', 2) },
      { key: 'D-1', trip: trip('20:55', 9, 2) }
    ])

    expect(picked.map(p => formatClock(p.departureAt))).toEqual(['21:00', '21:30'])
  })

  it('picks the Romanian plural form', () => {
    expect([1, 2, 19, 20, 101, 120].map(countForm)).toEqual(['One', 'Few', 'Few', 'Many', 'Few', 'Many'])
  })
})

describe('toWallClock', () => {
  it('reads the clock in Sibiu, whatever the device time zone', () => {
    expect(toWallClock(new Date('2026-12-23T22:30:05Z'))).toBe(Date.UTC(2026, 11, 24, 0, 30, 5))
    expect(toWallClock(new Date('2026-07-01T09:00:00Z'))).toBe(Date.UTC(2026, 6, 1, 12, 0, 0))
  })
})

describe('pickResults for arrive-by', () => {
  it('keeps the latest departures of an option, not the earliest', () => {
    const trip = (departureAt: number) => ({
      key: 'D-1',
      trip: { type: 'direct' as const, departureAt, arrivalAt: departureAt + 5, boardingStation: { id: 1 }, alightingStation: { id: 2 } }
    })
    const candidates = [trip(10), trip(20), trip(30)]

    expect(pickResults(candidates, { latest: true }).map(t => t.departureAt)).toEqual([20, 30])
    expect(pickResults(candidates).map(t => t.departureAt)).toEqual([10, 20])
  })
})
