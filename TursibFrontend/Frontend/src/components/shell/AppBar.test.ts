import { describe, it, expect, beforeEach, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createRouter, createMemoryHistory } from 'vue-router'
import { reactive } from 'vue'
import AppBar from './AppBar.vue'

const live = reactive({ buses: [] as unknown[], source: null as string | null, subscribe: vi.fn(), unsubscribe: vi.fn() })
vi.mock('@/stores/liveBuses', () => ({ useLiveBusesStore: () => live }))
vi.mock('@/services/apiService', () => ({
  default: { getRoutes: vi.fn(async () => [{ id: 7, routeNumber: '12', name: 'Gara - Cibin', color: '#2547c9' }]) }
}))
vi.mock('@/services/geocodingService', () => ({ searchAddresses: vi.fn(async () => []) }))

const stations = [{ id: 1, name: 'Piața Unirii', latitude: 45.79, longitude: 24.14 }]
const page = { template: '<div />' }

const mountBar = async (path = '/', tab = 'plan') => {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: ['/', '/tickets', '/favorites', '/station/:id', '/login', '/signup', '/settings', '/statistics', '/about']
      .map(p => ({ path: p, component: page }))
  })
  await router.push(path)
  const wrapper = mount(AppBar, {
    attachTo: document.body,
    props: { tab, stations, stationsStatus: 'ready' as const },
    global: { plugins: [router] }
  })
  await flushPromises()
  return { wrapper, router }
}

const current = (wrapper: Awaited<ReturnType<typeof mountBar>>['wrapper']) =>
  wrapper.find('nav [aria-current="page"]').text()

describe('AppBar', () => {
  beforeEach(() => {
    localStorage.clear()
    live.buses = []
    live.source = null
  })

  it('counts live buses, with the amber dot only when there are some', async () => {
    const { wrapper } = await mountBar()
    expect(wrapper.find('.live-pill').exists()).toBe(false)

    live.source = 'firebase'
    await flushPromises()
    expect(wrapper.find('.live-pill__full').text()).toBe('Niciun autobuz live')
    expect(wrapper.find('.live-pill__dot').exists()).toBe(false)

    live.buses = [{}, {}]
    await flushPromises()
    expect(wrapper.find('.live-pill__dot').exists()).toBe(true)
    wrapper.unmount()
  })

  it.each([
    ['/', 'plan', 'Hartă'],
    ['/', 'schedule', 'Plecări'],
    ['/station/3', 'plan', 'Plecări'],
    ['/tickets', 'plan', 'Bilete'],
    ['/favorites', 'plan', 'Favorite']
  ])('marks the section for %s (%s tab)', async (path, tab, label) => {
    const { wrapper } = await mountBar(path, tab)
    expect(current(wrapper)).toBe(label)
    wrapper.unmount()
  })

  it('searches stops and lines and opens the chosen one with the keyboard', async () => {
    const { wrapper } = await mountBar()
    const input = wrapper.find('input[role="combobox"]')
    await input.trigger('focus')
    await flushPromises()

    await input.setValue('piata')
    await input.trigger('keydown', { key: 'Enter' })
    expect(wrapper.emitted('station')).toEqual([[stations[0]]])

    await input.trigger('focus')
    await input.setValue('12')
    await input.trigger('keydown', { key: 'Enter' })
    expect(wrapper.emitted('line')).toEqual([[7]])
    wrapper.unmount()
  })
})
