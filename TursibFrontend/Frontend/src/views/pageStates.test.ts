import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, RouterLinkStub } from '@vue/test-utils'

const login = vi.hoisted(() => vi.fn())
const getMyTickets = vi.hoisted(() => vi.fn())

vi.mock('@/services/adminService', () => ({
  authService: { login, register: vi.fn(), isAuthenticated: () => false, getUser: () => null }
}))
vi.mock('@/services/ticketsService', () => ({ default: { getMyTickets } }))

import Login from '@/views/Login.vue'
import TicketsView from '@/views/TicketsView.vue'
import FavoritesView from '@/views/FavoritesView.vue'
import { useLanguage } from '@/composables/useLanguage'

vi.mock('vue-router', async importOriginal => ({
  ...(await importOriginal<typeof import('vue-router')>()),
  useRouter: () => ({ push: vi.fn() })
}))

const global = {
  stubs: { RouterLink: RouterLinkStub, 'router-link': RouterLinkStub, GoogleSignIn: true }
}
const { t } = useLanguage()
const unreachable = { request: {}, code: 'ERR_NETWORK' }

async function submitLogin(username: string, password: string) {
  const wrapper = mount(Login, { global })
  await wrapper.get('#username').setValue(username)
  await wrapper.get('#password').setValue(password)
  await wrapper.get('form').trigger('submit')
  await flushPromises()
  return wrapper
}

describe('page states', () => {
  beforeEach(() => {
    localStorage.clear()
    login.mockReset()
    getMyTickets.mockReset()
    vi.spyOn(console, 'error').mockImplementation(() => {})
  })

  it('validates the login fields before calling the API', async () => {
    const wrapper = await submitLogin('', '')

    expect(login).not.toHaveBeenCalled()
    expect(wrapper.text()).toContain(t('pageUsernameRequired'))
    expect(wrapper.text()).toContain(t('pagePasswordRequired'))
  })

  it('says the server is unreachable instead of blaming the password', async () => {
    login.mockRejectedValue(unreachable)

    const wrapper = await submitLogin('ana', 'secret123')

    expect(wrapper.get('[role="alert"]').text()).toContain(t('pageErrUnreachable'))
    expect(wrapper.text()).not.toContain(t('wrongCredentials'))
    await wrapper.get('.auth-retry').trigger('click')
    expect(login).toHaveBeenCalledTimes(2)
  })

  it('reports wrong credentials on 401', async () => {
    login.mockRejectedValue({ response: { status: 401 } })

    const wrapper = await submitLogin('ana', 'gresit123')

    expect(wrapper.get('[role="alert"]').text()).toContain(t('wrongCredentials'))
    expect(wrapper.find('.auth-retry').exists()).toBe(false)
  })

  it('offers a retry when tickets cannot be loaded, then shows the empty state', async () => {
    getMyTickets.mockRejectedValueOnce(unreachable).mockResolvedValueOnce([])

    const wrapper = mount(TicketsView, { global })
    await flushPromises()
    expect(wrapper.get('[role="alert"]').text()).toContain(t('pageErrUnreachable'))
    // tarifele rămân vizibile și fără server
    expect(wrapper.findAll('.buy-option')).toHaveLength(5)

    await wrapper.get('[data-test="retry"]').trigger('click')
    await flushPromises()
    expect(wrapper.find('[role="alert"]').exists()).toBe(false)
    expect(wrapper.text()).toContain(t('pageNoTickets'))
  })

  it('asks a signed-out visitor to sign in before saving favorites', () => {
    const wrapper = mount(FavoritesView, { global })

    expect(wrapper.text()).toContain(t('pageFavSignInTitle'))
    expect(wrapper.find('.quick-add').exists()).toBe(false)
  })
})
