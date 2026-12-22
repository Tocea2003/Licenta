import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import HeadwayTable from '@/components/dispatch/HeadwayTable.vue'
import type { HeadwaySample, HeadwayStats } from '@/types/dispatch'

const sample = (over: Partial<HeadwaySample> = {}): HeadwaySample => ({
  leaderVehicleId: 'A',
  followerVehicleId: 'B',
  leaderTripId: null,
  followerTripId: null,
  distanceHeadwayM: 400,
  timeHeadwaySec: null,
  scheduledHeadwaySec: 600,
  ratio: null,
  severity: 'none',
  ...over,
})
const nullStats: HeadwayStats = { count: 2, meanHeadwaySec: null, cv: null, meanWaitSec: null }

describe('HeadwayTable stats', () => {
  it('falls back to distance headway with a hint when no time headway exists', () => {
    const w = mount(HeadwayTable, {
      props: { samples: [sample({ distanceHeadwayM: 100 }), sample({ followerVehicleId: 'C', distanceHeadwayM: 300 })], stats: nullStats },
    })
    expect(w.find('[data-stats="time"]').exists()).toBe(false)
    const tiles = w.findAll('[data-stats="distance"] .stat')
    expect(tiles).toHaveLength(2)
    expect(tiles[0]?.find('dd').text()).toBe('200 m')
    expect(tiles[0]?.find('dt').text().toLowerCase()).toContain('distanță')
    expect(tiles[1]?.find('dd').text()).toBe('0.50')
    expect(w.find('[data-testid="hw-hint"]').text()).toContain('traiectorii suficiente')
    // no bare dashes among the stat tiles
    expect(w.findAll('.stat dd').some((d) => d.text() === '—')).toBe(false)
  })

  it('shows the hint and a single distance tile for one pair', () => {
    const w = mount(HeadwayTable, { props: { samples: [sample()], stats: null } })
    expect(w.findAll('[data-stats="distance"] .stat')).toHaveLength(1)
    expect(w.find('[data-testid="hw-hint"]').exists()).toBe(true)
  })

  it('uses the time statistics and no hint when they exist', () => {
    const w = mount(HeadwayTable, {
      props: { samples: [sample({ timeHeadwaySec: 300 })], stats: { count: 1, meanHeadwaySec: 300, cv: 0.2, meanWaitSec: 170 } },
    })
    const values = w.findAll('[data-stats="time"] dd').map((d) => d.text())
    expect(values).toEqual(['5:00 min', '0.20', '2:50 min'])
    expect(w.find('[data-testid="hw-hint"]').exists()).toBe(false)
    expect(w.find('[data-stats="distance"]').exists()).toBe(false)
  })

  it('shows only the empty message without pairs', () => {
    const w = mount(HeadwayTable, { props: { samples: [], stats: nullStats } })
    expect(w.find('.hw-empty').exists()).toBe(true)
    expect(w.find('.stat').exists()).toBe(false)
    expect(w.find('[data-testid="hw-hint"]').exists()).toBe(false)
  })
})
