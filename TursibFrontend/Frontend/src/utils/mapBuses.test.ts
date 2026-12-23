import { describe, expect, it } from 'vitest'
import type { BusLocation } from '@/types/bus'
import { busesForMap, type MapBusOptions } from './mapBuses'

const bus = (id: string, routeId: number, latitude = 45.8): BusLocation =>
  ({ id, routeId, latitude, longitude: 24.1, timestamp: 0, speed: 0, heading: 0 })

const buses = [bus('a', 1), bus('b', 2), bus('far', 3, 47)]
const options = (extra: Partial<MapBusOptions> = {}): MapBusOptions => ({
  phone: false,
  userLocation: { lat: 45.8, lon: 24.1 },
  selectedRouteId: null,
  showAll: false,
  filter: 'all',
  context: () => ({ favoriteRouteIds: new Set([2]), center: null, selectedRouteId: null }),
  chosen: null,
  ...extra,
})
const ids = (extra: Partial<MapBusOptions> = {}) => busesForMap(buses, options(extra)).map(b => b.id)

describe('busesForMap', () => {
  it('keeps the buses around the user on a wide screen and ignores the phone filter', () => {
    expect(ids({ filter: 'favorites' })).toEqual(['a', 'b'])
  })

  it('shows every bus on a phone and applies the line filter', () => {
    expect(ids({ phone: true })).toEqual(['a', 'b', 'far'])
    expect(ids({ phone: true, filter: 'favorites' })).toEqual(['b'])
  })

  it('keeps the chosen bus even when the filters would hide it, once', () => {
    expect(ids({ phone: true, filter: 'favorites', chosen: buses[0]! })).toEqual(['b', 'a'])
    expect(ids({ chosen: buses[0]! })).toEqual(['a', 'b'])
  })
})
