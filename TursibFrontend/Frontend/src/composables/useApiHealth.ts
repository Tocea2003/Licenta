import { onUnmounted, ref } from 'vue'

export type ApiState = 'checking' | 'ok' | 'slow' | 'down'

export const API_SLOW_MS = 6_000
export const API_TIMEOUT_MS = 60_000
export const API_RETRY_MS = 30_000

/**
 * Verifică dacă API-ul răspunde. „slow” acoperă pornirea la rece (planul gratuit Render),
 * iar după un eșec reîncearcă singur până primește răspuns.
 */
export function useApiHealth(probe: () => Promise<void>) {
  const state = ref<ApiState>('checking')
  /** a eșuat cel puțin o dată, deci unele date ale paginii pot lipsi */
  const hadFailure = ref(false)

  let running = false
  let stopped = false
  let slowTimer: ReturnType<typeof setTimeout> | null = null
  let timeoutTimer: ReturnType<typeof setTimeout> | null = null
  let retryTimer: ReturnType<typeof setTimeout> | null = null

  const clear = (timer: ReturnType<typeof setTimeout> | null) => {
    if (timer) clearTimeout(timer)
  }

  async function check() {
    if (running || stopped) return
    running = true
    clear(retryTimer)
    // Cât timp e „down” nu schimbăm mesajul la fiecare reîncercare
    if (state.value !== 'down') {
      slowTimer = setTimeout(() => { state.value = 'slow' }, API_SLOW_MS)
    }
    try {
      await Promise.race([
        probe(),
        new Promise<never>((_, reject) => {
          timeoutTimer = setTimeout(() => reject(new Error('timeout')), API_TIMEOUT_MS)
        })
      ])
      if (!stopped) state.value = 'ok'
    } catch {
      if (!stopped) {
        state.value = 'down'
        hadFailure.value = true
        retryTimer = setTimeout(() => void check(), API_RETRY_MS)
      }
    } finally {
      clear(slowTimer)
      clear(timeoutTimer)
      running = false
    }
  }

  onUnmounted(() => {
    stopped = true
    clear(slowTimer)
    clear(timeoutTimer)
    clear(retryTimer)
  })

  return { state, hadFailure, check }
}
