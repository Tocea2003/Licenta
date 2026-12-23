import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { defineComponent, h } from 'vue'
import { mount } from '@vue/test-utils'
import { API_RETRY_MS, API_SLOW_MS, useApiHealth } from './useApiHealth'

function setup(probe: () => Promise<void>) {
  let health!: ReturnType<typeof useApiHealth>
  const wrapper = mount(defineComponent({
    setup() {
      health = useApiHealth(probe)
      return () => h('div')
    }
  }))
  return { health, wrapper }
}

describe('useApiHealth', () => {
  beforeEach(() => vi.useFakeTimers())
  afterEach(() => vi.useRealTimers())

  it('reports a slow server until it answers', async () => {
    let answer!: () => void
    const { health, wrapper } = setup(() => new Promise<void>(resolve => { answer = resolve }))
    const done = health.check()
    await vi.advanceTimersByTimeAsync(API_SLOW_MS)
    expect(health.state.value).toBe('slow')
    answer()
    await done
    expect(health.state.value).toBe('ok')
    expect(health.hadFailure.value).toBe(false)
    wrapper.unmount()
  })

  it('retries after a failure and stops when unmounted', async () => {
    const probe = vi.fn<() => Promise<void>>()
      .mockRejectedValueOnce(new Error('network'))
      .mockResolvedValue(undefined)
    const { health, wrapper } = setup(probe)
    await health.check()
    expect(health.state.value).toBe('down')
    await vi.advanceTimersByTimeAsync(API_RETRY_MS)
    expect(health.state.value).toBe('ok')
    expect(health.hadFailure.value).toBe(true)
    wrapper.unmount()
    await vi.advanceTimersByTimeAsync(API_RETRY_MS)
    expect(probe).toHaveBeenCalledTimes(2)
  })
})
