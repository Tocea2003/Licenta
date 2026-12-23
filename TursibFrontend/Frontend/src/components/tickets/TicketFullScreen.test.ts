import { afterEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import ActiveTicketCard from '@/components/tickets/ActiveTicketCard.vue'
import { useLanguage } from '@/composables/useLanguage'

vi.mock('qrcode', () => ({ default: { toDataURL: vi.fn().mockResolvedValue('data:image/png;base64,AA==') } }))

const { t } = useLanguage()
const ticket = (validUntil: number) => ({
  id: 1, ticketType: 'single' as const, priceRon: 3.5, status: 'active', qrToken: '0123456789abcdef',
  purchasedAt: new Date().toISOString(), validFrom: new Date().toISOString(),
  validUntil: new Date(validUntil).toISOString()
})
const overlay = () => document.body.querySelector('.full-ticket')

describe('full-screen ticket', () => {
  afterEach(() => vi.unstubAllGlobals())

  it('keeps the screen on while open and closes with Escape without reaching the page', async () => {
    const release = vi.fn().mockResolvedValue(undefined)
    const request = vi.fn().mockResolvedValue({ release, addEventListener: vi.fn() })
    vi.stubGlobal('navigator', { wakeLock: { request } })
    const pageEscape = vi.fn()
    const listener = (event: KeyboardEvent) => { if (!event.defaultPrevented) pageEscape() }
    window.addEventListener('keydown', listener)

    const wrapper = mount(ActiveTicketCard, { props: { ticket: ticket(Date.now() + 60_000) }, attachTo: document.body })
    await flushPromises()
    await wrapper.get('.active-show').trigger('click')
    await flushPromises()

    expect(overlay()!.textContent).toContain('01234567…cdef')
    expect(overlay()!.textContent).toContain(t('uxScreenAwake'))
    expect(request).toHaveBeenCalledWith('screen')

    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', cancelable: true }))
    await flushPromises()

    expect(overlay()).toBeNull()
    expect(release).toHaveBeenCalled()
    expect(pageEscape).not.toHaveBeenCalled()
    window.removeEventListener('keydown', listener)
    wrapper.unmount()
  })

  it('lets the screen sleep if it is closed before the wake lock is granted', async () => {
    let grant!: (sentinel: unknown) => void
    const release = vi.fn().mockResolvedValue(undefined)
    vi.stubGlobal('navigator', { wakeLock: { request: () => new Promise(resolve => { grant = resolve }) } })
    const wrapper = mount(ActiveTicketCard, { props: { ticket: ticket(Date.now() + 60_000) }, attachTo: document.body })
    await flushPromises()
    await wrapper.get('.active-show').trigger('click')
    await wrapper.get('.active-show').trigger('click')
    ;(overlay()!.querySelector('.full-ticket__close') as HTMLButtonElement).click()
    await flushPromises()

    grant({ release, addEventListener: vi.fn() })
    await flushPromises()

    expect(release).toHaveBeenCalled()
    wrapper.unmount()
  })

  it('says when the ticket has expired', async () => {
    const wrapper = mount(ActiveTicketCard, { props: { ticket: ticket(Date.now() - 1000) }, attachTo: document.body })
    await flushPromises()
    await wrapper.get('.active-show').trigger('click')
    await flushPromises()

    expect(overlay()!.textContent).toContain(t('uxTicketExpired'))
    wrapper.unmount()
  })
})
