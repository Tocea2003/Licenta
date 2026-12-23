import { describe, expect, it } from 'vitest'
import { nearestStations } from './mapStations'

const stop = (id: number, latitude: number) => ({ id, latitude, longitude: 24.1 })

describe('nearestStations', () => {
  it('orders by distance and keeps only the closest', () => {
    const found = nearestStations({ lat: 45.8, lon: 24.1 }, [stop(1, 45.9), stop(2, 45.8), stop(3, 45.85)], 2)
    expect(found.map(s => s.id)).toEqual([2, 3])
    expect(found[0]!.distance).toBeCloseTo(0, 5)
  })

  it('finds nothing without a location', () => {
    expect(nearestStations(null, [stop(1, 45.9)])).toEqual([])
  })
})
