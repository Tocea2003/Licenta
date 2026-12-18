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
})
