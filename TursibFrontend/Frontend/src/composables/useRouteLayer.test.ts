import { describe, expect, it, vi } from 'vitest'
import { flushPromises } from '@vue/test-utils'
import { effectScope, shallowRef } from 'vue'
import apiService, { type Station } from '@/services/apiService'
import { useRouteLayer } from './useRouteLayer'

vi.mock('@/services/apiService', () => ({ default: { getRouteShape: vi.fn() } }))

const stops = (lat: number): Station[] => [
  { id: lat * 10, name: 'A', latitude: lat, longitude: 24.1 },
  { id: lat * 10 + 1, name: 'B', latitude: lat + 0.001, longitude: 24.1 }
]

describe('useRouteLayer', () => {
  it('drops the previous line while the geometry of the new one is loading', async () => {
    const stations = shallowRef(stops(45))
    vi.mocked(apiService.getRouteShape).mockImplementationOnce(async () => ({
      points: [{ latitude: 45, longitude: 24.1 }, { latitude: 45.001, longitude: 24.1 }]
    }) as never)
    const scope = effectScope()
    const { path } = scope.run(() => useRouteLayer({
      map: shallowRef(null),
      stations: () => stations.value,
      routeId: () => 1,
      color: () => '#000',
      visible: () => true,
      padding: () => ({ topLeft: [0, 0], bottomRight: [0, 0] }),
      beforeFit: () => {}
    }))!
    await flushPromises()
    expect(path.value).toHaveLength(2)

    vi.mocked(apiService.getRouteShape).mockImplementationOnce(() => new Promise(() => {}))
    stations.value = stops(46)
    await flushPromises()

    expect(path.value).toEqual([])
    scope.stop()
  })
})
