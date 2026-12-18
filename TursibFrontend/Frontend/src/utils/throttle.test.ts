import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { throttle } from './throttle'

describe('throttle', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    vi.setSystemTime(new Date('2026-01-01T10:00:00Z'))
  })
  afterEach(() => {
    vi.useRealTimers()
  })

  it('runs the first call immediately', () => {
    const fn = vi.fn()
    throttle(fn, 3000)('a')
    expect(fn).toHaveBeenCalledWith('a')
  })

  it('keeps firing under a steady stream of calls (no starvation) and uses the latest arguments', () => {
    const fn = vi.fn()
    const throttled = throttle(fn, 3000)
    // a call every 500 ms for 10 s, like live positions
    for (let i = 0; i <= 20; i++) {
      throttled(i)
      vi.advanceTimersByTime(500)
    }
    // leading call, then one run every 3 s with the latest value at that moment
    expect(fn.mock.calls.map(c => c[0])).toEqual([0, 5, 11, 17])
    vi.advanceTimersByTime(3000)
    expect(fn).toHaveBeenLastCalledWith(20)
  })

  it('runs a trailing call with the last arguments', () => {
    const fn = vi.fn()
    const throttled = throttle(fn, 5000)
    throttled('first')
    throttled('second')
    throttled('third')
    expect(fn).toHaveBeenCalledTimes(1)

    vi.advanceTimersByTime(4999)
    expect(fn).toHaveBeenCalledTimes(1)
    vi.advanceTimersByTime(1)
    expect(fn).toHaveBeenCalledTimes(2)
    expect(fn).toHaveBeenLastCalledWith('third')
  })

  it('does not run a trailing call when nothing came in between', () => {
    const fn = vi.fn()
    throttle(fn, 1000)('only')
    vi.advanceTimersByTime(5000)
    expect(fn).toHaveBeenCalledTimes(1)
  })

  it('runs immediately again once the window has passed', () => {
    const fn = vi.fn()
    const throttled = throttle(fn, 1000)
    throttled(1)
    vi.advanceTimersByTime(1500)
    throttled(2)
    expect(fn).toHaveBeenCalledTimes(2)
  })

  it('cancel drops the pending trailing call', () => {
    const fn = vi.fn()
    const throttled = throttle(fn, 1000)
    throttled(1)
    throttled(2)
    throttled.cancel()
    vi.advanceTimersByTime(5000)
    expect(fn).toHaveBeenCalledTimes(1)
  })
})
