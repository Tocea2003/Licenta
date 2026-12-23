import { describe, expect, it } from 'vitest'
import {
  bucharestClock,
  pointAt,
  prepareNetwork,
  serviceDayStartMs,
  serviceSecAt,
  shiftDate,
  timetableVehicles,
  tripProgress,
  type NetworkDto,
} from './timetablePositions'

// o linie dreaptă spre nord: ~1112 m între 45.79 și 45.80
const dto = (serviceDate = '2026-12-23', start = 8 * 3600): NetworkDto => ({
  schemaVersion: 1,
  serviceDate,
  stops: [
    { id: 1, name: 'Prima', lat: 45.79, lon: 24.15 },
    { id: 2, name: 'Mijloc', lat: 45.795, lon: 24.15 },
    { id: 3, name: 'Capăt', lat: 45.8, lon: 24.15 },
  ],
  shapes: [{ id: 's', coords: [45.79, 24.15, 45.79, 24.15, 45.8, 24.15] }],
  patterns: [{ id: 'p', routeId: 5, directionId: 0, shapeId: 's', stopIds: [1, 2, 3], stopDistM: [0, 556, 1112] }],
  trips: [{
    id: 't1', routeId: 5, directionId: 0, patternId: 'p',
    arr: [start, start + 100, start + 260],
    dep: [start, start + 160, start + 260],
  }],
})

// 23 decembrie 2026, ora de iarnă (UTC+2)
const at = (iso: string) => Date.parse(`${iso}+02:00`)

describe('bucharestClock', () => {
  it('reads the local date and time in Europe/Bucharest, winter and summer', () => {
    expect(bucharestClock(Date.parse('2026-12-23T22:30:05Z'))).toEqual({ date: '2026-12-24', sec: 30 * 60 + 5 })
    expect(bucharestClock(Date.parse('2026-07-01T09:00:00Z'))).toEqual({ date: '2026-07-01', sec: 12 * 3600 })
  })

  it('counts past 86400 for the previous service day', () => {
    expect(serviceSecAt(at('2026-12-24T00:10:00'), '2026-12-23')).toBe(86400 + 600)
    expect(shiftDate('2027-01-01', -1)).toBe('2026-12-31')
  })
})

describe('serviceDayStartMs', () => {
  it('is local midnight, except on the days the clocks change (GTFS: noon minus 12 h)', () => {
    expect(serviceDayStartMs('2026-12-23')).toBe(Date.parse('2026-12-23T00:00:00+02:00'))
    expect(serviceDayStartMs('2027-03-28')).toBe(Date.parse('2027-03-27T23:00:00+02:00'))
    expect(serviceDayStartMs('2026-10-25')).toBe(Date.parse('2026-10-25T01:00:00+03:00'))
    // 05:00 din orar e 05:00 pe ceas și în ziua schimbării
    expect(serviceSecAt(Date.parse('2027-03-28T05:00:00+03:00'), '2027-03-28')).toBe(5 * 3600)
  })
})

describe('tripProgress', () => {
  const trip = prepareNetwork(dto()).trips[0]!
  const start = 8 * 3600

  it('is null before departure and after the last arrival', () => {
    expect(tripProgress(trip, start - 1)).toBeNull()
    expect(tripProgress(trip, start + 261)).toBeNull()
  })

  it('moves uniformly between stops and waits at a stop', () => {
    expect(tripProgress(trip, start + 50)).toEqual({ distM: 278, nextIndex: 1 })
    expect(tripProgress(trip, start + 130)).toEqual({ distM: 556, nextIndex: 1 })
    expect(tripProgress(trip, start + 210)).toEqual({ distM: 834, nextIndex: 2 })
    expect(tripProgress(trip, start + 260)).toEqual({ distM: 1112, nextIndex: 2 })
  })
})

describe('pointAt', () => {
  const shape = prepareNetwork(dto()).trips[0]!.shape

  it('interpolates on the shape and clamps to its ends', () => {
    expect(shape.points).toHaveLength(2)
    const middle = pointAt(shape, shape.cumulative[1]! / 2)
    expect(middle.latitude).toBeCloseTo(45.795, 5)
    expect(middle.heading).toBeCloseTo(0, 3)
    expect(pointAt(shape, -50).latitude).toBe(45.79)
    expect(pointAt(shape, 1e6).latitude).toBeCloseTo(45.8, 8)
  })
})

describe('timetableVehicles', () => {
  it('returns the running trips with destination and next stop', () => {
    const [vehicle] = timetableVehicles([prepareNetwork(dto())], at('2026-12-23T08:00:50'))
    expect(vehicle).toMatchObject({
      id: '2026-12-23:t1', routeId: 5, destination: 'Capăt', nextStopName: 'Mijloc', nextStopSec: 8 * 3600 + 100,
    })
    expect(vehicle!.latitude).toBeGreaterThan(45.79)
    expect(vehicle!.latitude).toBeLessThan(45.795)
  })

  it('keeps a trip of yesterday running after midnight', () => {
    const late = prepareNetwork(dto('2026-12-23', 86400 + 300))
    expect(timetableVehicles([late], at('2026-12-24T00:06:00'))).toHaveLength(1)
    expect(timetableVehicles([late], at('2026-12-23T00:06:00'))).toHaveLength(0)
  })

  it('filters by route', () => {
    expect(timetableVehicles([prepareNetwork(dto())], at('2026-12-23T08:00:50'), id => id !== 5)).toHaveLength(0)
  })
})

describe('prepareNetwork', () => {
  it('rejects an unknown schema and skips inconsistent trips', () => {
    expect(() => prepareNetwork({ ...dto(), schemaVersion: 2 })).toThrow()
    expect(() => prepareNetwork({} as NetworkDto)).toThrow()
    const broken = dto()
    broken.trips[0]!.arr = [1]
    expect(prepareNetwork(broken).trips).toHaveLength(0)
  })
})
