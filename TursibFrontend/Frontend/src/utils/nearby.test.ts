import { describe, it, expect } from 'vitest'
import type { StationScheduleEntry } from '@/services/apiService'
import type { BusLocation } from '@/types/bus'
import {
  departureLabel,
  formatDistance,
  liveDepartures,
  mergeDepartures,
  nearbyStops,
  scheduledDepartures,
  sibiuMinutes,
  walkMinutes,
} from '@/utils/nearby'

const meta = { routeColors: { 1: '#d2283e' }, routeNumbers: { 1: '1', 2: '2' } }

const entry = (routeId: number, departureTime: string): StationScheduleEntry => ({
  routeId,
  routeNumber: String(routeId),
  routeName: `Linia ${routeId}`,
  directionId: 0,
  arrivalTime: departureTime,
  departureTime,
})

// ~111 m pe o miime de grad de latitudine
const station = (id: number, north: number) => ({ id, latitude: 45.8 + north / 1000, longitude: 24.15 })

describe('nearbyStops', () => {
  const stations = [station(5, 30), station(2, 2), station(1, 1), station(3, 3), station(4, 20)]
  const here = { lat: 45.8, lon: 24.15 }

  it('keeps the stops within the radius, nearest first', () => {
    expect(nearbyStops(stations, here).map(stop => stop.station.id)).toEqual([1, 2, 3])
  })

  it('completes up to the minimum when the radius has too few', () => {
    expect(nearbyStops(stations, here, { radiusM: 120 }).map(stop => stop.station.id)).toEqual([1, 2, 3])
  })

  it('never returns more than the maximum', () => {
    expect(nearbyStops(stations, here, { radiusM: 10_000, max: 4 })).toHaveLength(4)
  })
})

describe('distance text', () => {
  it('rounds walking minutes up', () => {
    expect([walkMinutes(10), walkMinutes(120), walkMinutes(260)]).toEqual([1, 2, 4])
  })

  it('switches to kilometres', () => {
    expect(formatDistance(123, 'ro-RO')).toBe('120 m')
    expect(formatDistance(1420, 'ro-RO')).toBe('1,4 km')
  })
})

describe('sibiuMinutes', () => {
  it('reads the clock in Sibiu, not on the device', () => {
    expect(sibiuMinutes(Date.parse('2026-12-23T18:52:40Z'))).toBe(20 * 60 + 52)
    expect(sibiuMinutes(Date.parse('2026-07-23T21:05:00Z'))).toBe(5)
  })
})

describe('scheduledDepartures', () => {
  const at = (hours: number, minutes: number) => hours * 60 + minutes

  it('takes the next departure of each line', () => {
    const departures = scheduledDepartures(
      [entry(1, '20:40:00'), entry(1, '20:55:00'), entry(1, '21:10:00'), entry(2, '21:05:00')],
      at(20, 52),
      meta,
    )
    expect(departures.map(d => [d.routeId, d.inMinutes, d.clock, d.live])).toEqual([
      [1, 3, '20:55', false],
      [2, 13, '21:05', false],
    ])
  })

  it('handles trips past midnight, from yesterday and for tomorrow', () => {
    expect(scheduledDepartures([entry(1, '24:20:00')], at(0, 10), meta)[0]?.inMinutes).toBe(10)
    expect(scheduledDepartures([entry(1, '00:15:00')], at(23, 55), meta)[0]?.inMinutes).toBe(20)
  })

  it('ignores departures beyond the window', () => {
    expect(scheduledDepartures([entry(1, '12:00:00')], at(20, 0), meta)).toEqual([])
  })
})

describe('liveDepartures', () => {
  const now = 1_800_000_000_000
  const bus = (extra: Partial<BusLocation>): BusLocation => ({
    id: 'route_1_bus_1',
    latitude: 45.8,
    longitude: 24.15,
    routeId: 1,
    timestamp: now / 1000 - 10,
    speed: 20,
    heading: 0,
    nextStationId: 7,
    nextStationEta: 200,
    ...extra,
  })

  it('counts down the ETA the vehicle reported for this stop', () => {
    expect(liveDepartures(7, [bus({})], [], meta, now)).toEqual([
      { routeId: 1, routeNumber: '1', color: '#d2283e', inMinutes: 3, live: true },
    ])
  })

  it('ignores other stops, old positions and buses without an ETA', () => {
    const buses = [
      bus({ nextStationId: 8 }),
      bus({ timestamp: now / 1000 - 90 }),
      bus({ nextStationEta: undefined }),
    ]
    expect(liveDepartures(7, buses, [], meta, now)).toEqual([])
  })

  it('prefers the twin prediction over the vehicle ETA', () => {
    const [departure] = liveDepartures(7, [bus({})], [{ routeId: 1, etaSec: 600 }, { routeId: 1, etaSec: 420 }], meta, now)
    expect(departure?.inMinutes).toBe(7)
  })
})

describe('mergeDepartures', () => {
  const departure = (routeId: number, inMinutes: number, live = false) => ({
    routeId,
    routeNumber: String(routeId),
    color: '#000000',
    inMinutes,
    clock: '21:05',
    live,
  })

  it('lets live data replace the timetable for the same line', () => {
    const merged = mergeDepartures([departure(1, 2), departure(2, 5)], [departure(1, 9, true)])
    expect(merged.map(d => [d.routeId, d.inMinutes, d.live])).toEqual([[2, 5, false], [1, 9, true]])
  })

  it('shows minutes when close and the time of day when later', () => {
    expect(departureLabel(departure(1, 0))).toBe('<1 min')
    expect(departureLabel(departure(1, 8))).toBe('8 min')
    expect(departureLabel(departure(1, 45))).toBe('21:05')
  })
})
