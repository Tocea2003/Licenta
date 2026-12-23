import { describe, expect, it } from 'vitest'
import { mapStatusText, type StatusTextInput } from './mapStatusText'

const t: StatusTextInput['t'] = (key, _fallback, params) => (params ? `${key} ${Object.values(params).join(' ')}` : key)
const input = (extra: Partial<StatusTextInput> = {}): StatusTextInput => ({
  status: 'live',
  buses: [{ routeId: 1 }, { routeId: 1 }, { routeId: 2 }],
  latestPositionAt: 10_000,
  now: 70_000,
  secondNow: 12_000,
  selectedRouteId: null,
  routeNumbers: { 1: '11' },
  language: 'ro',
  t,
  ...extra,
})

describe('mapStatusText', () => {
  it('counts all buses and says how fresh the data is', () => {
    const { title, detail } = mapStatusText(input())
    expect(title).toBe('mapStatusLive')
    expect(detail.split(' · ')).toHaveLength(2)
    expect(detail).toContain('3')
  })

  it('counts only the chosen line', () => {
    expect(mapStatusText(input({ selectedRouteId: 1 })).detail).toContain('mapOnLine 11')
    expect(mapStatusText(input({ selectedRouteId: 7 })).detail).toContain('mapNoneOnLine 7')
  })

  it('shows the age of the last position when delayed or stale', () => {
    for (const status of ['delayed', 'stale'] as const) {
      expect(mapStatusText(input({ status })).detail).toContain('mapLastPosition')
    }
    expect(mapStatusText(input({ status: 'stale', latestPositionAt: null })).detail).toBe('')
  })

  it('explains the other states', () => {
    expect(mapStatusText(input({ status: 'offline' }))).toEqual({ title: 'mapStatusOffline', detail: 'mapStatusOfflineDetail' })
    expect(mapStatusText(input({ status: 'connecting' }))).toEqual({ title: 'mapStatusConnecting', detail: '' })
  })
})
