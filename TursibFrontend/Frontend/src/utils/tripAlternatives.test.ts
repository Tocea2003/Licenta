import { describe, expect, it } from 'vitest'
import {
  estimateAlternatives,
  historyEntry,
  rankServerAlternatives,
  withWalkOption,
  type Alternative,
} from './tripAlternatives'

const stop = (id: number) => ({ id, name: `S${id}`, latitude: 45.8, longitude: 24.1 })
const route = (id: number) => ({ id, routeNumber: String(id), name: `Linia ${id}`, color: '#000' })
const option = (totalDuration: number, extra: Partial<Alternative> = {}) =>
  ({ routeType: 'direct', totalDuration, segments: [], ...extra }) as Alternative

const near = { lat: 45.8, lon: 24.1 }
const walkable = { lat: 45.81, lon: 24.1 } // ~1,1 km
const far = { lat: 45.9, lon: 24.1 } // ~11 km

describe('rankServerAlternatives', () => {
  it('keeps the three fastest and labels them', () => {
    const ranked = rankServerAlternatives(
      [option(40), option(10), option(30, { routeType: 'transfer' }), option(20)],
      { fastest: 'F', noTransfer: 'N' },
    )
    expect(ranked.map(r => [r.totalDuration, r.routeRank, r.routeCategory])).toEqual([
      [10, 1, 'F'], [20, 2, 'N'], [30, 3, ''],
    ])
  })

  it('keeps the rank and category the server sent', () => {
    const [only] = rankServerAlternatives([option(5, { routeRank: 7, routeCategory: 'x' })], { fastest: 'F', noTransfer: 'N' })
    expect(only).toMatchObject({ routeRank: 7, routeCategory: 'x' })
  })
})

describe('estimateAlternatives', () => {
  it('finds nothing when no line serves both ends', () => {
    expect(estimateAlternatives(1, 9, [route(1)], new Map([[1, [stop(1), stop(2)]]]))).toEqual([])
  })

  it('counts three minutes per stop, in either direction', () => {
    const [direct] = estimateAlternatives(3, 1, [route(1)], new Map([[1, [stop(1), stop(2), stop(3)]]]))
    expect(direct).toMatchObject({ routeType: 'direct', totalDuration: 6, routeCategory: 'fastest', routeRank: 1 })
  })

  it('offers at most two transfers', () => {
    const lines = new Map([
      [1, [stop(1), stop(2)]], [2, [stop(2), stop(3)]],
      [3, [stop(1), stop(4)]], [4, [stop(4), stop(3)]],
      [5, [stop(1), stop(5)]], [6, [stop(5), stop(3)]],
    ])
    const found = estimateAlternatives(1, 3, [1, 2, 3, 4, 5, 6].map(route), lines)
    expect(found.map(r => r.routeNumber)).toEqual(['1 → 2', '3 → 4'])
    expect(found[0]!.segments.map(s => s.type)).toEqual(['bus', 'transfer', 'bus'])
    expect(found[0]!.totalDuration).toBe(11)
  })
})

describe('withWalkOption', () => {
  it('always offers walking when there is no bus', () => {
    const [only] = withWalkOption([], near, far, 'Walk')
    expect(only).toMatchObject({ routeType: 'walk-only', routeRank: 1, routeCategory: 'Walk' })
  })

  it('puts walking first when it is not slower than the bus', () => {
    const all = withWalkOption([option(60)], near, walkable, 'Walk')
    expect(all.map(r => [r.routeType, r.routeRank])).toEqual([['walk-only', 1], ['direct', 2]])
  })

  it('puts a short walk last when the bus is faster', () => {
    const all = withWalkOption([option(2)], near, walkable, 'Walk')
    expect(all.map(r => [r.routeType, r.routeCategory ?? ''])).toEqual([['direct', ''], ['walk-only', '']])
  })

  it('leaves out a long walk that is slower than the bus', () => {
    expect(withWalkOption([option(20)], near, far, 'Walk').map(r => r.routeType)).toEqual(['direct'])
  })
})

describe('historyEntry', () => {
  it('records the lines and the first transfer stop', () => {
    const chosen = option(25, {
      segments: [
        { type: 'bus', routeNumber: '1', duration: 5, endStation: stop(2) },
        { type: 'transfer', duration: 5 },
        { type: 'bus', routeNumber: '2', duration: 5 },
      ],
    })
    expect(historyEntry(chosen, near, { ...far, name: 'Acolo' }, 'Aici')).toEqual({
      startLocation: 'Aici',
      endLocation: 'Acolo',
      startCoords: near,
      endCoords: far,
      routeType: 'transfer',
      routeDetails: { busLines: ['1', '2'], totalDuration: 25, totalStations: 0, transferStation: 'S2' },
    })
  })
})
