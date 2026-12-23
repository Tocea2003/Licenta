import { beforeEach, describe, it, expect, vi } from 'vitest'
import { flushPromises, mount, RouterLinkStub } from '@vue/test-utils'
import NearbySheet from '@/components/map/NearbySheet.vue'

const api = vi.hoisted(() => ({
  getStationSchedule: vi.fn(),
  getStopPredictions: vi.fn(),
}))
vi.mock('@/services/apiService', () => ({ default: api }))

const live = vi.hoisted(() => ({
  store: { buses: [] as unknown[], source: 'firebase', latestPositionAt: null as number | null },
}))
vi.mock('@/stores/liveBuses', () => ({ useLiveBusesStore: () => live.store }))

const stations = [
  { id: 7, name: 'A. Șaguna', latitude: 45.801, longitude: 24.15 },
  { id: 8, name: 'Piața Unirii', latitude: 45.802, longitude: 24.15 },
]

const baseProps = {
  snap: 'half' as const,
  stations,
  stationsStatus: 'ready' as const,
  userLocation: { lat: 45.8, lon: 24.15 } as { lat: number; lon: number } | null,
  mapCenter: { lat: 45.8, lon: 24.15 },
  locating: false,
  locationProblem: null,
  filter: 'all' as const,
  favoriteState: 'ready' as const,
  favoriteRouteIds: null as ReadonlySet<number> | null,
  routeColors: { 1: '#d2283e' },
  routeNumbers: { 1: '1' },
  live: false,
}

const mountSheet = (props: Partial<typeof baseProps> = {}) =>
  mount(NearbySheet, {
    props: { ...baseProps, ...props },
    global: { stubs: { RouterLink: RouterLinkStub } },
  })

const schedule = [
  { routeId: 1, routeNumber: '1', routeName: 'Linia 1', directionId: 0, arrivalTime: '20:55:00', departureTime: '20:55:00' },
]

describe('NearbySheet', () => {
  beforeEach(() => {
    vi.useFakeTimers({ toFake: ['Date'] })
    vi.setSystemTime(new Date('2026-12-23T18:52:00Z'))
    api.getStationSchedule.mockReset().mockResolvedValue(schedule)
    api.getStopPredictions.mockReset().mockResolvedValue([])
    live.store.buses = []
    live.store.source = 'firebase'
  })

  it('lists nearby stops with walking time and the next timetable departure', async () => {
    const wrapper = mountSheet()
    await flushPromises()

    expect(wrapper.find('h2').text()).toBe('Lângă tine')
    expect(wrapper.text()).toContain('2 stații · 400 m')
    expect(wrapper.text()).toContain('110 m · 2 min pe jos')
    expect(wrapper.find('.nearby-chip').text()).toContain('3 min')
    expect(wrapper.find('.nearby-chip .nearby-dot').exists()).toBe(false)
    expect(wrapper.text()).toContain('Fără poziții live acum')
    expect(api.getStopPredictions).not.toHaveBeenCalled()
    wrapper.unmount()
  })

  it('marks a time with the amber dot only when it comes from a live bus', async () => {
    live.store.buses = [{
      id: 'route_1_bus_1', routeId: 1, latitude: 45.8, longitude: 24.15, speed: 20, heading: 0,
      timestamp: Date.now() / 1000, nextStationId: 7, nextStationEta: 120,
    }]
    const wrapper = mountSheet({ live: true })
    await flushPromises()

    const chips = wrapper.findAll('.nearby-chip')
    expect(chips[0]?.text()).toContain('2 min')
    expect(chips[0]?.find('.nearby-dot').exists()).toBe(true)
    expect(chips[1]?.find('.nearby-dot').exists()).toBe(false)
    wrapper.unmount()
  })

  it('asks the twin for predictions when positions come over SignalR', async () => {
    live.store.source = 'signalr'
    api.getStopPredictions.mockResolvedValue([{ routeId: 1, etaSec: 300 }])
    const wrapper = mountSheet({ live: true })
    await flushPromises()

    expect(wrapper.find('.nearby-chip').text()).toContain('5 min')
    expect(wrapper.find('.nearby-chip .nearby-dot').exists()).toBe(true)
    wrapper.unmount()
  })

  it('falls back to the map centre without location and offers to ask for it', async () => {
    const wrapper = mountSheet({ userLocation: null })
    await flushPromises()

    expect(wrapper.find('h2').text()).toBe('În centrul hărții')
    expect(wrapper.text()).toContain('110 m de centru')
    expect(wrapper.text()).not.toContain('pe jos')
    await wrapper.findAll('button').find(button => button.text() === 'Folosește locația mea')!.trigger('click')
    expect(wrapper.emitted('requestLocation')).toHaveLength(1)
    wrapper.unmount()
  })

  it('reports an unreachable API and retries', async () => {
    const wrapper = mountSheet({ stations: [], stationsStatus: 'error' as never })
    expect(wrapper.find('[role="alert"]').text()).toContain('Serverul nu răspunde')
    await wrapper.find('[role="alert"] button').trigger('click')
    expect(wrapper.emitted('retryStations')).toHaveLength(1)
    wrapper.unmount()
  })

  it('says when a timetable fails or has nothing left', async () => {
    api.getStationSchedule.mockImplementation((id: number) =>
      id === 7 ? Promise.reject(new Error('Network Error')) : Promise.resolve([]))
    const wrapper = mountSheet()
    await flushPromises()

    expect(wrapper.text()).toContain('Orarul nu a putut fi încărcat.')
    expect(wrapper.text()).toContain('Nicio plecare în următoarele 3 ore.')
    wrapper.unmount()
  })

  it('shows only favorite lines when that filter is on', async () => {
    const wrapper = mountSheet({ filter: 'favorites' as never, favoriteRouteIds: new Set([99]) })
    await flushPromises()

    expect(wrapper.findAll('.nearby-chip')).toHaveLength(0)
    expect(wrapper.text()).toContain('Nicio plecare a liniilor favorite în apropiere.')
    wrapper.unmount()
  })

  it('resizes from the handle button and the keyboard', async () => {
    const wrapper = mountSheet()
    const handle = wrapper.find('.bottom-sheet__handle')

    await handle.trigger('click')
    await handle.trigger('keydown', { key: 'ArrowDown' })
    expect(wrapper.emitted('update:snap')).toEqual([['full'], ['collapsed']])
    wrapper.unmount()
  })

  it('resizes by dragging, without also treating it as a press', async () => {
    const wrapper = mountSheet()
    const head = wrapper.find('.bottom-sheet__head')

    await head.trigger('pointerdown', { button: 0, clientY: 500 })
    await head.trigger('pointermove', { clientY: 100 })
    await head.trigger('pointerup', { clientY: 100 })
    await wrapper.find('.bottom-sheet__handle').trigger('click')

    expect(wrapper.emitted('update:snap')).toEqual([['full']])
    wrapper.unmount()
  })
})
