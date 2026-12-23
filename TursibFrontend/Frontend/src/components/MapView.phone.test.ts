import { afterEach, beforeEach, describe, it, expect, vi } from 'vitest'
import { flushPromises, mount, RouterLinkStub } from '@vue/test-utils'
import { createRouter, createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import MapView from '@/components/MapView.vue'

const api = vi.hoisted(() => ({
  getRoutes: vi.fn(async () => [{ id: 1, routeNumber: '1', name: 'Linia 1', color: '#d2283e' }]),
  getStationSchedule: vi.fn(async () => []),
  getStationRoutes: vi.fn(async () => []),
  getStopPredictions: vi.fn(async () => []),
  getRouteStations: vi.fn(async () => []),
}))
vi.mock('@/services/apiService', () => ({ default: api }))
vi.mock('@/stores/liveBuses', () => ({
  useLiveBusesStore: () => ({
    buses: [], source: null, connected: false, latestPositionAt: null,
    subscribe: vi.fn(), unsubscribe: vi.fn(),
  }),
}))

const stations = [{ id: 7, name: 'A. Șaguna', latitude: 45.798, longitude: 24.152 }]

const phone = (matches: boolean) => {
  window.matchMedia = vi.fn((query: string) => ({
    matches: matches && query.includes('max-width'),
    media: query,
    addEventListener: vi.fn(),
    removeEventListener: vi.fn(),
  })) as unknown as typeof window.matchMedia
}

const mountMap = async () => {
  const router = createRouter({ history: createMemoryHistory(), routes: [{ path: '/', component: { template: '<div />' } }] })
  await router.push('/')
  const wrapper = mount(MapView, {
    props: { allStations: stations, stationsStatus: 'ready' },
    global: {
      plugins: [router, createPinia()],
      stubs: { LMap: true, RouterLink: RouterLinkStub },
    },
  })
  await flushPromises()
  return wrapper
}

describe('MapView home screen', () => {
  const originalMatchMedia = window.matchMedia
  beforeEach(() => localStorage.clear())
  afterEach(() => { window.matchMedia = originalMatchMedia })

  it('shows the search, filter chips and the nearby sheet on a phone', async () => {
    phone(true)
    const wrapper = await mountMap()

    expect(wrapper.find('input[type="search"]').attributes('placeholder')).toBe('Unde mergi?')
    expect(wrapper.find('.account__avatar').exists()).toBe(true)
    expect(wrapper.findAll('.line-chip')).toHaveLength(3)
    expect(wrapper.find('.nearby-sheet').text()).toContain('A. Șaguna')
    expect(wrapper.find('.map-controls').exists()).toBe(false)
    expect(wrapper.find('.sidebar-toggle-btn').exists()).toBe(false)

    await wrapper.findAll('.line-chip')[1]!.trigger('click')
    expect(wrapper.find('.nearby-sheet').text()).toContain('Conectează-te')
    wrapper.unmount()
  })

  it('keeps the desktop layout on a wide screen', async () => {
    phone(false)
    const wrapper = await mountMap()

    expect(wrapper.find('.map-controls').exists()).toBe(true)
    expect(wrapper.find('.sidebar-toggle-btn').exists()).toBe(true)
    expect(wrapper.find('.nearby-sheet').exists()).toBe(false)
    expect(wrapper.find('.line-chips').exists()).toBe(false)
    expect(wrapper.find('.account__avatar').exists()).toBe(false)
    wrapper.unmount()
  })
})
