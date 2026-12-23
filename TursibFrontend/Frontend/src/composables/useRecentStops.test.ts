import { beforeEach, describe, expect, it } from 'vitest'
import { MAX_RECENT_STOPS, RECENT_STOPS_KEY, useRecentStops } from '@/composables/useRecentStops'

describe('useRecentStops', () => {
  beforeEach(() => localStorage.clear())

  it('keeps the newest first, without duplicates, up to the limit', () => {
    const { recentStops, remember } = useRecentStops()
    for (let id = 1; id <= MAX_RECENT_STOPS + 2; id++) remember({ id, name: `S${id}` })
    remember({ id: 5, name: 'S5' })

    expect(recentStops.value).toHaveLength(MAX_RECENT_STOPS)
    expect(recentStops.value.map(stop => stop.id).slice(0, 2)).toEqual([5, MAX_RECENT_STOPS + 2])
    expect(new Set(recentStops.value.map(stop => stop.id)).size).toBe(MAX_RECENT_STOPS)
  })

  it('ignores a damaged saved value', () => {
    localStorage.setItem(RECENT_STOPS_KEY, '{"not":"a list"}')
    expect(useRecentStops().recentStops.value).toEqual([])

    localStorage.setItem(RECENT_STOPS_KEY, '[null, {"id":1,"name":"Gara"}]')
    expect(useRecentStops().recentStops.value).toEqual([{ id: 1, name: 'Gara' }])
  })
})
