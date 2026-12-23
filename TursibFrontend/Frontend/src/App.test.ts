import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import { createMemoryHistory, createRouter } from 'vue-router'
import App from '@/App.vue'

vi.mock('@/views/HomeView.vue', () => ({ default: { template: '<div />' } }))
vi.mock('@/components/shell/AppBar.vue', () => ({ default: { template: '<header />' } }))
vi.mock('@/components/BottomNav.vue', () => ({ default: { template: '<nav />' } }))
vi.mock('@/components/OnboardingTutorial.vue', () => ({ default: { template: '<div />' } }))

const page = { template: '<div />' }
const open = async () => {
  const router = createRouter({
    history: createMemoryHistory(),
    routes: ['/', '/settings'].map(path => ({ path, component: page }))
  })
  await router.push('/')
  const wrapper = mount(App, { attachTo: document.body, global: { plugins: [router] } })
  return { router, wrapper }
}
const button = (name: string) => {
  const element = document.createElement('button')
  element.textContent = name
  document.body.appendChild(element)
  return element
}

describe('focus around a side page', () => {
  afterEach(() => { document.body.innerHTML = '' })

  it('returns to the control that opened the page', async () => {
    const { router, wrapper } = await open()
    const opener = button('opener')
    opener.focus()
    await router.push('/settings')
    await flushPromises()
    await router.push('/')
    await flushPromises()

    expect(document.activeElement).toBe(opener)
    wrapper.unmount()
  })

  it('stays where the user already moved it, because the page is not modal', async () => {
    const { router, wrapper } = await open()
    const opener = button('opener')
    const elsewhere = button('elsewhere')
    opener.focus()
    await router.push('/settings')
    await flushPromises()

    elsewhere.focus()
    await router.push('/')
    await flushPromises()

    expect(document.activeElement).toBe(elsewhere)
    wrapper.unmount()
  })
})
