import { describe, expect, it } from 'vitest'
import { busCountKey, deriveLiveStatus, formatAge, type LiveStatusInput } from './mapStatus'

const NOW = 1_800_000_000_000
const base: LiveStatusInput = { online: true, connected: true, busCount: 3, newestAt: NOW - 2000, now: NOW, settled: true }
const status = (patch: Partial<LiveStatusInput>) => deriveLiveStatus({ ...base, ...patch })

describe('deriveLiveStatus', () => {
  it('is live with recent positions', () => {
    expect(status({})).toBe('live')
    expect(status({ newestAt: null })).toBe('live')
  })

  it('marks old but still visible positions as delayed', () => {
    expect(status({ newestAt: NOW - 60_000 })).toBe('delayed')
  })

  it('never reports days old positions as live', () => {
    expect(status({ busCount: 0, newestAt: NOW - 3 * 86_400_000 })).toBe('stale')
    expect(status({ busCount: 0, newestAt: NOW - 3 * 86_400_000, settled: false })).toBe('stale')
  })

  it('waits before reporting that there are no buses', () => {
    expect(status({ busCount: 0, newestAt: null, settled: false })).toBe('connecting')
    expect(status({ busCount: 0, newestAt: null })).toBe('empty')
    expect(status({ busCount: 0, newestAt: null, connected: false })).toBe('disconnected')
  })

  it('reports a lost connection and offline mode', () => {
    expect(status({ connected: false })).toBe('disconnected')
    expect(status({ online: false })).toBe('offline')
  })
})

describe('formatAge', () => {
  it('uses the largest fitting unit', () => {
    expect(formatAge(3 * 86_400_000, 'en')).toBe('3 days ago')
    expect(formatAge(2 * 3_600_000, 'en')).toBe('2 hours ago')
    expect(formatAge(90_000, 'en')).toBe('1 minute ago')
    expect(formatAge(-5000, 'en')).toBe('now')
    expect(formatAge(3 * 86_400_000, 'ro')).toContain('3 zile')
  })
})

describe('busCountKey', () => {
  it('follows the plural rules', () => {
    expect(busCountKey(1, 'ro')).toBe('mapBusesOne')
    expect(busCountKey(5, 'ro')).toBe('mapBusesFew')
    expect(busCountKey(25, 'ro')).toBe('mapBusesOther')
    expect(busCountKey(25, 'en')).toBe('mapBusesFew')
  })
})
