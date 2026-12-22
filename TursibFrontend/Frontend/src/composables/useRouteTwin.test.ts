import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import { defineComponent, ref } from 'vue'
import { fakeHub } from '@/test-utils/fakeSignalR'

vi.mock('@microsoft/signalr', async () => (await import('@/test-utils/fakeSignalR')).signalRModule)

import { TWIN_RETRY_INITIAL_MS, TWIN_RETRY_MAX_MS, useRouteTwin } from '@/composables/useRouteTwin'

const twin = (routeId: number, vehicleId = 'bus-A') => ({ vehicleId, routeId, directionId: 0, lat: 45, lon: 24, distanceAlongM: 10, timestamp: 100 })
const episode = (routeId: number) => ({
  id: 'e1', routeId, directionId: 0, leaderVehicleId: 'A', followerVehicleId: 'B',
  startedAt: 100, minRatio: 0.1, minDistanceM: 20, maxSeverity: 'bunched', closed: false,
})

let wrapper: VueWrapper | null = null

async function setup(route: number | null = 1, on = true) {
  const routeId = ref<number | null>(route)
  const enabled = ref(on)
  const onVehicles = vi.fn()
  const onEpisode = vi.fn()
  const onWatching = vi.fn()
  let status!: ReturnType<typeof useRouteTwin>['status']
  wrapper = mount(
    defineComponent({
      setup() {
        status = useRouteTwin({ routeId, enabled, onVehicles, onEpisode, onWatching }).status
        return () => null
      },
    }),
  )
  await vi.advanceTimersByTimeAsync(0)
  await flushPromises()
  return { routeId, enabled, status, onVehicles, onEpisode, onWatching }
}

describe('useRouteTwin', () => {
  beforeEach(async () => {
    await import('@microsoft/signalr') // încarcă modulul fals înaintea ceasului fals
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'setInterval', 'clearInterval'] })
    fakeHub.reset()
  })
  afterEach(() => {
    wrapper?.unmount()
    wrapper = null
    vi.useRealTimers()
    vi.unstubAllEnvs()
  })

  it('connects and watches the selected route', async () => {
    const { status, onWatching } = await setup()
    expect(fakeHub.last.invoke.mock.calls).toEqual([['WatchRoute', 1]])
    expect(status.value).toBe('live')
    expect(onWatching).toHaveBeenCalledTimes(1)
  })

  it('does not contact the hub until enabled, nor with VITE_LIVE_SOURCE=firebase', async () => {
    const { enabled, status } = await setup(1, false)
    expect(fakeHub.connections).toHaveLength(0)
    vi.stubEnv('VITE_LIVE_SOURCE', 'firebase')
    enabled.value = true
    await flushPromises()
    expect(fakeHub.connections).toHaveLength(0)
    expect(status.value).toBe('off')
  })

  it('unwatches the old route and watches the new one on change', async () => {
    const { routeId, status, onWatching } = await setup()
    routeId.value = 2
    expect(status.value).toBe('connecting')
    await flushPromises()
    expect(fakeHub.last.invoke.mock.calls).toEqual([['WatchRoute', 1], ['UnwatchRoute', 1], ['WatchRoute', 2]])
    expect(status.value).toBe('live')
    expect(onWatching).toHaveBeenCalledTimes(2)
    expect(fakeHub.connections).toHaveLength(1)
  })

  it('ignores the answer of a superseded watch', async () => {
    const { routeId, status, onWatching } = await setup()
    const pending: Array<() => void> = []
    fakeHub.last.invoke.mockImplementation((method) =>
      method === 'WatchRoute' ? new Promise<void>((resolve) => pending.push(resolve)) : Promise.resolve(),
    )
    routeId.value = 2
    routeId.value = 3
    pending[0]!()
    await flushPromises()
    expect(status.value).toBe('connecting')
    pending[1]!()
    await flushPromises()
    expect(status.value).toBe('live')
    expect(onWatching).toHaveBeenCalledTimes(2) // ruta 1, apoi ruta 3
  })

  it('delivers messages of the current route and drops late ones of the previous route', async () => {
    const { routeId, onVehicles, onEpisode } = await setup()
    fakeHub.last.receive('twin', [twin(1)])
    fakeHub.last.receive('bunching', episode(1))
    expect(onVehicles).toHaveBeenCalledTimes(1)
    expect(onVehicles.mock.calls[0]![0][0]).toMatchObject({ vehicleId: 'bus-A', tripId: null })
    expect(onEpisode.mock.calls[0]![0]).toMatchObject({ id: 'e1', endedAt: null })

    routeId.value = 2
    fakeHub.last.receive('twin', [twin(1)])
    fakeHub.last.receive('bunching', episode(1))
    expect(onVehicles).toHaveBeenCalledTimes(1)
    expect(onEpisode).toHaveBeenCalledTimes(1)
  })

  it('watches again after a reconnect, on the route selected meanwhile', async () => {
    const { routeId, status, onWatching } = await setup()
    fakeHub.last.reconnecting()
    expect(status.value).toBe('reconnecting')
    routeId.value = 2
    await flushPromises()
    expect(fakeHub.last.invoke).toHaveBeenCalledTimes(1) // nimic trimis cât timp e deconectat
    fakeHub.last.reconnected()
    await flushPromises()
    expect(fakeHub.last.invoke.mock.calls.slice(1)).toEqual([['WatchRoute', 2]])
    expect(status.value).toBe('live')
    expect(onWatching).toHaveBeenCalledTimes(2)
  })

  it('stays on polling when WatchRoute fails', async () => {
    const { routeId, status, onWatching } = await setup()
    fakeHub.last.invoke.mockRejectedValue(new Error('boom'))
    routeId.value = 2
    await flushPromises()
    expect(status.value).toBe('off')
    expect(onWatching).toHaveBeenCalledTimes(1)
  })

  it('falls back silently on a missing hub and retries rarely, with backoff', async () => {
    const spies = [vi.spyOn(console, 'error'), vi.spyOn(console, 'warn'), vi.spyOn(console, 'log')]
    fakeHub.startResult = () => Promise.reject(new Error("Status code '404'"))
    const { status, onWatching } = await setup()
    expect(status.value).toBe('off')
    expect(onWatching).not.toHaveBeenCalled()

    await vi.advanceTimersByTimeAsync(TWIN_RETRY_INITIAL_MS - 1)
    expect(fakeHub.connections).toHaveLength(1)
    await vi.advanceTimersByTimeAsync(1)
    expect(fakeHub.connections).toHaveLength(2)
    await vi.advanceTimersByTimeAsync(TWIN_RETRY_INITIAL_MS * 2)
    expect(fakeHub.connections).toHaveLength(3)
    await vi.advanceTimersByTimeAsync(TWIN_RETRY_INITIAL_MS * 4)
    expect(fakeHub.connections).toHaveLength(4)
    await vi.advanceTimersByTimeAsync(TWIN_RETRY_MAX_MS)
    expect(fakeHub.connections).toHaveLength(5)
    for (const spy of spies) {
      expect(spy).not.toHaveBeenCalled()
      spy.mockRestore()
    }
  })

  it('opens a new connection after the hub closes for good', async () => {
    const { status } = await setup()
    const first = fakeHub.last
    first.close()
    expect(status.value).toBe('off')
    await vi.advanceTimersByTimeAsync(TWIN_RETRY_INITIAL_MS)
    await flushPromises()
    expect(fakeHub.connections).toHaveLength(2)
    expect(fakeHub.last.invoke.mock.calls).toEqual([['WatchRoute', 1]])
    expect(status.value).toBe('live')
  })

  it('unwatches, stops and stays quiet after unmount', async () => {
    const { onVehicles } = await setup()
    const connection = fakeHub.last
    wrapper!.unmount()
    await flushPromises()
    expect(connection.send.mock.calls).toEqual([['UnwatchRoute', 1]])
    expect(connection.stop).toHaveBeenCalledTimes(1)
    connection.close()
    connection.receive('twin', [twin(1)])
    await vi.advanceTimersByTimeAsync(TWIN_RETRY_MAX_MS * 2)
    expect(onVehicles).not.toHaveBeenCalled()
    expect(fakeHub.connections).toHaveLength(1)
  })

  it('cancels a pending retry on unmount', async () => {
    fakeHub.startResult = () => Promise.reject(new Error('404'))
    await setup()
    wrapper!.unmount()
    await vi.advanceTimersByTimeAsync(TWIN_RETRY_MAX_MS * 2)
    expect(fakeHub.connections).toHaveLength(1)
  })

  it('stops a connection that is still starting when unmounted', async () => {
    let started!: () => void
    fakeHub.startResult = () => new Promise<void>((resolve) => (started = resolve))
    await setup()
    const connection = fakeHub.last
    wrapper!.unmount()
    await flushPromises()
    expect(connection.stop).toHaveBeenCalledTimes(1)
    started()
    await flushPromises()
    expect(connection.invoke).not.toHaveBeenCalled()
  })
})
