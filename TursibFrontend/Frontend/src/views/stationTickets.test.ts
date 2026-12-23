import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount, RouterLinkStub } from '@vue/test-utils'

const api = vi.hoisted(() => ({ getStation: vi.fn(), getStationRoutes: vi.fn(), getStationSchedule: vi.fn() }))
const live = vi.hoisted(() => ({ buses: [] as unknown[], subscribe: vi.fn(), unsubscribe: vi.fn() }))
const getMyTickets = vi.hoisted(() => vi.fn())
const purchase = vi.hoisted(() => vi.fn())

vi.mock('@/services/apiService', () => ({ default: api }))
vi.mock('@/stores/liveBuses', () => ({ useLiveBusesStore: () => live }))
vi.mock('@/services/ticketsService', () => ({ default: { getMyTickets, purchase } }))
vi.mock('vue-router', async importOriginal => ({
  ...(await importOriginal<typeof import('vue-router')>()),
  useRoute: () => ({ params: { id: '5' }, query: {} }),
  useRouter: () => ({ push: vi.fn(), back: vi.fn() })
}))

import StationDetailsView from '@/views/StationDetailsView.vue'
import TicketsView from '@/views/TicketsView.vue'
import TicketCheckoutView from '@/views/TicketCheckoutView.vue'
import CardInputForm from '@/components/CardInputForm.vue'
import { useLanguage } from '@/composables/useLanguage'

const global = { stubs: { RouterLink: RouterLinkStub } }
const { t } = useLanguage()

const entry = (departureTime: string, routeId: number, direction: string) => ({
  routeId,
  routeNumber: String(routeId),
  routeName: `Linia ${routeId}`,
  routeColor: '#d2283e',
  direction,
  directionId: 0,
  arrivalTime: departureTime,
  departureTime
})

describe('station board', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-12-23T20:50:00+02:00'))
    api.getStation.mockResolvedValue({ id: 5, name: 'Piața Cibin', latitude: 45.8, longitude: 24.15 })
    api.getStationRoutes.mockResolvedValue([{ id: 1, routeNumber: '1', name: 'Linia 1', color: '#d2283e' }])
    api.getStationSchedule.mockResolvedValue([entry('21:04:00', 1, 'Hornbach'), entry('21:10:00', 2, 'Gară'), entry('06:00:00', 2, 'Gară')])
    live.buses = [
      { id: 'route_1_bus_0', routeId: 1, nextStationId: 5, nextStationEta: 120, occupancy: 10 },
      { id: 'route_1_bus_1', routeId: 1, nextStationId: 9, nextStationEta: 30 }
    ]
  })

  afterEach(() => vi.useRealTimers())

  it('shows approaching buses apart from the scheduled departures and filters by line', async () => {
    const wrapper = mount(StationDetailsView, { global })
    await flushPromises()

    expect(live.subscribe).toHaveBeenCalled()
    const liveRows = wrapper.findAll('.departures--live .departure')
    expect(liveRows).toHaveLength(1)
    expect(liveRows[0]!.text()).toContain('Hornbach')
    expect(liveRows[0]!.text()).toContain('2 min')
    expect(liveRows[0]!.text()).toContain(t('stnOccupancy_low'))
    expect(wrapper.findAll('.departure-clock').map(c => c.text())).toEqual(['21:04', '21:10'])

    await wrapper.findAll('.line-filter button').find(b => b.text() === '2')!.trigger('click')
    expect(wrapper.find('.departures--live').exists()).toBe(false)
    expect(wrapper.findAll('.departure-clock').map(c => c.text())).toEqual(['21:10'])

    await wrapper.get('.timetable-toggle').trigger('click')
    expect(wrapper.findAll('.timetable-times li').map(li => li.text())).toEqual(['06:00', '21:10'])
  })

  it('shows the error state when the API answers with something that is not a list', async () => {
    vi.spyOn(console, 'error').mockImplementation(() => {})
    api.getStationSchedule.mockResolvedValue('<!doctype html>')
    const wrapper = mount(StationDetailsView, { global })
    await flushPromises()

    expect(wrapper.text()).toContain(t('stationLoadError'))
    expect(wrapper.find('.departure').exists()).toBe(false)
  })
})

describe('tickets page', () => {
  beforeEach(() => {
    vi.spyOn(console, 'error').mockImplementation(() => {})
  })

  it('shows the active ticket and pays for the selected type', async () => {
    getMyTickets.mockResolvedValue([{
      id: 1,
      ticketType: 'single',
      priceRon: 3.5,
      status: 'active',
      purchasedAt: new Date().toISOString(),
      validFrom: new Date().toISOString(),
      validUntil: new Date(Date.now() + 30 * 60000).toISOString(),
      qrToken: '0123456789abcdef'
    }])

    const wrapper = mount(TicketsView, { global })
    await flushPromises()

    expect(wrapper.get('.active-ticket').text()).toContain('01234567…cdef')
    const payLink = () => wrapper.findAllComponents(RouterLinkStub)[0]!.props('to')
    expect(payLink()).toEqual({ path: '/tickets/checkout', query: { type: 'single' } })

    await wrapper.get('input[value="weekly"]').setValue()
    expect(payLink()).toEqual({ path: '/tickets/checkout', query: { type: 'weekly' } })
    expect(wrapper.text()).toContain('24,00 lei')
  })

  it('keeps a ticket shown full screen when it expires, and drops it on close', async () => {
    vi.useFakeTimers()
    getMyTickets.mockResolvedValue([{
      id: 3, ticketType: 'single', priceRon: 3.5, status: 'active', qrToken: 'fedcba9876543210',
      purchasedAt: new Date().toISOString(), validFrom: new Date().toISOString(),
      validUntil: new Date(Date.now() + 5_000).toISOString()
    }])
    const wrapper = mount(TicketsView, { global, attachTo: document.body })
    await flushPromises()
    await wrapper.get('.active-ticket .active-show').trigger('click')

    await vi.advanceTimersByTimeAsync(10_000)
    expect(document.body.querySelector('.full-ticket')).not.toBeNull()

    window.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', cancelable: true }))
    await flushPromises()
    expect(document.body.querySelector('.full-ticket')).toBeNull()
    expect(wrapper.find('.active-ticket').exists()).toBe(false)
    wrapper.unmount()
    vi.useRealTimers()
  })
})

describe('checkout', () => {
  it('announces the approved payment without the ticking countdown', async () => {
    purchase.mockResolvedValue({
      id: 2, ticketType: 'single', priceRon: 3.5, status: 'active', qrToken: '0123456789abcdef',
      purchasedAt: new Date().toISOString(), validFrom: new Date().toISOString(),
      validUntil: new Date(Date.now() + 3_600_000).toISOString()
    })
    const wrapper = mount(TicketCheckoutView, { global })
    await wrapper.findAll('button').find(b => b.classes('btn-primary'))!.trigger('click')
    wrapper.getComponent(CardInputForm).vm.$emit('update', { data: {}, valid: true })
    await flushPromises()
    await wrapper.findAll('button').find(b => b.classes('btn-primary'))!.trigger('click')
    await flushPromises()

    const announced = wrapper.findAll('[role="status"]').find(node => node.text().includes(t('paymentApproved')))!
    expect(announced.exists()).toBe(true)
    expect(announced.find('.active-ticket').exists()).toBe(false)
    expect(announced.find('.summary').exists()).toBe(false)
    wrapper.unmount()
  })
})
