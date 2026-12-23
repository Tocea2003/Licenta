import { describe, it, expect } from 'vitest'
import { cycleSnap, sheetHeights, snapAfterDrag, stepSnap } from '@/utils/sheetSnap'

const heights = sheetHeights(768)

describe('sheet snaps', () => {
  it('follows the board heights and leaves room for the search bar', () => {
    expect(heights).toEqual({ collapsed: 96, half: 340, full: 692 })
  })

  it('never exceeds the available space', () => {
    expect(sheetHeights(300)).toEqual({ collapsed: 96, half: 224, full: 224 })
  })

  it('settles on the nearest snap after a slow drag', () => {
    expect(snapAfterDrag(150, 0, heights)).toBe('collapsed')
    expect(snapAfterDrag(400, 0.1, heights)).toBe('half')
    expect(snapAfterDrag(600, -0.1, heights)).toBe('full')
  })

  it('follows the direction of a flick', () => {
    expect(snapAfterDrag(360, 1, heights)).toBe('full')
    expect(snapAfterDrag(320, -1, heights)).toBe('collapsed')
  })

  it('steps and cycles', () => {
    expect(stepSnap('full', 1)).toBe('full')
    expect(stepSnap('half', -1)).toBe('collapsed')
    expect([cycleSnap('collapsed'), cycleSnap('half'), cycleSnap('full')]).toEqual(['half', 'full', 'collapsed'])
  })
})
