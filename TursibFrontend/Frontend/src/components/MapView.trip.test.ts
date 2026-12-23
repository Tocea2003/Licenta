// Ce desenează MapView pentru o călătorie, cu harta și serviciile externe simulate.
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, RouterLinkStub, type VueWrapper } from '@vue/test-utils'
import { createRouter, createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import L from 'leaflet'
import MapView from '@/components/MapView.vue'
import { drawnLines, drawnMarkers } from '@/test/mapHarness'

const api = vi.hoisted(() => ({
  getRoutes: vi.fn(),
  getRouteStations: vi.fn(),
  getRouteSegment: vi.fn(),
  getRouteShape: vi.fn(),
  calculateRouteAlternatives: vi.fn(),
  getStationSchedule: vi.fn(async () => []),
  getStationRoutes: vi.fn(async () => []),
  getStopPredictions: vi.fn(async () => []),
}))
const osrm = vi.hoisted(() => ({ fetchOsrmRoute: vi.fn() }))

vi.mock('@vue-leaflet/vue-leaflet', async () => (await import('@/test/mapHarness')).vueLeafletFakes)
vi.mock('@/services/apiService', () => ({ default: api }))
vi.mock('@/services/osrmService', () => osrm)
vi.mock('@/stores/liveBuses', () => ({
  useLiveBusesStore: () => ({
    buses: [], source: null, connected: false, latestPositionAt: null,
    subscribe: vi.fn(), unsubscribe: vi.fn(),
  }),
}))

const stop = (id: number, name: string, latitude: number, longitude: number) => ({ id, name, latitude, longitude })
const A = stop(1, 'Gara', 45.8, 24.16)
const B = stop(2, 'Teatru', 45.79, 24.15)
const C = stop(3, 'Dumbrava', 45.77, 24.13)
const D = stop(4, 'Muzeu', 45.75, 24.11)
const allStations = [A, B, C, D]

/** Geometria simulată a unei linii: capetele cerute și un punct între ele, recunoscut după linie. */
const segmentOf = (routeId: number, fromId: number, toId: number) => {
  const from = allStations.find(s => s.id === fromId)!
  const to = allStations.find(s => s.id === toId)!
  return { points: [from, { latitude: from.latitude - 0.001 * routeId, longitude: to.longitude }, to] }
}
const busPath = (routeId: number, from: typeof A, to: typeof A) =>
  segmentOf(routeId, from.id, to.id).points.map(p => [p.latitude, p.longitude])
const walkPath = (from: [number, number], to: [number, number]) => [from, to]

const origin = { lat: 45.801, lon: 24.161 }
const destination = { lat: 45.749, lon: 24.109, name: 'Str. Destinației 1' }

const plan = {
  type: 'direct' as const,
  route1Id: 1, route1Number: '1', route1Name: 'Linia 1', route1Color: '#d2283e',
  stationsBetween: 3,
  departureTime: '10:00', arrivalTime: '10:30', departureAt: 0, arrivalAt: 0, estimated: false, legs: [], minutesUntil: 5,
  boardingStation: A, alightingStation: D,
  originLat: origin.lat, originLon: origin.lon, originName: 'Acasă',
  destLat: destination.lat, destLon: destination.lon, destName: destination.name,
  walkToStartMinutes: 2, walkToEndMinutes: 4,
  busSegments: [{ routeId: 1, routeNumber: '1', routeName: 'Linia 1', color: '#d2283e', startStationName: 'Gara', endStationName: 'Muzeu', stationCount: 4 }],
}

const transferPlan = {
  ...plan,
  type: 'transfer' as const,
  route1StationsCount: 2,
  transferStation: B,
  busSegments: [
    { routeId: 1, routeNumber: '1', routeName: '', color: '#111111', startStationName: 'Gara', endStationName: 'Teatru', stationCount: 2 },
    { routeId: 2, routeNumber: '2', routeName: '', color: '#222222', startStationName: 'Teatru', endStationName: 'Dumbrava', stationCount: 3 },
    { routeId: 3, routeNumber: '3', routeName: '', color: '#333333', startStationName: 'Dumbrava', endStationName: 'Muzeu', stationCount: 5 },
  ],
}

const busLeg = (routeNumber: string, color: string, from: typeof A, to: typeof A) =>
  ({ type: 'bus', routeNumber, color, startStation: from, endStation: to, stationCount: 2, duration: 6, startTime: '10:00', endTime: '10:06' })

const directAlternative = {
  routeType: 'direct', totalDuration: 20, routeRank: 1, routeCategory: '',
  departureTime: '10:00', arrivalTime: '10:20',
  segments: [busLeg('1', '#d2283e', A, D)],
}
const transferAlternative = {
  routeType: 'transfer', totalDuration: 25, routeRank: 2, routeCategory: '',
  segments: [
    busLeg('1', '#111111', A, B),
    { type: 'transfer', station: B, duration: 5 },
    busLeg('2', '#222222', B, C),
    busLeg('3', '#333333', C, D),
  ],
}

let fitted: number[][][]
let wrapper: VueWrapper

const mountMap = async (props: Record<string, unknown> = {}) => {
  const router = createRouter({ history: createMemoryHistory(), routes: [{ path: '/', component: { template: '<div />' } }] })
  await router.push('/')
  wrapper = mount(MapView, {
    attachTo: document.body,
    props: { allStations, stationsStatus: 'ready' as const, ...props },
    global: {
      plugins: [router, createPinia()],
      stubs: {
        RouterLink: RouterLinkStub,
        EnhancedSearch: true,
        MultimodalDirections: true,
        TransferRoute: true,
        WalkingDirections: true,
        AlternativeRoutesPanel: true,
        TripHistory: true,
        NearbyStationsPanel: true,
      },
    },
  })
  await vi.advanceTimersByTimeAsync(60) // harta apare după 50 ms
  await flushPromises()
  return wrapper
}

const panel = (name: string) => wrapper.findComponent({ name })
const emitFrom = async (name: string, event: string, ...args: unknown[]) => {
  panel(name).vm.$emit(event, ...args)
  await flushPromises()
}
const lines = () => drawnLines(wrapper.element)
const markers = () => drawnMarkers(wrapper.element)
const lineShapes = () => lines().map(line => [line.color, line.weight, line['dash-array'] ?? null, line.pane ?? null])

beforeEach(() => {
  vi.clearAllMocks()
  vi.spyOn(console, 'log').mockImplementation(() => {})
  vi.useFakeTimers({ toFake: ['setTimeout', 'clearTimeout', 'setInterval', 'clearInterval'] })
  localStorage.clear()
  fitted = []
  vi.spyOn(L.Map.prototype, 'fitBounds').mockImplementation(function (this: L.Map, bounds) {
    const box = bounds as L.LatLngBounds
    fitted.push([[box.getSouth(), box.getWest()], [box.getNorth(), box.getEast()]])
    return this
  })
  api.getRoutes.mockResolvedValue([1, 2, 3].map(id => ({ id, routeNumber: String(id), name: `Linia ${id}`, color: `#00000${id}` })))
  api.getRouteStations.mockResolvedValue([])
  api.getRouteSegment.mockImplementation(async (routeId: number, from: number, to: number) => segmentOf(routeId, from, to))
  api.calculateRouteAlternatives.mockResolvedValue([])
  osrm.fetchOsrmRoute.mockImplementation(async (_profile: string, points: { lat: number; lon: number }[]) => ({
    path: points.map(p => [p.lat, p.lon]), distance: 100, duration: 90,
  }))
})

afterEach(() => {
  wrapper.unmount()
  vi.useRealTimers()
  vi.restoreAllMocks()
})

describe('MapView: planul primit din planificator', () => {
  it('draws walking, the bus segment with its casing and the four pins of a direct trip', async () => {
    await mountMap()
    await wrapper.setProps({ tripPlan: plan })
    await flushPromises()

    expect(lineShapes()).toEqual([
      ['#16181d', 4, '1, 9', null],
      ['#ffffff', 10, null, 'casingPane'],
      ['#d2283e', 6, null, null],
      ['#16181d', 4, '1, 9', null],
    ])
    expect(lines()[0]!['lat-lngs']).toEqual(walkPath([origin.lat, origin.lon], [A.latitude, A.longitude]))
    expect(lines()[2]!['lat-lngs']).toEqual(busPath(1, A, D))
    expect(lines()[3]!['lat-lngs']).toEqual(walkPath([D.latitude, D.longitude], [destination.lat, destination.lon]))

    expect(markers().map(m => [m.at, m.icon, m.popup])).toEqual([
      [[origin.lat, origin.lon], 'trip-pin origin-pin', 'Acasă'],
      [[A.latitude, A.longitude], 'trip-pin boarding-pin', 'Urcare Gara'],
      [[D.latitude, D.longitude], 'trip-pin alighting-pin', 'Coborâre Muzeu'],
      [[destination.lat, destination.lon], 'trip-pin dest-pin', destination.name],
    ])

    expect(panel('MultimodalDirections').props()).toMatchObject({
      visible: true, startLocation: 'Acasă', endLocation: destination.name, boardingStation: 'Gara',
      alightingStation: 'Muzeu', busLine: '1', busColor: '#d2283e', busStationsList: ['Gara', 'Muzeu'],
      firstWalkTime: 2, secondWalkTime: 4, busTime: 6, busStationsCount: 3,
    })
    expect(panel('TransferRoute').exists()).toBe(false)
    expect(panel('WalkingDirections').exists()).toBe(false)
    expect(fitted[fitted.length - 1]).toEqual([[destination.lat, destination.lon], [origin.lat, origin.lon]])
  })

  it('draws no walking lines when the plan has no walking', async () => {
    await mountMap()
    await wrapper.setProps({ tripPlan: { ...plan, walkToStartMinutes: 0, walkToEndMinutes: 0 } })
    await flushPromises()

    expect(lineShapes()).toEqual([['#ffffff', 10, null, 'casingPane'], ['#d2283e', 6, null, null]])
    expect(osrm.fetchOsrmRoute).not.toHaveBeenCalled()
  })

  it('draws three bus segments and both transfer pins', async () => {
    await mountMap()
    await wrapper.setProps({ tripPlan: transferPlan })
    await flushPromises()

    expect(lineShapes()).toEqual([
      ['#16181d', 4, '1, 9', null],
      ['#ffffff', 10, null, 'casingPane'],
      ['#d2283e', 6, null, null],
      ['#ffffff', 10, null, 'casingPane'],
      ['#222222', 6, null, null],
      ['#ffffff', 10, null, 'casingPane'],
      ['#333333', 6, null, null],
      ['#16181d', 4, '1, 9', null],
    ])
    expect(lines()[2]!['lat-lngs']).toEqual(busPath(1, A, B))
    expect(lines()[4]!['lat-lngs']).toEqual(busPath(2, B, C))
    expect(lines()[6]!['lat-lngs']).toEqual(busPath(3, C, D))
    expect(markers().map(m => m.icon)).toEqual([
      'trip-pin origin-pin',
      'trip-pin boarding-pin',
      'trip-pin transfer-pin',
      'trip-pin transfer-pin secondary-transfer-pin',
      'trip-pin alighting-pin',
      'trip-pin dest-pin',
    ])
    expect(panel('TransferRoute').props()).toMatchObject({
      visible: true, startName: 'Acasă', endName: destination.name,
      transferStation: B, transferStation2: C, route2Number: '2', route2Color: '#222222',
      route2StationsCount: 3, route3Number: '3', busTime1: 4, busTime2: 6, busTime3: 10,
      firstWalkTime: 2, secondWalkTime: 4,
    })
    expect(panel('MultimodalDirections').exists()).toBe(false)
  })

  it('clears everything when the panel is closed', async () => {
    await mountMap()
    await wrapper.setProps({ tripPlan: transferPlan })
    await flushPromises()
    await emitFrom('TransferRoute', 'close')

    expect(lines()).toEqual([])
    expect(markers()).toEqual([])
    expect(panel('TransferRoute').exists()).toBe(false)
    expect(wrapper.emitted('routeSelected')).toEqual([[0, []]])
    expect(panel('WalkingDirections').exists()).toBe(true)
  })
})

describe('MapView: căutarea unei destinații', () => {
  const search = () => emitFrom('EnhancedSearch', 'routeSearchRequested', { ...origin, name: 'Acasă' }, destination)
  const offered = () => panel('AlternativeRoutesPanel').props('routes') as Record<string, unknown>[]

  it('offers the server alternatives, fastest first, plus walking', async () => {
    api.calculateRouteAlternatives.mockResolvedValue([transferAlternative, { ...directAlternative, routeRank: undefined }])
    await mountMap()
    await search()

    expect(api.calculateRouteAlternatives).toHaveBeenCalledWith(A.id, D.id)
    expect(offered().map(r => [r.routeType, r.totalDuration, r.routeRank, r.routeCategory])).toEqual([
      ['direct', 20, 1, 'Cea mai rapidă'],
      ['transfer', 25, 2, ''],
      // peste 3 km și mai lent decât autobuzul: fără varianta pe jos
    ])
    expect(lines()).toEqual([])
  })

  it('estimates direct and transfer options from the line stops when the server has none', async () => {
    api.calculateRouteAlternatives.mockRejectedValue(new Error('down'))
    api.getRouteStations.mockImplementation(async (routeId: number) =>
      ({ 1: [A, B, C, D], 2: [A, B], 3: [B, D] })[routeId] ?? [])
    await mountMap()
    await search()

    expect(offered().map(r => [r.routeType, r.routeNumber, r.totalDuration, r.routeCategory, r.routeRank])).toEqual([
      ['direct', '1', 9, 'Cea mai rapidă', 1],
      ['transfer', '1 → 3', 11, '', 2],
      ['transfer', '2 → 1', 14, 'Traseu mai lung', 3],
    ])
  })

  it('offers only walking when no line connects the two places', async () => {
    await mountMap()
    await search()

    expect(offered()).toHaveLength(1)
    expect(offered()[0]).toMatchObject({ routeType: 'walk-only', routeRank: 1, routeCategory: 'Distanța este scurtă — mergi direct pe jos.' })
  })

  it('draws the chosen direct option with the walks to and from the stops', async () => {
    api.calculateRouteAlternatives.mockResolvedValue([directAlternative])
    await mountMap()
    await search()
    await emitFrom('AlternativeRoutesPanel', 'selectRoute', offered()[0])

    expect(panel('AlternativeRoutesPanel').exists()).toBe(false)
    expect(lineShapes()).toEqual([
      ['#16181d', 4, '1, 9', null],
      ['#ffffff', 10, null, 'casingPane'],
      ['#d2283e', 6, null, null],
      ['#16181d', 4, '1, 9', null],
    ])
    expect(lines()[2]!['lat-lngs']).toEqual(busPath(1, A, D))
    expect(panel('MultimodalDirections').props()).toMatchObject({
      startLocation: 'Locația ta', endLocation: 'Destinația', boardingStation: 'Gara', alightingStation: 'Muzeu',
      busLine: '1', busColor: '#d2283e', busTime: 6, busStationsCount: 2,
      busStartTime: '10:00', busEndTime: '10:06', departureTime: '10:00', arrivalTime: '10:20',
    })
    expect(JSON.parse(localStorage.getItem('tursib_trip_history')!)[0]).toMatchObject({
      startLocation: 'Locația ta', endLocation: destination.name, routeType: 'direct',
      endCoords: { lat: destination.lat, lon: destination.lon },
      routeDetails: { busLines: ['1'], totalDuration: 20, totalStations: 0 },
    })
    expect(fitted).toHaveLength(1)
  })

  it('draws the chosen three-bus option', async () => {
    api.calculateRouteAlternatives.mockResolvedValue([transferAlternative])
    await mountMap()
    await search()
    await emitFrom('AlternativeRoutesPanel', 'selectRoute', offered()[0])

    expect(lineShapes().map(shape => shape[0])).toEqual([
      '#16181d', '#ffffff', '#111111', '#ffffff', '#222222', '#ffffff', '#333333', '#16181d',
    ])
    expect(panel('TransferRoute').props()).toMatchObject({
      startName: 'Locația ta', endName: 'Destinația', transferStation: B, transferStation2: C,
      boardingStation: A, alightingStation: D, route1Color: '#111111', route2Number: '2', route3Number: '3',
      busTime1: 6, busTime2: 6, busTime3: 6, bus3StartTime: '10:00',
    })

    await emitFrom('TransferRoute', 'close')
    expect(lines()).toEqual([])
  })

  it('draws a walking-only choice', async () => {
    await mountMap()
    await search()
    await emitFrom('AlternativeRoutesPanel', 'selectRoute', offered()[0])

    expect(lineShapes()).toEqual([['#16181d', 4, '1, 9', null]])
    expect(lines()[0]!['lat-lngs']).toEqual(walkPath([origin.lat, origin.lon], [destination.lat, destination.lon]))
    expect(panel('MultimodalDirections').props()).toMatchObject({
      startLocation: 'Locația ta', endLocation: destination.name, busLine: '', busColor: '',
    })
    expect(markers().map(m => m.icon)).toEqual(['trip-pin origin-pin', 'trip-pin dest-pin'])
  })

  it('offers the same options for a trip from the history', async () => {
    api.calculateRouteAlternatives.mockResolvedValue([directAlternative])
    await mountMap()
    await emitFrom('TripHistory', 'selectTrip', {
      id: 'x', timestamp: 0, startLocation: 'Acasă', endLocation: destination.name,
      startCoords: origin, endCoords: { lat: destination.lat, lon: destination.lon },
      routeType: 'direct', routeDetails: { busLines: ['1'], totalDuration: 20, totalStations: 0 },
    })

    expect(offered().map(r => r.routeType)).toEqual(['direct'])
    expect(panel('TripHistory').props('visible')).toBe(false)
  })
})

describe('MapView: indicații pe jos până la o stație', () => {
  it('draws the calculated path with its snapped ends and clears it on close', async () => {
    await mountMap()
    await emitFrom('EnhancedSearch', 'walkingDirectionsRequested', { ...origin, name: 'Acasă' }, D)

    expect(panel('WalkingDirections').props()).toMatchObject({
      visible: true, startLat: origin.lat, endLat: D.latitude, startName: 'Acasă', endName: 'Muzeu',
    })
    expect(fitted).toHaveLength(1)

    await emitFrom('WalkingDirections', 'routeCalculated', [[45.8, 24.1], [45.7, 24.2]])
    await emitFrom('WalkingDirections', 'snappedCoordinates', { lat: 45.8, lon: 24.1 }, { lat: 45.7, lon: 24.2 })

    expect(lineShapes()).toEqual([['#16181d', 5, '1, 10', null]])
    expect(markers().map(m => m.icon)).toEqual(['snapped-marker start', 'snapped-marker end'])

    await emitFrom('WalkingDirections', 'close')
    expect(lines()).toEqual([])
    expect(markers()).toEqual([])
  })
})
