import { describe, it, expect, beforeEach, afterEach, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import Sidebar from '@/components/Sidebar.vue'
import MultimodalDirections from '@/components/MultimodalDirections.vue'
import apiService from '@/services/apiService'
import { fetchWalkingRoute } from '@/services/valhallaService'

vi.mock('@/services/apiService', () => ({
  default: {
    getRoutes: vi.fn(),
    getRouteStations: vi.fn(),
    getStationSchedule: vi.fn(),
    calculateRouteAlternatives: vi.fn()
  }
}))
vi.mock('@/services/valhallaService', () => ({ fetchWalkingRoute: vi.fn() }))
vi.mock('@/stores/liveBuses', () => ({ useLiveBusesStore: () => ({ source: null, buses: [] }) }))

const stations = [
  { id: 1, name: 'Gara', latitude: 45.8, longitude: 24.16 },
  { id: 2, name: 'Cibin', latitude: 45.81, longitude: 24.14 }
]
const api = vi.mocked(apiService)

const openTab = async (wrapper: ReturnType<typeof mount>, id: string) => {
  await wrapper.find(`#panel-tab-${id}`).trigger('click')
}

const retryButton = (wrapper: ReturnType<typeof mount>) =>
  wrapper.find('.panel-state__retry')

const searchGaraToCibin = async (wrapper: ReturnType<typeof mount>) => {
  const [origin, destination] = wrapper.findAll('.endpoints input')
  await origin!.setValue('Gara')
  await destination!.setValue('Cibin')
  await wrapper.find('.btn-search-routes').trigger('click')
  await flushPromises()
}

describe('Sidebar when the API is unreachable', () => {
  beforeEach(() => {
    localStorage.clear()
    setActivePinia(createPinia())
    vi.resetAllMocks()
    api.getRoutes.mockResolvedValue([{ id: 7, routeNumber: '12', name: 'Gara - Cibin' }])
    vi.mocked(fetchWalkingRoute).mockResolvedValue({
      distanceM: 2100, durationS: 1500, geometry: [], steps: [], approximate: false
    })
  })

  it('offers a retry for the route list and recovers', async () => {
    api.getRoutes.mockRejectedValueOnce(new Error('Network Error'))
    const wrapper = mount(Sidebar)
    await openTab(wrapper, 'routes')
    await flushPromises()

    await retryButton(wrapper).trigger('click')
    await flushPromises()

    expect(wrapper.findAll('.route-item')).toHaveLength(1)
  })

  it('keeps showing an expired saved route list', async () => {
    localStorage.setItem('routesList.v2', JSON.stringify([{ id: 1, routeNumber: '1', name: 'Saved' }]))
    localStorage.setItem('routesList.v2.ts', '0')
    api.getRoutes.mockRejectedValue(new Error('Network Error'))
    const wrapper = mount(Sidebar)
    await openTab(wrapper, 'routes')
    await flushPromises()

    expect(wrapper.text()).toContain('Saved')
    expect(retryButton(wrapper).exists()).toBe(true)
  })

  it('reports a failed schedule instead of "no services"', async () => {
    api.getStationSchedule.mockRejectedValue(new Error('Network Error'))
    const wrapper = mount(Sidebar, { props: { allStations: stations } })
    await openTab(wrapper, 'schedule')
    await wrapper.find('.field--search input').setValue('Gara')
    await wrapper.find('.autocomplete-item').trigger('click')
    await flushPromises()

    expect(wrapper.find('.panel-state--error').exists()).toBe(true)
    expect(retryButton(wrapper).exists()).toBe(true)
  })

  it('reports a failed search instead of "no trips found"', async () => {
    api.calculateRouteAlternatives.mockRejectedValue(new Error('Network Error'))
    const wrapper = mount(Sidebar, { props: { allStations: stations } })
    await searchGaraToCibin(wrapper)

    expect(wrapper.find('.panel-state--error').exists()).toBe(true)
    await retryButton(wrapper).trigger('click')
    await flushPromises()
    expect(api.calculateRouteAlternatives).toHaveBeenCalledTimes(2)
  })

  it('still says "no trips" when the server answers without a route', async () => {
    api.calculateRouteAlternatives.mockRejectedValue({ response: { status: 404 } })
    const wrapper = mount(Sidebar, { props: { allStations: stations } })
    await searchGaraToCibin(wrapper)

    expect(wrapper.find('.panel-state--error').exists()).toBe(false)
    expect(wrapper.find('.panel-state--neutral').exists()).toBe(true)
  })

  it('asks for the stations again when they never loaded', async () => {
    const wrapper = mount(Sidebar, { props: { allStations: [], stationsStatus: 'error' } })
    await searchGaraToCibin(wrapper)

    expect(wrapper.emitted('retryStations')).toHaveLength(1)
    expect(api.calculateRouteAlternatives).not.toHaveBeenCalled()
  })
})

// O cursă din orar, peste două zile, ca testul să nu depindă de ora la care rulează
const day = new Date(Date.now() + 2 * 86_400_000).toISOString().slice(0, 10)
const scheduledRoute = (start: string, end: string) => ({
  totalDuration: 14,
  segments: [{
    type: 'bus', routeId: 7, routeNumber: '12', color: '#d2283e', duration: 14, stationCount: 4,
    startStation: stations[0], endStation: stations[1],
    startTime: `${day}T${start}`, endTime: `${day}T${end}`
  }]
})

const planFor = async (wrapper: ReturnType<typeof mount>) => {
  await wrapper.findAll('.segmented button')[1]!.trigger('click')
  await wrapper.find('input[type="date"]').setValue(day)
  await wrapper.find('input[type="time"]').setValue('10:00')
  await searchGaraToCibin(wrapper)
}

describe('Sidebar trip results', () => {
  beforeEach(() => {
    localStorage.clear()
    setActivePinia(createPinia())
    vi.resetAllMocks()
    api.getRoutes.mockResolvedValue([])
    api.calculateRouteAlternatives.mockResolvedValue([
      scheduledRoute('10:05:00', '10:19:00'),
      scheduledRoute('10:25:00', '10:39:00')
    ])
    vi.mocked(fetchWalkingRoute).mockResolvedValue({
      distanceM: 2100, durationS: 1500, geometry: [], steps: [], approximate: false
    })
  })

  it('shows the timetable departures and the walking option', async () => {
    const wrapper = mount(Sidebar, { props: { allStations: stations } })
    await planFor(wrapper)

    expect(api.calculateRouteAlternatives).toHaveBeenCalledWith(1, 2, { mode: 'departAt', dateTime: `${day}T10:00:00.007` })
    const cards = wrapper.findAll('.result-card')
    expect(cards.map(card => card.findAll('.time').map(time => time.text()))).toEqual([['10:05', '10:19'], ['10:25', '10:39']])
    expect(cards[0]!.find('.chip--estimate').exists()).toBe(false)
    expect(wrapper.find('.walk-card').text()).toContain('2.1 km')
  })

  it('gives the map panel the same times as the chosen card', async () => {
    const wrapper = mount(Sidebar, { props: { allStations: stations } })
    await planFor(wrapper)
    await wrapper.find('.result-main').trigger('click')

    // Exact ce trimite MapView pentru o variantă aleasă: fără ore, cu durată presupusă
    const panel = mount(MultimodalDirections, {
      props: {
        visible: true, startLocation: 'Gara', endLocation: 'Cibin',
        boardingStation: 'Gara', alightingStation: 'Cibin', busLine: '12', busColor: '#d2283e',
        busStationsList: ['Gara', 'Cibin'], firstWalkDistance: 0, firstWalkTime: 0,
        secondWalkDistance: 0, secondWalkTime: 0, busTime: 8, busStationsCount: 4
      }
    })

    expect(wrapper.emitted('planSelected')).toHaveLength(1)
    expect(panel.find('.trip-head__duration').text()).toBe('14 min')
    expect(panel.findAll('.stop-time').map(time => time.text()).filter(Boolean)).toEqual(['10:05', '10:19', '10:19'])
  })
})

describe('Sidebar left open across midnight', () => {
  const at = (iso: string) => vi.setSystemTime(new Date(`${iso}+02:00`))

  beforeEach(() => {
    localStorage.clear()
    setActivePinia(createPinia())
    vi.resetAllMocks()
    api.getRoutes.mockResolvedValue([])
    api.calculateRouteAlternatives.mockResolvedValue([])
    vi.mocked(fetchWalkingRoute).mockResolvedValue({
      distanceM: 2100, durationS: 1500, geometry: [], steps: [], approximate: false
    })
    vi.useFakeTimers({ toFake: ['Date', 'setInterval', 'clearInterval'] })
    at('2026-12-23T23:50:00')
  })
  afterEach(() => { vi.useRealTimers() })

  it('plans "leave now" for the new day, not for yesterday morning', async () => {
    const wrapper = mount(Sidebar, { props: { allStations: stations } })
    at('2026-12-24T00:05:00')
    await searchGaraToCibin(wrapper)

    expect(api.calculateRouteAlternatives).toHaveBeenCalledWith(
      1, 2, { mode: 'departAt', dateTime: '2026-12-24T00:05:00.007' })
    wrapper.unmount()
  })

  it('keeps a date the user picked, even the one that was already there', async () => {
    const wrapper = mount(Sidebar, { props: { allStations: stations } })
    await wrapper.find('input[type="date"]').setValue('2026-12-23')
    at('2026-12-24T00:05:00')
    await searchGaraToCibin(wrapper)

    expect(api.calculateRouteAlternatives).toHaveBeenCalledWith(
      1, 2, { mode: 'departAt', dateTime: '2026-12-23T00:05:00.007' })
    wrapper.unmount()
  })

  it('asks for the new day\'s timetable of the open departure board', async () => {
    api.getStationSchedule.mockResolvedValue([])
    const wrapper = mount(Sidebar, { props: { allStations: stations } })
    await openTab(wrapper, 'schedule')
    await wrapper.find('.field--search input').setValue('Gara')
    await wrapper.find('.autocomplete-item').trigger('click')
    await flushPromises()

    at('2026-12-24T00:00:30')
    vi.advanceTimersByTime(20_000)
    await flushPromises()

    expect(api.getStationSchedule).toHaveBeenCalledTimes(2)
    wrapper.unmount()
  })
})
