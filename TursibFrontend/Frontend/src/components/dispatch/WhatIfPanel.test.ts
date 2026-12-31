import { beforeEach, describe, expect, it, vi } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'
import WhatIfPanel from '@/components/dispatch/WhatIfPanel.vue'
import { dispatchService } from '@/services/dispatchService'
import type { WhatIfOutcome, WhatIfResult } from '@/types/dispatch'

vi.mock('@/services/dispatchService', () => ({ dispatchService: { getWhatIfLine: vi.fn(), runWhatIf: vi.fn() } }))
const service = vi.mocked(dispatchService)

const m = (mean: number, ci95 = 0) => ({ mean, ci95 })
const outcome = (trips: number, wait: number): WhatIfOutcome => ({
  trips, peakBuses: 4, vehicleKm: 193.7, waitSec: m(wait), tripTimeSec: m(1900), headwayCv: m(0.56), bunchingEpisodes: m(8),
})
const answer: WhatIfResult = {
  date: '2026-12-30', seeds: 30, today: outcome(18, 404), changed: outcome(23, 300),
  deltaWaitSec: m(-104, 17), deltaTripTimeSec: m(-55, 23), deltaHeadwayCv: m(-0.08, 0.05), deltaBunchingEpisodes: m(0.9, 3),
  closedStops: [{ id: 2, name: 'CEC', passengersPerHour: 21, walkM: 406 }],
}
const stops = ['A', 'B', 'C', 'D', 'E'].map((name, i) => ({ id: i + 1, name }))

const render = async () => {
  const w = mount(WhatIfPanel, { props: { routeId: 1, directionId: 0 } })
  await flushPromises()
  return w
}

describe('WhatIfPanel', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    service.getWhatIfLine.mockResolvedValue({ state: 'ok', data: { date: '2026-12-30', stops } })
    service.runWhatIf.mockResolvedValue({ state: 'ok', data: answer })
  })

  it('sends a new headway in seconds and shows both sides with the difference', async () => {
    const w = await render()
    await w.find('input[name=headway]').setValue('8')
    await w.find('form').trigger('submit')
    await flushPromises()

    expect(service.runWhatIf).toHaveBeenCalledWith({ routeId: 1, directionId: 0, from: '07:00', to: '10:00', headwaySec: 480 })
    expect(w.findAll('tbody tr')[0]?.findAll('td').map((c) => c.text())).toEqual(['6.7', '5.0', '−1.7 ± 0.3'])
    expect(w.find('.closed').text()).toContain('CEC')
    expect(w.text()).not.toMatch(/whatIf[A-Z]/)
  })

  it('closes a street between two stops, never the ends of the line', async () => {
    const w = await render()
    expect(w.findAll('select[name=close-from] option').map((o) => o.text()).slice(1)).toEqual(['B', 'C', 'D'])
    await w.find('select[name=close-from]').setValue('2')
    expect(w.findAll('select[name=close-to] option').map((o) => o.text())).toEqual(['C', 'D'])
    await w.find('select[name=close-to]').setValue('3')
    await w.find('form').trigger('submit')
    expect(service.runWhatIf).toHaveBeenCalledWith(expect.objectContaining({ closedFromStopId: 3, closedToStopId: 4, detourSec: 180 }))
  })

  it('asks for a change before calling the server', async () => {
    const w = await render()
    await w.find('form').trigger('submit')
    expect(service.runWhatIf).not.toHaveBeenCalled()
    expect(w.find('[role=alert]').exists()).toBe(true)
  })

  it('shows the reason of a refused request and a line without service', async () => {
    service.runWhatIf.mockResolvedValue({ state: 'error', message: 'There is no room' })
    const w = await render()
    await w.find('input[name=extra]').setValue('30')
    await w.find('form').trigger('submit')
    await flushPromises()
    expect(w.find('[role=alert]').text()).toContain('There is no room')

    service.getWhatIfLine.mockResolvedValue({ state: 'missing' })
    await w.setProps({ directionId: 1 })
    await flushPromises()
    expect(w.find('.no-service').exists()).toBe(true)
    expect(w.find('form').exists()).toBe(false)
  })

  it('ignores the answer for a line that is no longer selected', async () => {
    let finish: (r: { state: 'ok'; data: WhatIfResult }) => void = () => {}
    service.runWhatIf.mockReturnValue(new Promise((resolve) => (finish = resolve)))
    const w = await render()
    await w.find('input[name=extra]').setValue('2')
    await w.find('form').trigger('submit')
    await w.setProps({ routeId: 2 })
    finish({ state: 'ok', data: answer })
    await flushPromises()
    expect(w.find('table').exists()).toBe(false)
  })
})
