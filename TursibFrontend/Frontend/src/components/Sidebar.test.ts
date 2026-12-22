import { describe, it, expect, beforeEach, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createPinia, setActivePinia } from 'pinia'
import Sidebar from '@/components/Sidebar.vue'
import apiService from '@/services/apiService'

vi.mock('@/services/apiService', () => ({
  default: {
    getRoutes: vi.fn(),
    getRouteStations: vi.fn(),
    getStationSchedule: vi.fn(),
    calculateRouteAlternatives: vi.fn()
  }
}))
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
