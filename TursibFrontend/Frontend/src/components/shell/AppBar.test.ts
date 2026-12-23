import { describe, it, expect, beforeEach, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createRouter, createMemoryHistory } from 'vue-router'
import { reactive } from 'vue'
import AppBar from './AppBar.vue'
import apiService from '@/services/apiService'
import { useRecentSearches } from '@/composables/useRecentSearches'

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

  const shortcut = () => document.body.dispatchEvent(new KeyboardEvent('keydown', { key: '/', bubbles: true, cancelable: true }))

  it('leaves the keyboard inside an open modal when "/" is pressed', async () => {
    const { wrapper } = await mountBar()
    const dialog = document.createElement('div')
    dialog.setAttribute('aria-modal', 'true')
    document.body.appendChild(dialog)

    shortcut()
    expect(document.activeElement).not.toBe(wrapper.find('input[role="combobox"]').element)

    dialog.remove()
    shortcut()
    expect(document.activeElement).toBe(wrapper.find('input[role="combobox"]').element)
    wrapper.unmount()
  })

  it('keeps searching stops when the line list answers with something else than a list', async () => {
    vi.mocked(apiService.getRoutes).mockResolvedValueOnce('<!doctype html>' as never)
    const { wrapper } = await mountBar()
    const input = wrapper.find('input[role="combobox"]')
    await input.trigger('focus')
    await flushPromises()
    await input.setValue('piata')

    expect(wrapper.findAll('[role="option"]').map(option => option.text())).toEqual(['Piața Unirii'])
    wrapper.unmount()
  })

  it('highlights the first suggestion again after one was chosen', async () => {
    const { addRecentSearch, clearRecentSearches } = useRecentSearches()
    clearRecentSearches()
    for (const name of ['Cibin', 'Gara']) {
      addRecentSearch({ query: name, type: 'address', result: { name, lat: 45.8, lon: 24.1 } })
    }
    const { wrapper } = await mountBar()
    const input = wrapper.find('input[role="combobox"]')
    await input.trigger('focus')
    await input.trigger('keydown', { key: 'ArrowDown' })
    await input.trigger('keydown', { key: 'Enter' })
    await input.trigger('focus')

    expect(wrapper.findAll('[role="option"]')[0]!.attributes('aria-selected')).toBe('true')
    wrapper.unmount()
  })

  it.each(['/settings', '/about'])('keeps focus on the account button after choosing %s in its menu', async path => {
    const { wrapper, router } = await mountBar()
    const trigger = wrapper.find('.shell-avatar')
    await trigger.trigger('click')
    const link = wrapper.find(`a[href="${path}"]`)
    ;(link.element as HTMLElement).focus()
    await link.trigger('click', { button: 0 })
    await flushPromises()

    expect(router.currentRoute.value.path).toBe(path)
    expect(document.activeElement).toBe(trigger.element)
    wrapper.unmount()
  })
})
