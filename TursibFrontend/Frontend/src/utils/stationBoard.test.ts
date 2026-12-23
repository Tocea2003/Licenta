import { describe, expect, it } from 'vitest'
import { fullTimetable, headsignFor, liveArrivals, mainDestinations, upcomingDepartures } from './stationBoard'
import type { StationScheduleEntry } from '@/services/apiService'
import type { BusLocation } from '@/types/bus'

const entry = (departureTime: string, over: Partial<StationScheduleEntry> = {}): StationScheduleEntry => ({
  routeId: 1,
  routeNumber: '1',
  routeName: 'Linia 1',
  direction: 'Hornbach',
  directionId: 0,
  arrivalTime: departureTime,
  departureTime,
  ...over
})

const label = (directionId: number) => (directionId === 0 ? 'Tur' : 'Retur')
const now = new Date('2026-12-23T20:50:00+02:00')

describe('upcomingDepartures', () => {
  it('keeps the next hour, sorted, and shows identical departures once', () => {
    const departures = upcomingDepartures(
      [entry('21:10:00'), entry('20:49:00'), entry('20:51:00'), entry('21:10:00'), entry('21:51:00')],
      now,
      label
    )

    expect(departures.map(d => (d.arrivalTime - now.getTime()) / 60000)).toEqual([1, 20])
  })

  it('falls back to the direction label when the headsign is missing', () => {
    const [departure] = upcomingDepartures([entry('21:00:00', { direction: undefined, directionId: 1 })], now, label)

    expect(departure?.direction).toBe('Retur')
  })
})

describe('upcomingDepartures around midnight and the clock changes', () => {
  const minutesAway = (entries: StationScheduleEntry[], iso: string) => {
    const at = new Date(iso)
    return upcomingDepartures(entries, at, label).map(d => (d.arrivalTime - at.getTime()) / 60000)
  }
  const on = (serviceDate: string, time: string) => entry(time, { serviceDate })

  it('counts yesterday\'s trips that leave after midnight', () => {
    expect(minutesAway([on('2026-12-22', '24:10:00'), on('2026-12-23', '24:20:00')], '2026-12-23T00:05:00+02:00'))
      .toEqual([5])
  })

  it('counts tomorrow\'s first trips before midnight', () => {
    expect(minutesAway([on('2026-12-23', '24:05:00'), on('2026-12-24', '00:10:00')], '2026-12-23T23:55:00+02:00'))
      .toEqual([10, 15])
  })

  it('counts real minutes on the night the clocks go forward', () => {
    // 28 martie 2027: 03:00 devine 04:00
    expect(minutesAway([on('2027-03-27', '24:10:00')], '2027-03-28T00:05:00+02:00')).toEqual([5])
    expect(minutesAway([on('2027-03-28', '05:00:00')], '2027-03-28T04:30:00+03:00')).toEqual([30])
  })

  it('counts real minutes on the night the clocks go back', () => {
    // 25 octombrie 2026: 04:00 devine 03:00, iar 27:30 din 24 e 03:30 de vară
    expect(minutesAway([on('2026-10-24', '27:30:00')], '2026-10-25T03:00:00+03:00')).toEqual([30])
    expect(minutesAway([on('2026-10-25', '05:00:00')], '2026-10-25T04:30:00+02:00')).toEqual([30])
  })
})

describe('station destinations', () => {
  const schedule = [
    entry('06:00:00'),
    entry('07:00:00'),
    entry('06:00:00', { routeId: 2, routeNumber: '2', direction: 'Gară' }),
    entry('06:30:00', { routeId: 3, routeNumber: '3', direction: 'Cibin' }),
    entry('06:40:00', { routeId: 3, routeNumber: '3', direction: 'Depou', directionId: 1 })
  ]

  it('lists the most frequent destinations', () => {
    expect(mainDestinations(schedule)).toEqual(['Hornbach', 'Gară'])
  })

  it('names a headsign only when it is unambiguous', () => {
    expect(headsignFor(schedule, 2, 1)).toBe('Gară')
    expect(headsignFor(schedule, 3, 1)).toBe('Depou')
    expect(headsignFor(schedule, 3)).toBeNull()
    expect(headsignFor(schedule, 9)).toBeNull()
  })
})

describe('liveArrivals', () => {
  it('keeps only buses whose next stop is this station, soonest first', () => {
    const bus = (id: string, nextStationId: number, nextStationEta?: number) =>
      ({ id, nextStationId, nextStationEta }) as BusLocation

    const arrivals = liveArrivals([bus('a', 5), bus('b', 7, 10), bus('c', 5, 120), bus('d', 5, 30)], 5)

    expect(arrivals.map(b => b.id)).toEqual(['d', 'c', 'a'])
  })
})

describe('fullTimetable', () => {
  it('lists only today\'s service day, not the neighbouring trips sent for the countdowns', () => {
    const groups = fullTimetable(
      [
        entry('24:30:00', { serviceDate: '2026-12-22' }),
        entry('06:00:00', { serviceDate: '2026-12-23' }),
        entry('00:15:00', { serviceDate: '2026-12-24' })
      ],
      label,
      '2026-12-23'
    )

    expect(groups.map(g => g.times)).toEqual([['06:00']])
  })

  it('groups by line and destination, with unique times after midnight last', () => {
    const groups = fullTimetable(
      [entry('24:10:00'), entry('06:00:00'), entry('06:00:00'), entry('05:00:00', { routeNumber: '11', routeId: 11 })],
      label
    )

    expect(groups.map(g => [g.routeNumber, g.times])).toEqual([
      ['1', ['06:00', '00:10']],
      ['11', ['05:00']]
    ])
  })
})
