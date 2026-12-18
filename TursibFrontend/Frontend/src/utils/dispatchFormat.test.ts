import { describe, it, expect } from 'vitest'
import { eventDurationSec, formatMinutes } from '@/utils/dispatchFormat'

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
