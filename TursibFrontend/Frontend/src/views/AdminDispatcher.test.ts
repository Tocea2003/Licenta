import { describe, it, expect, vi, beforeEach } from 'vitest'
import { flushPromises, mount } from '@vue/test-utils'

vi.mock('@microsoft/signalr', async () => (await import('@/test-utils/fakeSignalR')).signalRModule)
vi.mock('vue-router', () => ({ useRoute: () => ({ query: {} }) }))
vi.mock('@/services/dispatchService', () => {
  const traj = {
    routeId: 1,
    directionId: 0,
    serviceDate: '2026-06-15',
    shapeLengthM: 1000,
    stops: [
      { stopId: 1, name: 'A', distanceAlongM: 0 },
      { stopId: 2, name: 'B', distanceAlongM: 1000 },
    ],
    scheduled: [{ tripId: 's', points: [{ serviceSec: 0, distanceAlongM: 0 }, { serviceSec: 86000, distanceAlongM: 1000 }] }],
    vehicles: [],
  }
  return {
    dispatchService: {
      getRoutes: vi.fn().mockResolvedValue([{ id: 1, routeNumber: '12', name: 'Test' }]),
      getTrajectories: vi.fn().mockResolvedValue({ state: 'ok', data: traj }),
      getHeadways: vi.fn().mockResolvedValue({ state: 'ok', data: { routeId: 1, directionId: 0, asOf: '', samples: [], stats: { count: 0, meanHeadwaySec: null, cv: null, meanWaitSec: null } } }),
      getBunchingEvents: vi.fn().mockResolvedValue({ state: 'ok', data: [] }),
      getWhatIfLine: vi.fn().mockResolvedValue({ state: 'missing' }),
      getControlAdvice: vi.fn().mockResolvedValue({ state: 'ok', data: { enabled: false, policy: null, advice: [] } }),
    },
  }
})

import AdminDispatcher from '@/views/AdminDispatcher.vue'
import MareyChart from '@/components/dispatch/MareyChart.vue'

describe('AdminDispatcher time window control', () => {
  beforeEach(() => vi.clearAllMocks())

  it('offers 30/60/90/120 min, defaults to 90 and forwards the choice to the chart', async () => {
    const w = mount(AdminDispatcher)
    await flushPromises()
    const buttons = w.findAll('button[data-window]')
    expect(buttons.map((b) => b.attributes('data-window'))).toEqual(['30', '60', '90', '120'])
    expect(buttons.map((b) => b.text())).toEqual(['30 min', '60 min', '90 min', '120 min'])
    expect(w.findComponent(MareyChart).props('windowMin')).toBe(90)
    expect(buttons[2]?.attributes('aria-pressed')).toBe('true')

    await buttons[0]!.trigger('click')
    expect(w.findComponent(MareyChart).props('windowMin')).toBe(30)
    expect(w.findAll('button[data-window]')[0]?.attributes('aria-pressed')).toBe('true')
    expect(w.findAll('button[data-window]')[2]?.attributes('aria-pressed')).toBe('false')
    w.unmount()
  })
})
