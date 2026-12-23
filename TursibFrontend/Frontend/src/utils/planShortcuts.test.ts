import { describe, expect, it } from 'vitest'
import { planShortcuts } from '@/utils/planShortcuts'

const recent = (name: string, lat: number, type: 'station' | 'address' | 'route' = 'station') =>
  ({ type, result: { name, lat, lon: 24.1 } })

describe('planShortcuts', () => {
  it('lists home and work before the recent places', () => {
    const list = planShortcuts({
      home: { name: 'Acasă', lat: 45.7, lon: 24.1 },
      work: { name: 'Serviciu', lat: 45.71, lon: 24.1 },
      recents: [recent('Gara', 45.8)],
      picked: []
    })

    expect(list.map(item => item.kind)).toEqual(['home', 'work', 'recent'])
  })

  it('skips places already picked, saved twice or without coordinates', () => {
    const list = planShortcuts({
      home: { name: 'Acasă', lat: 45.7, lon: 24.1 },
      recents: [
        recent('Gara', 45.8),
        recent('Langa casa', 45.70001),
        recent('Linia 1', 45.9, 'route'),
        { type: 'address', result: { name: 'Fără coordonate' } },
        recent('Strada Lungă, 4, Sibiu, România', 45.91, 'address'),
        recent('Cibin', 45.82)
      ],
      picked: [{ name: 'Gara', lat: 45.8, lon: 24.1 }],
      maxRecents: 1
    })

    expect(list.map(item => item.label)).toEqual(['Acasă', 'Strada Lungă, 4'])
    expect(list[1]!.place.name).toBe('Strada Lungă, 4, Sibiu, România')
  })
})
