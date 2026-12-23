import { describe, expect, it } from 'vitest'
import { aboveSheetShiftPx, routeFitPadding, sheetCoverPx } from './phoneLayout'

describe('phone layout', () => {
  it('counts a fully open sheet like a half open one', () => {
    expect([sheetCoverPx('collapsed'), sheetCoverPx('half'), sheetCoverPx('full')]).toEqual([96, 340, 340])
  })

  it('shifts the camera by half of what the bottom covers beyond the top', () => {
    expect(aboveSheetShiftPx('collapsed')).toBe(23)
    expect(aboveSheetShiftPx('half')).toBe(145)
  })

  it('leaves more room for the route on a phone', () => {
    expect(routeFitPadding(true)).toEqual({ topLeft: [32, 190], bottomRight: [32, 196] })
    expect(routeFitPadding(false)).toEqual({ topLeft: [48, 64], bottomRight: [88, 112] })
  })
})
