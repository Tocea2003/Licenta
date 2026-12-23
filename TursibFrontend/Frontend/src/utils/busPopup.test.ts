import { describe, expect, it } from 'vitest'
import { busPopupHtml, formatEta, occupancyLevel, upcomingStops, type BusPopupModel } from './busPopup'

const stops = [1, 2, 3, 4].map(id => ({ id, name: `S${id}` }))

const model: BusPopupModel = {
  color: '#123456', line: '5', routeName: '<b>Gara</b>', directionLabel: 'spre S4', nextLabel: 'Urmează',
  nextName: 'S2', eta: '3 min', upcoming: ['S3'], statusLabel: 'În tranzit', statusTone: 'neutral',
  speedLabel: '20 km/h', occupancyLabel: 'Ocupare', occupancyLevel: 'low', occupancy: 140, delayed: true,
  updatedLabel: 'Actualizat acum 1 minut'
}

describe('upcomingStops', () => {
  it('follows the list on the outbound run and reverses it on the way back', () => {
    expect(upcomingStops(stops, 2, 0)).toEqual({ names: ['S3', 'S4'], destination: 'S4' })
    expect(upcomingStops(stops, 2, 1)).toEqual({ names: ['S1'], destination: 'S1' })
  })

  it('shows nothing when the next stop is not on the list', () => {
    expect(upcomingStops(stops, 99, 0)).toEqual({ names: [] })
  })
})

describe('busPopupHtml', () => {
  it('escapes feed text and clamps the occupancy bar', () => {
    const html = busPopupHtml(model)
    expect(html).toContain('&lt;b&gt;Gara&lt;/b&gt;')
    expect(html).toContain('width:100%')
    expect(html).toContain('is-delayed')
  })

  it('omits the next stop block and the bar when unknown', () => {
    const html = busPopupHtml({ ...model, nextName: undefined, upcoming: [], occupancy: null })
    expect(html).not.toContain('bus-popup__next')
    expect(html).not.toContain('bus-popup__bar')
  })
})

describe('helpers', () => {
  it('formats ETA and occupancy levels', () => {
    expect([formatEta(undefined), formatEta(20), formatEta(150)]).toEqual(['', '<1 min', '3 min'])
    expect([undefined, 0, 50, 90].map(occupancyLevel)).toEqual(['unknown', 'low', 'medium', 'high'])
  })
})
