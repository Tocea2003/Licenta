// Autobuzele, stațiile, pinii și panourile hărții, cu o hartă Leaflet reală și date simulate.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, RouterLinkStub, type VueWrapper } from '@vue/test-utils'
import { createRouter, createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import L from 'leaflet'
import MapView from '@/components/MapView.vue'
import type { BusLocation } from '@/types/bus'
import { drawnMarkers, fakeMaps } from '@/test/mapHarness'

const api = vi.hoisted(() => ({
  getRoutes: vi.fn(),
  getRouteStations: vi.fn(),
  getRouteShape: vi.fn(),
  calculateRouteAlternatives: vi.fn(),
  getStationSchedule: vi.fn(async () => []),
  getStationRoutes: vi.fn(async () => []),
  getStopPredictions: vi.fn(async () => []),
}))
const store = vi.hoisted(() => ({ current: null as unknown as { buses: unknown[] } }))

vi.mock('@vue-leaflet/vue-leaflet', async () => (await import('@/test/mapHarness')).vueLeafletFakes)
vi.mock('@/services/apiService', () => ({ default: api }))
vi.mock('@/services/osrmService', () => ({ fetchOsrmRoute: vi.fn(async () => null) }))
vi.mock('@/services/geocodingService', () => ({ reverseGeocode: vi.fn(async () => 'Piața Mare 1') }))
vi.mock('@/stores/liveBuses', async () => {
  const { reactive } = await import('vue')
  store.current = reactive({
    buses: [], source: null, connected: true, latestPositionAt: null,
    subscribe: vi.fn(), unsubscribe: vi.fn(),
  })
  return { useLiveBusesStore: () => store.current }
})

const stations = [
  { id: 1, name: 'Gara', latitude: 45.8, longitude: 24.16 },
  { id: 2, name: 'Teatru', latitude: 45.79, longitude: 24.15 },
  { id: 3, name: 'Dumbrava', latitude: 45.77, longitude: 24.13 },
]

const bus = (id: string, routeId: number, extra: Partial<BusLocation> = {}): BusLocation => ({
  id, routeId, routeNumber: String(routeId), latitude: 45.795, longitude: 24.152,
  timestamp: Math.floor(Date.now() / 1000), speed: 20, heading: 90, ...extra,
})

let wrapper: VueWrapper
let map: L.Map
let router: ReturnType<typeof createRouter>

const mountMap = async (props: Record<string, unknown> = {}) => {
  router = createRouter({
    history: createMemoryHistory(),
    routes: ['/', '/login', '/favorites'].map(path => ({ path, component: { template: '<div />' } })),
  })
  await router.push('/')
  wrapper = mount(MapView, {
    attachTo: document.body,
    props: { allStations: stations, stationsStatus: 'ready' as const, ...props },
    global: {
      plugins: [router, createPinia()],
      stubs: {
        RouterLink: RouterLinkStub,
        EnhancedSearch: true,
        AlternativeRoutesPanel: true,
        TripHistory: true,
        NearbyStationsPanel: true,
        WalkingDirections: true,
      },
    },
  })
  await vi.advanceTimersByTimeAsync(60)
  await flushPromises()
  map = fakeMaps[fakeMaps.length - 1]!
  return wrapper
}

const setBuses = async (buses: BusLocation[]) => {
  store.current.buses = buses
  await flushPromises()
}
const busPins = () => [...wrapper.element.querySelectorAll<HTMLElement>('.bus-marker-animated')]
const busStates = () => busPins().map(el =>
  `${el.textContent?.trim()}:${[...el.classList].filter(c => c.startsWith('bus-marker--')).join('+')}`)
const panel = (name: string) => wrapper.findComponent({ name })
const emitFrom = async (name: string, event: string, ...args: unknown[]) => {
  panel(name).vm.$emit(event, ...args)
  await flushPromises()
}
const clickMap = async () => {
  map.fire('click', { latlng: L.latLng(45.79, 24.15) })
  await flushPromises()
}
const click = async (selector: string) => {
  await wrapper.find(selector).trigger('click')
  await flushPromises()
}
const button = (text: string) => wrapper.findAll('button').find(b => b.text() === text)!

beforeEach(() => {
  vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'setInterval', 'clearInterval'] })
  vi.clearAllMocks()
  vi.spyOn(console, 'log').mockImplementation(() => {})
  localStorage.clear()
  store.current && (store.current.buses = [])
  api.getRoutes.mockResolvedValue([
    { id: 1, routeNumber: '1', name: 'Linia 1', color: '#aa0000' },
    { id: 2, routeNumber: '2', name: 'Linia 2', color: '#00aa00' },
  ])
  api.getRouteStations.mockResolvedValue(stations)
  api.getRouteShape.mockResolvedValue({ points: [] })
})

afterEach(() => {
  wrapper.unmount()
  vi.useRealTimers()
  vi.restoreAllMocks()
})

describe('MapView: autobuzele live', () => {
  it('keeps one marker per bus, in the line colour, and marks old positions as delayed', async () => {
    await mountMap()
    await setBuses([bus('a', 1), bus('b', 2, { timestamp: Math.floor(Date.now() / 1000) - 600 })])

    expect(busStates()).toEqual(['1:bus-marker--normal', '2:bus-marker--normal+bus-marker--delayed'])
    expect(busPins()[0]!.querySelector('.bus-pin')!.getAttribute('style')).toContain('#aa0000')

    await setBuses([bus('b', 2)])
    expect(busStates()).toEqual(['2:bus-marker--normal'])
  })

  it('highlights the chosen line and dims the others', async () => {
    await mountMap()
    await setBuses([bus('a', 1), bus('b', 2)])
    await wrapper.setProps({ selectedRouteId: 2 })

    expect(busStates()).toEqual(['1:bus-marker--dimmed', '2:bus-marker--highlighted'])
  })

  it('opens the card of a clicked bus; the next map click closes it, the one after drops a pin', async () => {
    await mountMap()
    await setBuses([bus('a', 1, { nextStationName: 'Teatru', nextStationEta: 120 })])

    busPins()[0]!.click()
    await flushPromises()
    expect(wrapper.find('.bus-card').exists()).toBe(true)
    expect(busStates()).toEqual(['1:bus-marker--selected'])
    expect(api.getRouteStations).toHaveBeenCalledWith(1)
    expect(wrapper.element.querySelector('.bus-tip')?.textContent).toContain('Teatru')

    await clickMap()
    expect(wrapper.find('.bus-card').exists()).toBe(false)
    expect(wrapper.find('.pin-popup').exists()).toBe(false)

    await clickMap()
    expect(wrapper.find('.pin-popup-address').text()).toBe('Piața Mare 1')
  })

  it('hides the buses behind the route alternatives and brings them back', async () => {
    await mountMap()
    await setBuses([bus('a', 1)])
    api.calculateRouteAlternatives.mockResolvedValue([])
    api.getRouteStations.mockResolvedValue([])
    await emitFrom('EnhancedSearch', 'routeSearchRequested',
      { lat: 45.8, lon: 24.16, name: 'A' }, { lat: 45.75, lon: 24.11, name: 'B' })

    expect(panel('AlternativeRoutesPanel').exists()).toBe(true)
    expect(busPins()).toEqual([])

    await emitFrom('AlternativeRoutesPanel', 'close')
    expect(busStates()).toEqual(['1:bus-marker--normal'])
  })
})

describe('MapView: pini, stații și panouri', () => {
  it('hands the pinned place to the planner as destination or origin', async () => {
    await mountMap()
    await clickMap()
    await button('Navighează aici').trigger('click')
    expect(wrapper.emitted('pinSetDestination')).toEqual([[{ lat: 45.79, lon: 24.15, name: 'Piața Mare 1' }]])
    expect(wrapper.find('.pin-popup').exists()).toBe(false)

    await clickMap()
    await button('Plecare de aici').trigger('click')
    expect(wrapper.emitted('pinSetOrigin')).toHaveLength(1)
  })

  it('asks for sign-in before saving a pinned favourite', async () => {
    await mountMap()
    await clickMap()
    await button('Adaugă la favorite').trigger('click')
    await flushPromises()

    expect(wrapper.find('.toast-notification.toast--error').exists()).toBe(true)
    expect(wrapper.find('.pin-popup').exists()).toBe(true)
    await vi.advanceTimersByTimeAsync(3000)
  })

  it('shows the stops of the chosen line, with larger ends, and the arrivals of an open one', async () => {
    await mountMap({ stations, selectedRouteId: 1 })
    await setBuses([bus('a', 1, { latitude: 45.793, longitude: 24.153, heading: 215 })])

    const stops = wrapper.findAll('.route-stop')
    expect(stops.map(s => s.classes().includes('route-stop--terminus'))).toEqual([true, false, true])
    expect(stops[0]!.attributes('style')).toContain('--line: #aa0000')
    expect(drawnMarkers(wrapper.element)).toHaveLength(3)
    expect(wrapper.findAll('.stop-popup li')).toHaveLength(0)

    wrapper.findAll('.fake-marker')[1]!.element.dispatchEvent(new Event('fakepopupopen'))
    await flushPromises()
    expect(wrapper.findAll('.stop-popup li')).toHaveLength(1)
  })

  it('shows the user on the map with the nearest stops after locating', async () => {
    await mountMap()
    await emitFrom('MapControls', 'locationFound', 45.771, 24.131)

    expect(wrapper.find('.user-dot').exists()).toBe(true)
    const nearby = panel('NearbyStationsPanel')
    expect(nearby.props('visible')).toBe(true)
    expect((nearby.props('stations') as { id: number }[]).map(s => s.id)).toEqual([3, 2, 1])
    expect(map.getCenter().lat).toBeCloseTo(45.771, 3)

    await emitFrom('NearbyStationsPanel', 'close')
    expect(panel('NearbyStationsPanel').props('stations')).toEqual([])
  })

  it('reports that alerts cannot be enabled without browser notifications', async () => {
    await mountMap()
    await emitFrom('NearbyStationsPanel', 'toggleNotification', { stationId: 1 })

    expect(wrapper.find('.notification-feedback.error').exists()).toBe(true)
    await vi.advanceTimersByTimeAsync(4300)
    expect(wrapper.find('.notification-feedback').exists()).toBe(false)
  })

  it('opens the trip history and the sign-in page from the menu', async () => {
    await mountMap()
    await emitFrom('MapControls', 'menu', 'history')
    expect(panel('TripHistory').props('visible')).toBe(true)

    await emitFrom('MapControls', 'menu', 'login')
    expect(router.currentRoute.value.path).toBe('/login')
  })

  it('exposes camera and search-result methods to HomeView', async () => {
    await mountMap()
    const vm = wrapper.vm.$.exposed as {
      centerMap: (lat: number, lon: number, zoom?: number) => void
      showAddressLocation: (l: { lat: number; lon: number; name: string }) => void
      setSidebarOpen: (open: boolean) => void
      setTripMode: (enabled: boolean) => void
      invalidateSize: () => void
    }
    expect(Object.keys(vm).sort()).toEqual(
      ['centerMap', 'invalidateSize', 'setSidebarOpen', 'setTripMode', 'showAddressLocation'])
    vm.centerMap(45.78, 24.14, 15)
    expect([map.getCenter().lat, map.getZoom()]).toEqual([45.78, 15])

    vm.showAddressLocation({ lat: 45.76, lon: 24.12, name: 'Parc' })
    await flushPromises()
    expect(wrapper.find('.pin-popup-address').text()).toBe('Parc')
    expect(map.getZoom()).toBe(17)

    vm.setSidebarOpen(false)
    vm.setTripMode(true)
    await flushPromises()
    expect(panel('EnhancedSearch').exists()).toBe(false)
    expect(wrapper.find('.sidebar-toggle-btn').attributes('aria-expanded')).toBe('false')
    await click('.sidebar-toggle-btn')
    expect(wrapper.emitted('sidebarToggle')).toEqual([[true]])
    expect(panel('EnhancedSearch').props('tripMode')).toBe(true)
    expect(() => vm.invalidateSize()).not.toThrow()
  })

  it('shows a picked address and station from the search', async () => {
    await mountMap()
    await emitFrom('EnhancedSearch', 'addressSelected', { lat: 45.76, lon: 24.12, name: 'Parc' })
    expect(wrapper.find('.drop-pin').exists()).toBe(true)
    expect(map.getZoom()).toBe(15)

    await emitFrom('EnhancedSearch', 'stationSelected', stations[0])
    expect([map.getCenter().lat, map.getZoom()]).toEqual([45.8, 16])
  })
})
