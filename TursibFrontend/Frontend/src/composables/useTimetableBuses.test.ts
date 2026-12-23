import { afterEach, describe, expect, it, vi } from 'vitest'
import { effectScope, shallowRef } from 'vue'
import { useTimetableBuses } from './useTimetableBuses'

const options = () => ({
  map: shallowRef(null),
  color: () => '#000',
  line: (id: number) => String(id),
  filter: <T>(vehicles: T[]) => vehicles,
  selectedRouteId: () => null,
  hidden: () => false,
  t: (key: string) => key,
})

const network = { schemaVersion: 1, serviceDate: '2026-12-23', stops: [], shapes: [], patterns: [], trips: [] }

describe('useTimetableBuses', () => {
  afterEach(() => {
    vi.unstubAllGlobals()
    vi.useRealTimers()
  })

  it('fetches nothing until the layer is turned on, and can be turned off again', async () => {
    const fetch = vi.fn(async () => new Response(JSON.stringify(network)))
    vi.stubGlobal('fetch', fetch)
    const scope = effectScope()
    const layer = scope.run(() => useTimetableBuses(options()))!
    expect(fetch).not.toHaveBeenCalled()

    await layer.enable()
    expect(layer.state.value).toBe('on')
    expect(String((fetch.mock.calls[0] as unknown[])[0])).toContain('/twin/network?date=')

    layer.disable()
    expect(layer.state.value).toBe('off')
    scope.stop()
  })

  it('shows a short message on a 404 and then stops offering the layer', async () => {
    vi.useFakeTimers()
    vi.stubGlobal('fetch', vi.fn(async () => new Response('', { status: 404 })))
    const scope = effectScope()
    const layer = scope.run(() => useTimetableBuses(options()))!

    await layer.enable()
    expect(layer.state.value).toBe('failed')
    vi.advanceTimersByTime(8000)
    expect(layer.state.value).toBe('gone')
    scope.stop()
  })

  it('does not ask again every second when the next day cannot be loaded', async () => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-12-23T21:59:58Z')) // 23:59:58 în București
    const fetch = vi.fn(async () => new Response(JSON.stringify(network)))
    vi.stubGlobal('fetch', fetch)
    const map = { on: vi.fn(), off: vi.fn(), getBounds: () => ({ pad: () => ({ contains: () => false }) }), removeLayer: vi.fn(), addLayer: vi.fn() }
    const scope = effectScope()
    const layer = scope.run(() => useTimetableBuses({ ...options(), map: shallowRef(map as never), hidden: () => true }))!
    await layer.enable()
    fetch.mockClear()
    fetch.mockImplementation(async () => new Response('', { status: 500 }))

    await vi.advanceTimersByTimeAsync(30_000)

    expect(fetch.mock.calls.length).toBeLessThanOrEqual(2)
    scope.stop()
  })

  it('does not claim the layer is on when today failed to load but yesterday did not', async () => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-12-22T23:00:00Z')) // 01:00 în București
    vi.stubGlobal('fetch', vi.fn(async (url: string) => url.endsWith('2026-12-23')
      ? new Response('', { status: 500 })
      : new Response(JSON.stringify({ ...network, serviceDate: '2026-12-22' }))))
    const scope = effectScope()
    const layer = scope.run(() => useTimetableBuses(options()))!

    await layer.enable()

    expect(layer.state.value).toBe('failed')
    scope.stop()
  })
})
