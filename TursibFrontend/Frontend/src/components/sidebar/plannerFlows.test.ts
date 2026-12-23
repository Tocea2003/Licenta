import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, type VueWrapper } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import Sidebar from '@/components/Sidebar.vue'
import apiService from '@/services/apiService'
import { fetchWalkingRoute } from '@/services/valhallaService'
import { requestTripTo, tripRequest } from '@/composables/tripRequest'
import { useRecentSearches } from '@/composables/useRecentSearches'
import { useLanguage } from '@/composables/useLanguage'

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

const api = vi.mocked(apiService)
const { t } = useLanguage()
const stations = [
  { id: 1, name: 'Gara', latitude: 45.8, longitude: 24.16 },
  { id: 2, name: 'Cibin', latitude: 45.81, longitude: 24.14 }
]

let wrapper: VueWrapper
const open = () => {
  wrapper = mount(Sidebar, { props: { allStations: stations } })
  return wrapper
}
const chip = (text: string) => wrapper.findAll('.shortcuts__chip').find(button => button.text().includes(text))!
const searchedPairs = () => api.calculateRouteAlternatives.mock.calls.map(call => [call[0], call[1]])

beforeEach(() => {
  localStorage.clear()
  setActivePinia(createPinia())
  vi.resetAllMocks()
  vi.spyOn(console, 'log').mockImplementation(() => {})
  useRecentSearches().clearRecentSearches()
  tripRequest.value = null
  api.getRoutes.mockResolvedValue([])
  api.calculateRouteAlternatives.mockResolvedValue([])
  vi.mocked(fetchWalkingRoute).mockResolvedValue({
    distanceM: 2100, durationS: 1500, geometry: [], steps: [], approximate: false
  })
})

afterEach(() => {
  wrapper?.unmount()
  vi.useRealTimers()
  vi.unstubAllGlobals()
})

describe('planner shortcuts', () => {
  beforeEach(() => {
    const { addRecentSearch } = useRecentSearches()
    for (const station of stations) {
      addRecentSearch({
        query: station.name,
        type: 'station',
        result: { name: station.name, lat: station.latitude, lon: station.longitude, stationId: station.id }
      })
    }
  })

  it('fills the destination, then the origin, and searches once both ends are picked', async () => {
    open()
    await chip('Cibin').trigger('click')
    expect(api.calculateRouteAlternatives).not.toHaveBeenCalled()

    await chip('Gara').trigger('click')
    await flushPromises()

    expect(searchedPairs()).toEqual([[1, 2]])
    expect(wrapper.findAll('.field-value').map(value => value.text())).toEqual(['Gara', 'Cibin'])
    expect(wrapper.find('.shortcuts').exists()).toBe(false)
  })

  it('searches the reverse trip after a swap', async () => {
    open()
    await chip('Cibin').trigger('click')
    await chip('Gara').trigger('click')
    await flushPromises()

    await wrapper.find('.swap-btn').trigger('click')
    await flushPromises()

    expect(searchedPairs()).toEqual([[1, 2], [2, 1]])
  })

  it('starts from the current location when asked', async () => {
    vi.stubGlobal('navigator', {
      geolocation: {
        getCurrentPosition: (ok: PositionCallback) =>
          ok({ coords: { latitude: 45.7999, longitude: 24.1601 } } as GeolocationPosition)
      }
    })
    open()
    await chip('Cibin').trigger('click')
    await chip(t('myLocation')).trigger('click')
    await flushPromises()

    expect(wrapper.findAll('.field-value')[0]!.text()).toBe(t('myLocation'))
    expect(api.calculateRouteAlternatives).toHaveBeenCalled()
  })

  it('takes the destination asked for from another page', async () => {
    open()
    requestTripTo({ name: 'Cibin', lat: 45.81, lon: 24.14, stationId: 2 })
    await flushPromises()

    expect(wrapper.find('.field-value').text()).toBe('Cibin')
    expect(tripRequest.value).toBeNull()
  })
})

describe('departure board', () => {
  const entry = (departureTime: string) => ({
    routeId: 7, routeNumber: '12', routeName: 'Gara - Cibin', directionId: 0,
    direction: 'Cibin', arrivalTime: departureTime, departureTime
  })

  it('counts down, lets in later departures and keeps the data when a refresh fails', async () => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-12-23T20:50:00+02:00'))
    api.getStationSchedule.mockResolvedValueOnce([entry('20:53:00'), entry('21:51:00')])
    open()
    await wrapper.find('#panel-tab-schedule').trigger('click')
    await wrapper.find('.field--search input').setValue('Gara')
    await wrapper.find('.autocomplete-item').trigger('click')
    await flushPromises()

    const waits = () => wrapper.findAll('.departure-wait').map(wait => wait.text())
    expect(waits()).toEqual([t('tripLeaveIn', '', { n: 3 })])

    await vi.advanceTimersByTimeAsync(5 * 60_000)
    expect(waits()).toEqual([t('tripInMinutes', '', { n: 56 })])

    api.getStationSchedule.mockRejectedValueOnce(new Error('Network Error'))
    await wrapper.find('.refresh-bar__btn').trigger('click')
    await flushPromises()

    expect(wrapper.find('.refresh-bar__text').classes()).toContain('is-failed')
    expect(waits()).toHaveLength(1)
  })

  it('offers the stops seen before', async () => {
    api.getStationSchedule.mockResolvedValue([])
    open()
    await wrapper.find('#panel-tab-schedule').trigger('click')
    await wrapper.find('.field--search input').setValue('Cibin')
    await wrapper.find('.autocomplete-item').trigger('click')
    await flushPromises()
    await wrapper.find('.field--search button').trigger('click')

    await wrapper.find('.recent-stops__chip').trigger('click')
    await flushPromises()

    expect(api.getStationSchedule).toHaveBeenLastCalledWith(2)
  })
})
