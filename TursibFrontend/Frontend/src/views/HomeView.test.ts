import { describe, it, expect, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createRouter, createMemoryHistory } from 'vue-router'
import { createPinia } from 'pinia'
import HomeView from '@/views/HomeView.vue'

vi.mock('@/services/apiService', () => ({
  default: { getStations: vi.fn(async () => []), getRoutes: vi.fn(async () => []) },
}))
vi.mock('@/stores/liveBuses', () => ({
  useLiveBusesStore: () => ({ buses: [], source: null, subscribe: vi.fn(), unsubscribe: vi.fn() }),
}))

describe('HomeView', () => {
  it.each(['plan', 'departures'])('opens the %s tab asked for by the bottom navigation', async tab => {
    const router = createRouter({ history: createMemoryHistory(), routes: [{ path: '/', component: { template: '<div />' } }] })
    await router.push('/')
    const wrapper = mount(HomeView, {
      attachTo: document.body,
      global: { plugins: [router, createPinia()], stubs: { MapView: true, BottomNav: true } },
    })

    await router.push({ path: '/', query: { tab } })
    await flushPromises()

    const selected = tab === 'plan' ? 'panel-tab-plan' : 'panel-tab-schedule'
    expect(wrapper.find(`#${selected}`).attributes('aria-selected')).toBe('true')
    expect(router.currentRoute.value.query).toEqual({})
    wrapper.unmount()
  })

  it('keeps the map usable next to a page, with the planner behind it inert', async () => {
    const page = { template: '<div />' }
    const router = createRouter({
      history: createMemoryHistory(),
      routes: [{ path: '/', component: page }, { path: '/settings', component: page }],
    })
    await router.push('/settings')
    const wrapper = mount(HomeView, {
      global: { plugins: [router, createPinia()], stubs: { MapView: true, BottomNav: true } },
    })
    await flushPromises()

    expect(wrapper.find('aside.sidebar').attributes('inert')).toBeDefined()
    expect(wrapper.find('.app-container--page').exists()).toBe(true)

    await router.push('/')
    await flushPromises()
    expect(wrapper.find('aside.sidebar').attributes('inert')).toBeUndefined()
    wrapper.unmount()
  })

  it('opens the routes tab for a line picked in the top bar', async () => {
    const router = createRouter({ history: createMemoryHistory(), routes: [{ path: '/', component: { template: '<div />' } }] })
    await router.push('/')
    const wrapper = mount(HomeView, {
      attachTo: document.body,
      global: { plugins: [router, createPinia()], stubs: { MapView: true, BottomNav: true } },
    })

    ;(wrapper.vm as unknown as { showLine: (id: number) => void }).showLine(7)
    await flushPromises()

    expect(wrapper.find('#panel-tab-routes').attributes('aria-selected')).toBe('true')
    expect((wrapper.vm as unknown as { activeTab: string }).activeTab).toBe('routes')
    wrapper.unmount()
  })
})
