import { describe, expect, it } from 'vitest'
import { tripFitPadding, centerShift, shapeCoversStops, visibleLabels, type LabelCandidate } from './mapCamera'

describe('centerShift', () => {
  it('moves the centre towards the covered side', () => {
    expect(centerShift({ top: 100, bottom: 200, left: 0, right: 0 })).toEqual({ x: 0, y: 50 })
    expect(centerShift({ top: 0, bottom: 0, left: 40, right: 0 })).toEqual({ x: -20, y: 0 })
  })
})

describe('visibleLabels', () => {
  const stop = (id: number, x: number, y: number, important = false): LabelCandidate =>
    ({ id, x, y, text: 'Piața Mare', important })
  const stops = [stop(1, 0, 0, true), stop(2, 20, 5), stop(3, 0, 100), stop(4, 300, 100, true)]

  it('shows nothing when zoomed out and only the termini at mid zoom', () => {
    expect(visibleLabels(stops, 12).size).toBe(0)
    expect([...visibleLabels(stops, 14)].sort()).toEqual([1, 4])
  })

  it('drops overlapping labels, keeping the termini', () => {
    expect([...visibleLabels(stops, 16)].sort()).toEqual([1, 3, 4])
  })
})

describe('shapeCoversStops', () => {
  const shape = [{ latitude: 45.79, longitude: 24.15 }, { latitude: 45.8, longitude: 24.15 }]

  it('accepts stops beside the line, even far from its vertices', () => {
    expect(shapeCoversStops(shape, [{ latitude: 45.795, longitude: 24.1505 }])).toBe(true)
  })

  it('rejects a shape that misses a stop', () => {
    expect(shapeCoversStops(shape, [{ latitude: 45.795, longitude: 24.16 }])).toBe(false)
    expect(shapeCoversStops([], [])).toBe(false)
  })
})

describe('tripFitPadding', () => {
  it('leaves room for the trip panel on the left on desktop', () => {
    const { paddingTopLeft, paddingBottomRight } = tripFitPadding(1100, 700, false)
    expect(paddingTopLeft[0]).toBeGreaterThanOrEqual(432)
    expect(paddingBottomRight[1]).toBeLessThan(100)
  })

  it('keeps some map visible in a narrow window', () => {
    expect(tripFitPadding(500, 700, false).paddingTopLeft[0]).toBe(180)
  })

  it('leaves room for the bottom panel on phones', () => {
    const { paddingTopLeft, paddingBottomRight } = tripFitPadding(375, 800, true)
    expect(paddingTopLeft[0]).toBe(32)
    expect(paddingBottomRight[1]).toBe(596)
  })
})
