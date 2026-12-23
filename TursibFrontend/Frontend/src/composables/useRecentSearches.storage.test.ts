import { beforeEach, describe, expect, it, vi } from 'vitest'

/** Lista se citește o singură dată per modul, deci fiecare caz îl reîncarcă. */
const load = async (stored: string) => {
  localStorage.setItem('tursib_recent_searches', stored)
  vi.resetModules()
  const { useRecentSearches } = await import('@/composables/useRecentSearches')
  return useRecentSearches()
}

describe('useRecentSearches with a damaged saved value', () => {
  beforeEach(() => {
    localStorage.clear()
    vi.spyOn(console, 'log').mockImplementation(() => {})
  })

  it.each(['null', '{"not":"a list"}', '"text"'])('starts empty for %s', async stored => {
    expect((await load(stored)).latestSearches.value).toEqual([])
  })

  it('keeps only the entries the search box and the planner can read', async () => {
    const good = { id: 'a', query: 'Gara', type: 'station', result: { name: 'Gara' }, timestamp: 1 }
    const { latestSearches } = await load(JSON.stringify([null, { id: 'b' }, { ...good, result: null }, good]))
    expect(latestSearches.value).toEqual([good])
  })
})
