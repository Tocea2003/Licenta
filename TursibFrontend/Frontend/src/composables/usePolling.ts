import { onBeforeUnmount, onMounted, ref } from 'vue'

/**
 * Polling care se oprește cât timp tab-ul e ascuns și reia cu un refresh imediat la revenire.
 * Un apel în curs nu se suprapune cu următorul; timerele se curăță la demontare.
 */
export function usePolling(task: () => Promise<void>, intervalMs = 5000) {
  const running = ref(false)
  let timer: ReturnType<typeof setInterval> | null = null
  let inflight = false
  let rerun = false

  const tick = async (force = false): Promise<void> => {
    if (inflight) {
      // un refresh cerut explicit (schimbare de rută) nu se pierde: rulează imediat după apelul curent
      if (force) rerun = true
      return
    }
    inflight = true
    try {
      await task()
    } finally {
      inflight = false
    }
    if (rerun) {
      rerun = false
      await tick()
    }
  }

  const stopTimer = () => {
    if (timer !== null) {
      clearInterval(timer)
      timer = null
    }
  }

  const startTimer = () => {
    if (timer !== null) return
    timer = setInterval(() => void tick(), intervalMs)
  }

  const onVisibility = () => {
    if (!running.value) return
    if (document.hidden) {
      stopTimer()
    } else {
      void tick()
      startTimer()
    }
  }

  const start = () => {
    if (running.value) return
    running.value = true
    document.addEventListener('visibilitychange', onVisibility)
    void tick()
    if (!document.hidden) startTimer()
  }

  const stop = () => {
    running.value = false
    stopTimer()
    document.removeEventListener('visibilitychange', onVisibility)
  }

  /** Refresh manual (ex. la schimbarea rutei); respectă gardul anti-suprapunere. */
  const refresh = () => tick(true)

  onMounted(start)
  onBeforeUnmount(stop)

  return { running, start, stop, refresh }
}
