import { describe, expect, it } from 'vitest'
import { escapeHtml, formatEta, occupancyLevel, upcomingStops } from './busPopup'

const stops = [1, 2, 3, 4].map(id => ({ id, name: `S${id}` }))

describe('upcomingStops', () => {
  it('follows the list on the outbound run and reverses it on the way back', () => {
    expect(upcomingStops(stops, 2, 0)).toEqual({ names: ['S3', 'S4'], destination: 'S4' })
    expect(upcomingStops(stops, 2, 1)).toEqual({ names: ['S1'], destination: 'S1' })
  })

  it('shows nothing when the next stop is not on the list', () => {
    expect(upcomingStops(stops, 99, 0)).toEqual({ names: [] })
  })
})

describe('helpers', () => {
  it('escapes feed text', () => {
    expect(escapeHtml('<b a="1">&</b>')).toBe('&lt;b a=&quot;1&quot;&gt;&amp;&lt;/b&gt;')
  })

  it('formats ETA and occupancy levels', () => {
    expect([formatEta(undefined), formatEta(20), formatEta(150)]).toEqual(['', '<1 min', '3 min'])
    expect([undefined, 0, 50, 90].map(occupancyLevel)).toEqual(['unknown', 'low', 'medium', 'high'])
  })
})
