import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import MareyChart from '@/components/dispatch/MareyChart.vue'
import type { HeadwaySample, RouteTrajectories } from '@/types/dispatch'

const DAY_START = Date.UTC(2026, 5, 14, 21, 0, 0) / 1000
const now = DAY_START + 8 * 3600 + 1505

const data: RouteTrajectories = {
  routeId: 1,
  directionId: 0,
  serviceDate: '2026-06-15',
  shapeLengthM: 2000,
  stops: [
    { stopId: 1, name: 'Gara', distanceAlongM: 0 },
    { stopId: 2, name: 'Piața Mare', distanceAlongM: 1000 },
    { stopId: 3, name: 'Terminal', distanceAlongM: 2000 },
  ],
  scheduled: [
    { tripId: 's1', points: [{ serviceSec: 8 * 3600, distanceAlongM: 0 }, { serviceSec: 8 * 3600 + 1800, distanceAlongM: 2000 }] },
    { tripId: 's2', points: [{ serviceSec: 8 * 3600 + 600, distanceAlongM: 0 }, { serviceSec: 8 * 3600 + 2400, distanceAlongM: 2000 }] },
  ],
  vehicles: [
    { vehicleId: 'V1', tripId: 's1', points: [{ unixTime: DAY_START + 8 * 3600 + 1445, distanceAlongM: 900 }, { unixTime: now, distanceAlongM: 1000 }] },
    { vehicleId: 'V2', tripId: 's2', points: [{ unixTime: DAY_START + 8 * 3600 + 1445, distanceAlongM: 800 }, { unixTime: now, distanceAlongM: 950 }] },
    { vehicleId: 'V3', tripId: 's2', points: [{ unixTime: DAY_START + 8 * 3600 + 1445, distanceAlongM: 100 }, { unixTime: now, distanceAlongM: 200 }] },
  ],
}

const bunchedPair: HeadwaySample = {
  leaderVehicleId: 'V1',
  followerVehicleId: 'V2',
  leaderTripId: 's1',
  followerTripId: 's2',
  distanceHeadwayM: 50,
  timeHeadwaySec: 20,
  scheduledHeadwaySec: 600,
  ratio: 0.03,
  severity: 'bunched',
}

describe('MareyChart', () => {
  it('renders scheduled lines, actual trajectories and a grid line per stop', () => {
    const w = mount(MareyChart, { props: { data, nowUnix: now, width: 900 } })
    expect(w.findAll('path.marey-scheduled')).toHaveLength(2)
    expect(w.findAll('path.marey-actual')).toHaveLength(3)
    expect(w.findAll('line.marey-stop-line')).toHaveLength(3)
    expect(w.text()).toContain('Gara')
    expect(w.findAll('path.marey-bunched')).toHaveLength(0)
  })

  it('draws amber highlight segments only for the bunched pair', () => {
    const w = mount(MareyChart, { props: { data, nowUnix: now, width: 900, samples: [bunchedPair] } })
    const highlighted = w.findAll('g.marey-vehicle').filter((g) => g.find('path.marey-bunched').exists())
    expect(highlighted.map((g) => g.attributes('data-vehicle')).sort()).toEqual(['V1', 'V2'])
    expect(w.findAll('path.marey-bunched')).toHaveLength(2)
  })

  it('renders an empty svg frame without data', () => {
    const w = mount(MareyChart, { props: { data: null, nowUnix: now, width: 900 } })
    expect(w.findAll('path')).toHaveLength(0)
    expect(w.find('svg').attributes('role')).toBe('img')
  })

  it('draws a current-position dot per vehicle and keeps scheduled lines dashed-class only', () => {
    const w = mount(MareyChart, { props: { data, nowUnix: now, width: 900 } })
    expect(w.findAll('circle.marey-dot-current')).toHaveLength(3)
    expect(w.findAll('circle.marey-dot-single')).toHaveLength(0)
    expect(w.findAll('path.marey-scheduled')).toHaveLength(2)
    expect(w.findAll('path.marey-scheduled').every((p) => !p.classes().includes('marey-actual'))).toBe(true)
  })

  it('shows a vehicle with a single point as a visible marker', () => {
    const solo: RouteTrajectories = { ...data, vehicles: [{ vehicleId: 'S', tripId: null, points: [{ unixTime: now - 30, distanceAlongM: 500 }] }] }
    const w = mount(MareyChart, { props: { data: solo, nowUnix: now, width: 900 } })
    expect(w.findAll('path.marey-actual')).toHaveLength(0)
    const dots = w.findAll('circle.marey-dot-single')
    expect(dots).toHaveLength(1)
    expect(Number(dots[0]?.attributes('r'))).toBeGreaterThanOrEqual(5)
  })

  it('applies the window prop to the time axis', () => {
    const wide = mount(MareyChart, { props: { data, nowUnix: now, width: 900, windowMin: 120 } })
    const narrow = mount(MareyChart, { props: { data, nowUnix: now, width: 900, windowMin: 30 } })
    expect(narrow.findAll('text.marey-tick-label').length).toBeGreaterThan(0)
    // 30 min => ticks every 5 min, 120 min => every 15 min
    const labels = (c: typeof wide) => c.findAll('text.marey-tick-label').map((t) => t.text())
    const minuteStep = (l: string[]) => {
      const mins = l.map((x) => Number(x.slice(3, 5)))
      return Math.min(...mins.slice(1).map((m, i) => (m - (mins[i] ?? 0) + 60) % 60))
    }
    expect(minuteStep(labels(narrow))).toBe(5)
    expect(minuteStep(labels(wide))).toBe(15)
  })

  it('does not throw nor emit NaN for vehicles with empty or missing points', () => {
    const bad: RouteTrajectories = {
      ...data,
      vehicles: [
        { vehicleId: 'E', tripId: null, points: [] },
        { vehicleId: 'M', tripId: null, points: undefined as unknown as [] },
        ...data.vehicles,
      ],
    }
    const w = mount(MareyChart, { props: { data: bad, nowUnix: now, width: 900 } })
    expect(w.findAll('g.marey-vehicle')).toHaveLength(3)
    expect(w.find('svg').html()).not.toMatch(/NaN|Infinity|undefined/)
  })
})
