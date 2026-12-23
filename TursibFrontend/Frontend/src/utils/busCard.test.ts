import { describe, expect, it } from 'vitest'
import { busCardModel, remainingEta, updatedText } from './busCard'
import type { BusLocation } from '@/types/bus'

const now = 1_800_000_000_000
const bus = (extra: Partial<BusLocation> = {}): BusLocation => ({
  id: 'route_1_bus_0', latitude: 45.79, longitude: 24.15, routeId: 1,
  timestamp: now / 1000 - 10, speed: 23.4, heading: 90,
  nextStationId: 2, nextStationName: 'A. Șaguna', nextStationEta: 190, ...extra,
})

describe('remainingEta', () => {
  it('subtracts the age of the position from the announced ETA', () => {
    expect(remainingEta(bus(), now)).toBe('3 min')
    expect(remainingEta(bus({ nextStationEta: 20 }), now)).toBe('<1 min')
  })

  it('gives nothing without a real, fresh ETA', () => {
    expect(remainingEta(bus({ nextStationEta: undefined }), now)).toBeNull()
    expect(remainingEta(bus({ nextStationName: undefined }), now)).toBeNull()
    expect(remainingEta(bus({ timestamp: now / 1000 - 60 }), now)).toBeNull()
    expect(remainingEta(bus({ nextStationEta: 5, timestamp: now / 1000 - 40 }), now)).toBeNull()
  })
})

describe('busCardModel', () => {
  const stops = [{ id: 1, name: 'Gară' }, { id: 2, name: 'A. Șaguna' }, { id: 3, name: 'Cibin' }]

  it('describes the direction and the stops that follow', () => {
    expect(busCardModel(bus({ occupancy: 80 }), now, stops)).toMatchObject({
      nextStop: 'A. Șaguna', eta: '3 min', destination: 'Cibin', later: ['Cibin'],
      occupancy: 'high', speedKmh: 23, delayed: false,
    })
    expect(busCardModel(bus(), now)).toMatchObject({ destination: null, later: [] })
  })
})

describe('updatedText', () => {
  const t = (key: string, _fallback?: string, params?: Record<string, string | number>) =>
    `${key}:${params?.n ?? params?.age}`

  it('counts seconds, then switches to the relative form', () => {
    expect(updatedText(now - 8400, now, 'ro', t)).toBe('liveUpdatedSec:8')
    expect(updatedText(now + 2000, now, 'ro', t)).toBe('liveUpdatedSec:0')
    expect(updatedText(now - 120_000, now, 'en', t)).toBe('mapUpdated:2 minutes ago')
  })
})
