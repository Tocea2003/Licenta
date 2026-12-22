import { describe, it, expect } from 'vitest'
import { mount } from '@vue/test-utils'
import BunchingEventsList from '@/components/dispatch/BunchingEventsList.vue'
import source from '@/components/dispatch/BunchingEventsList.vue?raw'
import type { BunchingEvent } from '@/types/dispatch'

const open: BunchingEvent = {
  id: 'e1',
  routeId: 12,
  directionId: 0,
  leaderVehicleId: 'bus-A',
  followerVehicleId: 'bus-B',
  startedAt: 1_800_000_000,
  endedAt: null,
  minRatio: 0.123,
  minDistanceM: 87.6,
  maxSeverity: 'bunched',
}
const closed: BunchingEvent = { ...open, id: 'e2', endedAt: open.startedAt + 212, maxSeverity: 'warning' }

describe('BunchingEventsList episode card', () => {
  it('renders all four metrics as separate label/value pairs', () => {
    const w = mount(BunchingEventsList, { props: { events: [open], nowUnix: open.startedAt + 212 } })
    const cells = w.findAll('.ev-meta > div')
    expect(cells).toHaveLength(4)
    for (const c of cells) {
      expect(c.findAll('dt')).toHaveLength(1)
      expect(c.findAll('dd')).toHaveLength(1)
    }
    const values = cells.map((c) => c.find('dd').text())
    expect(values[1]).toBe('3:32 min')
    expect(values[2]).toBe('88 m')
    expect(values[3]).toBe('0.12')
    expect(values[0]).toMatch(/\d{2}:\d{2}:\d{2}/)
    expect(w.find('.ev-pair').text()).toBe('bus-A → bus-B')
  })

  it('distinguishes open and closed episodes', () => {
    const w = mount(BunchingEventsList, { props: { events: [open, closed], nowUnix: open.startedAt + 300 } })
    const items = w.findAll('li.ev-item')
    expect(items).toHaveLength(2)
    expect(items[0]?.classes()).toContain('open')
    expect(items[0]?.find('.live-badge').exists()).toBe(true)
    expect(items[1]?.classes()).not.toContain('open')
    expect(items[1]?.find('.pill-warning').exists()).toBe(true)
  })

  it('shows the empty message without events', () => {
    const w = mount(BunchingEventsList, { props: { events: [] } })
    expect(w.find('.ev-empty').exists()).toBe(true)
    expect(w.find('.ev-meta').exists()).toBe(false)
  })

  // jsdom does not lay out, so the layout contract is asserted on the stylesheet itself:
  // wrapping columns instead of fixed ones, and text allowed to break instead of overlapping.
  it('styles the metrics with wrapping columns and breakable text (no fixed column count)', () => {
    const css = source.slice(source.indexOf('<style'))
    const meta = /\.ev-meta\s*\{[^}]*\}/.exec(css)?.[0] ?? ''
    expect(meta).toMatch(/repeat\(auto-fit,\s*minmax\(/)
    expect(meta).not.toMatch(/repeat\(\s*\d/)
    expect(css).toMatch(/\.ev-meta dd\s*\{[^}]*overflow-wrap:\s*anywhere/)
    expect(css).toMatch(/\.ev-head\s*\{[^}]*flex-wrap:\s*wrap/)
  })
})
