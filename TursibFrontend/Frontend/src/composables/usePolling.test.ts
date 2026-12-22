import { describe, it, expect, vi, beforeEach, afterEach } from 'vitest'
import { defineComponent, nextTick, ref, type MaybeRefOrGetter } from 'vue'
import { mount } from '@vue/test-utils'
import { usePolling } from '@/composables/usePolling'

const setHidden = (hidden: boolean) => {
  Object.defineProperty(document, 'hidden', { configurable: true, get: () => hidden })
  document.dispatchEvent(new Event('visibilitychange'))
}

describe('usePolling', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    setHidden(false)
  })
  afterEach(() => vi.useRealTimers())

  const mountWith = (task: () => Promise<void>, intervalMs: MaybeRefOrGetter<number> = 5000) => {
    let api!: ReturnType<typeof usePolling>
    const wrapper = mount(
      defineComponent({
        setup() {
          api = usePolling(task, intervalMs)
          return () => null
        },
      }),
    )
    return { wrapper, api }
  }

  it('runs immediately, then every interval, and stops on unmount', async () => {
    const task = vi.fn().mockResolvedValue(undefined)
    const { wrapper } = mountWith(task)
    expect(task).toHaveBeenCalledTimes(1)
    await vi.advanceTimersByTimeAsync(10_000)
    expect(task).toHaveBeenCalledTimes(3)
    wrapper.unmount()
    await vi.advanceTimersByTimeAsync(20_000)
    expect(task).toHaveBeenCalledTimes(3)
  })

  it('pauses while the tab is hidden and refreshes on return', async () => {
    const task = vi.fn().mockResolvedValue(undefined)
    const { wrapper } = mountWith(task)
    setHidden(true)
    await vi.advanceTimersByTimeAsync(20_000)
    expect(task).toHaveBeenCalledTimes(1)
    setHidden(false)
    expect(task).toHaveBeenCalledTimes(2)
    wrapper.unmount()
  })

  it('restarts the timer when a reactive interval changes', async () => {
    const task = vi.fn().mockResolvedValue(undefined)
    const interval = ref(5000)
    const { wrapper } = mountWith(task, interval)
    interval.value = 15_000
    await nextTick()
    await vi.advanceTimersByTimeAsync(14_000)
    expect(task).toHaveBeenCalledTimes(1)
    await vi.advanceTimersByTimeAsync(1_000)
    expect(task).toHaveBeenCalledTimes(2)
    setHidden(true)
    interval.value = 5000 // tab ascuns: schimbarea nu repornește timerul
    await nextTick()
    await vi.advanceTimersByTimeAsync(20_000)
    expect(task).toHaveBeenCalledTimes(2)
    wrapper.unmount()
  })

  it('does not overlap calls and queues one forced refresh', async () => {
    let release!: () => void
    const task = vi.fn(() => new Promise<void>((r) => (release = r)))
    const { wrapper, api } = mountWith(task)
    await vi.advanceTimersByTimeAsync(10_000) // intervalele cad peste apelul în curs
    expect(task).toHaveBeenCalledTimes(1)
    void api.refresh()
    release()
    await vi.advanceTimersByTimeAsync(0)
    expect(task).toHaveBeenCalledTimes(2)
    release()
    wrapper.unmount()
  })
})
