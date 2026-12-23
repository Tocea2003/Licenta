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
})
