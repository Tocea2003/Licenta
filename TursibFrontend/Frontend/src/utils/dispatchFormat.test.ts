import { describe, it, expect } from 'vitest'
import { distanceHeadwayStats, eventDurationSec, formatMinutes } from '@/utils/dispatchFormat'

describe('dispatchFormat', () => {
  it('formats minutes and handles null', () => {
    expect(formatMinutes(125)).toBe('2:05 min')
    expect(formatMinutes(null)).toBe('—')
    expect(formatMinutes(undefined)).toBe('—')
  })

  it('measures open episodes up to now', () => {
    expect(eventDurationSec(100, null, 400)).toBe(300)
    expect(eventDurationSec(100, 250, 400)).toBe(150)
    expect(eventDurationSec(100, undefined, 400)).toBe(300)
  })
})

describe('distanceHeadwayStats', () => {
  it('returns null without usable samples', () => {
    expect(distanceHeadwayStats([])).toBeNull()
    expect(distanceHeadwayStats([{ distanceHeadwayM: Number.NaN }])).toBeNull()
  })
  it('gives the mean and no CV for a single sample', () => {
    expect(distanceHeadwayStats([{ distanceHeadwayM: 300 }])).toEqual({ count: 1, meanM: 300, cv: null })
  })
  it('computes mean and coefficient of variation', () => {
    const r = distanceHeadwayStats([{ distanceHeadwayM: 100 }, { distanceHeadwayM: 300 }])!
    expect(r.meanM).toBe(200)
    expect(r.cv).toBeCloseTo(0.5, 5) // sigma 100 / mean 200
  })
})
