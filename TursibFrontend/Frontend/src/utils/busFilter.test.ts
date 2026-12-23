import { describe, it, expect } from 'vitest'
import type { BusLocation } from '@/types/bus'
import { filterBuses } from '@/utils/busFilter'

const bus = (routeId: number, north = 0): BusLocation => ({
  id: `route_${routeId}_bus_1`,
  routeId,
  latitude: 45.8 + north / 1000,
  longitude: 24.15,
  timestamp: 0,
  speed: 0,
  heading: 0,
})
const buses = [bus(1), bus(2, 5), bus(3, 50)]
const context = { favoriteRouteIds: new Set([2]), center: { lat: 45.8, lon: 24.15 }, selectedRouteId: null }
const ids = (list: BusLocation[]) => list.map(item => item.routeId)

describe('filterBuses', () => {
  it('shows everything by default', () => {
    expect(ids(filterBuses(buses, 'all', context))).toEqual([1, 2, 3])
  })

  it('keeps favorite lines, and nothing when there are none', () => {
    expect(ids(filterBuses(buses, 'favorites', context))).toEqual([2])
    expect(filterBuses(buses, 'favorites', { ...context, favoriteRouteIds: new Set() })).toEqual([])
  })

  it('does not hide anything while favorite lines are unknown', () => {
    expect(filterBuses(buses, 'favorites', { ...context, favoriteRouteIds: null })).toHaveLength(3)
  })

  it('keeps buses within a kilometre', () => {
    expect(ids(filterBuses(buses, 'nearby', context))).toEqual([1, 2])
  })

  it('always keeps the line chosen in the planner', () => {
    expect(ids(filterBuses(buses, 'nearby', { ...context, selectedRouteId: 3 }))).toEqual([1, 2, 3])
  })
})
