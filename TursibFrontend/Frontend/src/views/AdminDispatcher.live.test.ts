import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import { fakeHub } from '@/test-utils/fakeSignalR'

vi.mock('@microsoft/signalr', async () => (await import('@/test-utils/fakeSignalR')).signalRModule)
vi.mock('vue-router', () => ({ useRoute: () => ({ query: {} }) }))
vi.mock('@/services/dispatchService', () => ({
  dispatchService: { getRoutes: vi.fn(), getTrajectories: vi.fn(), getHeadways: vi.fn(), getBunchingEvents: vi.fn(), getControlAdvice: vi.fn(), getWhatIfLine: vi.fn() },
}))

import AdminDispatcher from '@/views/AdminDispatcher.vue'
import MareyChart from '@/components/dispatch/MareyChart.vue'
import BunchingEventsList from '@/components/dispatch/BunchingEventsList.vue'
import { dispatchService } from '@/services/dispatchService'
import type { RouteTrajectories } from '@/types/dispatch'

const trajectories = (routeId: number, running = true) => ({
  state: 'ok' as const,
  data: {
    routeId,
    directionId: 0,
    serviceDate: '2026-06-15',
    shapeLengthM: running ? 1000 : 0,
    stops: running ? [{ stopId: 1, name: 'A', distanceAlongM: 0 }, { stopId: 2, name: 'B', distanceAlongM: 1000 }] : [],
    scheduled: [],
    vehicles: running ? [{ vehicleId: `bus-${routeId}`, tripId: 't', points: [{ unixTime: 100, distanceAlongM: 10 }] }] : [],
  },
})
const episode = (extra: Record<string, unknown> = {}) => ({
  id: 'e1', routeId: 1, directionId: 0, leaderVehicleId: 'A', followerVehicleId: 'B',
  startedAt: 100, minRatio: 0.1, minDistanceM: 20, maxSeverity: 'bunched', closed: false, ...extra,
})

let w: VueWrapper | null = null
const polls = () => vi.mocked(dispatchService.getTrajectories).mock.calls.length
const mountView = async () => {
  w = mount(AdminDispatcher)
  await flushPromises()
  await flushPromises()
  return w
}

describe('AdminDispatcher live updates', () => {
  beforeEach(async () => {
    await import('@microsoft/signalr')
    vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'setInterval', 'clearInterval'] })
    vi.clearAllMocks()
    fakeHub.reset()
    vi.mocked(dispatchService.getRoutes).mockResolvedValue([
      { id: 1, routeNumber: '1', name: 'Unu' },
      { id: 2, routeNumber: '2', name: 'Doi' },
    ])
    vi.mocked(dispatchService.getTrajectories).mockImplementation(async (id) => trajectories(id))
    vi.mocked(dispatchService.getHeadways).mockResolvedValue({ state: 'missing' })
    vi.mocked(dispatchService.getBunchingEvents).mockResolvedValue({ state: 'ok', data: [] })
    vi.mocked(dispatchService.getWhatIfLine).mockResolvedValue({ state: 'missing' })
    vi.mocked(dispatchService.getControlAdvice).mockResolvedValue({ state: 'ok', data: { enabled: true, policy: 'threshold', advice: [] } })
  })
  afterEach(() => {
    w?.unmount()
    w = null
    vi.useRealTimers()
  })

  it('shows the live badge and polls every 15 s while the socket is live', async () => {
    const view = await mountView()
    expect(view.find('.header-status .live-badge').exists()).toBe(true)
    const before = polls()
    await vi.advanceTimersByTimeAsync(14_000)
    expect(polls()).toBe(before)
    await vi.advanceTimersByTimeAsync(1_000)
    expect(polls()).toBe(before + 1)
  })

  it('returns to 5 s polling while reconnecting and refetches at once when back', async () => {
    const view = await mountView()
    fakeHub.last.reconnecting()
    await flushPromises()
    expect(view.find('.header-status .live-badge').exists()).toBe(false)
    expect(view.find('.poll-badge').exists()).toBe(true)
    const before = polls()
    await vi.advanceTimersByTimeAsync(5_000)
    expect(polls()).toBe(before + 1)
    fakeHub.last.reconnected()
    await flushPromises()
    expect(polls()).toBe(before + 2)
    expect(view.find('.header-status .live-badge').exists()).toBe(true)
  })

  it('polls every 5 s when the hub is missing', async () => {
    fakeHub.startResult = () => Promise.reject(new Error('404'))
    const view = await mountView()
    expect(view.find('.poll-badge').text()).toContain('5')
    const before = polls()
    await vi.advanceTimersByTimeAsync(10_000)
    expect(polls()).toBe(before + 2)
  })

  it('never contacts the hub while the twin is off', async () => {
    vi.mocked(dispatchService.getTrajectories).mockImplementation(async (id) => trajectories(id, false))
    const view = await mountView()
    expect(view.find('.empty-state').exists()).toBe(true)
    await vi.advanceTimersByTimeAsync(20_000)
    expect(fakeHub.connections).toHaveLength(0)
  })

  it('applies bunching messages at once, without duplicates', async () => {
    const view = await mountView()
    const events = () => view.findComponent(BunchingEventsList).props('events')
    fakeHub.last.receive('bunching', episode())
    await flushPromises()
    expect(events()).toHaveLength(1)
    expect(view.find('.ev-item.open').exists()).toBe(true)
    fakeHub.last.receive('bunching', episode({ endedAt: 160, closed: true }))
    await flushPromises()
    expect(events()).toHaveLength(1)
    expect(view.find('.ev-item.open').exists()).toBe(false)
  })

  it('shows a holding advice when sent and updates it when applied', async () => {
    const view = await mountView()
    const advice = (extra: Record<string, unknown> = {}) => ({
      id: 'a1', routeId: 1, directionId: 0, vehicleId: 'bus-1', tripId: 't', stopId: 2, stopName: 'Gara', holdSec: 45,
      forwardHeadwaySec: 90, scheduledHeadwaySec: 300, policy: 'threshold', issuedAt: 100, expiresAt: 280,
      state: 'sent', stateAt: 100, ...extra,
    })
    fakeHub.last.receive('control', advice())
    await flushPromises()
    expect(view.findAll('.advice-item')).toHaveLength(1)
    expect(view.find('.advice-item').classes()).toContain('sent')
    expect(view.find('.advice-action').text()).toContain('45')

    fakeHub.last.receive('control', advice({ state: 'applied', stateAt: 130 }))
    fakeHub.last.receive('control', advice()) // un „trimis” întârziat nu o dă înapoi
    await flushPromises()
    expect(view.findAll('.advice-item')).toHaveLength(1)
    expect(view.find('.advice-item').classes()).toContain('applied')
  })

  it('moves vehicles between polls and forgets live data on a route change', async () => {
    const view = await mountView()
    const vehicles = () => (view.findComponent(MareyChart).props('data') as RouteTrajectories | null)?.vehicles ?? []
    const before = polls()
    fakeHub.last.receive('twin', [{ vehicleId: 'bus-1', tripId: 't', routeId: 1, directionId: 0, lat: 1, lon: 1, distanceAlongM: 90, timestamp: 102 }])
    await flushPromises()
    expect(vehicles()[0]?.points).toHaveLength(2)
    expect(polls()).toBe(before)

    await view.find('select').setValue('2')
    await flushPromises()
    fakeHub.last.receive('twin', [{ vehicleId: 'bus-1', tripId: 't', routeId: 1, directionId: 0, lat: 1, lon: 1, distanceAlongM: 95, timestamp: 104 }])
    await flushPromises()
    expect(vehicles().map((v) => v.vehicleId)).toEqual(['bus-2'])
    expect(fakeHub.last.invoke.mock.calls).toEqual([['WatchRoute', 1], ['UnwatchRoute', 1], ['WatchRoute', 2]])
  })

  it('does not show the answer of the previous route after a route change', async () => {
    const view = await mountView()
    let answer!: () => void
    vi.mocked(dispatchService.getTrajectories).mockImplementationOnce(
      (id) => new Promise((resolve) => (answer = () => resolve(trajectories(id)))),
    )
    await vi.advanceTimersByTimeAsync(15_000) // o citire a rutei 1 rămâne în curs
    vi.mocked(dispatchService.getTrajectories).mockImplementation(() => new Promise(() => {}))
    await view.find('select').setValue('2')
    answer()
    await flushPromises()
    expect(view.findComponent(MareyChart).exists()).toBe(false)
  })
})
