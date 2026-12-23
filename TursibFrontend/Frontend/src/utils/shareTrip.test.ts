import { describe, expect, it } from 'vitest'
import { tripShareText, type SharedTrip } from '@/utils/shareTrip'
import { wallClockFrom } from '@/utils/tripPlan'

const at = (time: string) => wallClockFrom('2026-12-23', time)!
const trip: SharedTrip = {
  originName: 'Locația mea',
  destName: 'Hornbach',
  departureAt: at('20:52'),
  arrivalAt: at('21:18'),
  estimated: false,
  boardingStation: { name: 'A. Șaguna' },
  fromMyLocation: true,
  legs: [
    { type: 'walk', minutes: 4, fromName: 'Locația mea', toName: 'A. Șaguna' },
    { type: 'bus', minutes: 22, fromName: 'A. Șaguna', toName: 'Hornbach', routeNumber: '1', start: at('20:56') }
  ]
}

describe('tripShareText', () => {
  it('describes the ride without naming the location of the sender', () => {
    expect(tripShareText(trip, { line: 'Linia', estimated: 'estimat' })).toBe(
      'Tursib: A. Șaguna → Hornbach\n20:52 – 21:18 (26 min)\nLinia 1: 20:56 A. Șaguna → Hornbach')
  })

  it('does not name the location of the sender as the destination either', () => {
    const back = {
      ...trip, originName: 'Hornbach', destName: 'Locația mea', fromMyLocation: false,
      toMyLocation: true, alightingStation: { name: 'Gara' }
    }
    expect(tripShareText(back, { line: 'Linia', estimated: 'estimat' })).toContain('Tursib: Hornbach → Gara\n')
  })

  it('marks another day and estimated times', () => {
    const text = tripShareText({ ...trip, estimated: true, fromMyLocation: false, originName: 'Gara' },
      { line: 'Linia', estimated: 'estimat', day: '25.12' })

    expect(text).toContain('Gara → Hornbach')
    expect(text).toContain('· 25.12, estimat')
  })
})
