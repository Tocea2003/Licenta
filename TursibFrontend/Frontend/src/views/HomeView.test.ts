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
})
