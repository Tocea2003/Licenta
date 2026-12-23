import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import ControlAdviceList from '@/components/dispatch/ControlAdviceList.vue'
import type { HoldAdvice } from '@/types/dispatch'

const sent: HoldAdvice = {
  id: 'a1', routeId: 1, directionId: 0, vehicleId: 'route_1_bus_1', tripId: 'T2', stopId: 701, stopName: 'Gara',
  holdSec: 74, forwardHeadwaySec: 70, scheduledHeadwaySec: 180, policy: 'threshold',
  issuedAt: 1_800_000_000, expiresAt: 1_800_000_180, state: 'sent', stateAt: 1_800_000_000, reason: null,
}

const render = (advice: HoldAdvice[], enabled = true) =>
  mount(ControlAdviceList, { props: { enabled, policy: enabled ? 'threshold(alpha=0.8,max=120s)' : null, advice } })

describe('ControlAdviceList', () => {
  it('shows each advice with its vehicle, action, headways and state', () => {
    const w = render([sent, { ...sent, id: 'a2', state: 'applied' }, { ...sent, id: 'a3', state: 'expired', reason: 'timeout' }])
    const items = w.findAll('.advice-item')

    expect(items.map((i) => i.classes().filter((c) => c !== 'advice-item'))).toEqual([['sent'], ['applied'], ['expired']])
    expect(items[0]?.find('.advice-action').text()).toContain('74')
    expect(items[0]?.find('.advice-action').text()).toContain('Gara')
    expect(items[0]?.text()).toContain('1:10 min')
    expect(items[0]?.text()).toContain('3:00 min')
    expect(items[0]?.findAll('.advice-meta > div')).toHaveLength(3)
    expect(items[2]?.findAll('.advice-meta > div')).toHaveLength(4)
    // chei de traducere rezolvate, nu afișate ca atare
    expect(w.text()).not.toMatch(/ctrl[A-Z]/)
    expect(w.find('.advice-policy').text()).toContain('threshold(alpha=0.8,max=120s)')
  })

  it('says that control is off', () => {
    const w = render([], false)
    expect(w.find('.advice-off').exists()).toBe(true)
    expect(w.findAll('.advice-empty')).toHaveLength(1)
    expect(w.find('.advice-list').exists()).toBe(false)
  })

  it('says when there is no advice yet', () => {
    const w = render([])
    expect(w.find('.advice-off').exists()).toBe(false)
    expect(w.find('.advice-empty').exists()).toBe(true)
  })
})
