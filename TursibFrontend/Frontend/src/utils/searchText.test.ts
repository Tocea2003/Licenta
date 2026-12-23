import { describe, expect, it } from 'vitest'
import { normalizeSearch, searchByName } from './searchText'

const stations = [{ name: 'Gara Piața' }, { name: 'Piața Unirii' }, { name: 'Dumbrăvii' }]

describe('searchByName', () => {
  it('ignores diacritics and case', () => {
    expect(normalizeSearch('  ȘȚĂÎÂ ')).toBe('staia')
    expect(searchByName(stations, 'dumbravii').map(s => s.name)).toEqual(['Dumbrăvii'])
  })

  it('puts prefix matches first', () => {
    expect(searchByName(stations, 'piata').map(s => s.name)).toEqual(['Piața Unirii', 'Gara Piața'])
  })

  it('returns nothing for an empty query and honours the limit', () => {
    expect(searchByName(stations, '  ')).toEqual([])
    expect(searchByName(stations, 'a', 1)).toHaveLength(1)
  })
})
