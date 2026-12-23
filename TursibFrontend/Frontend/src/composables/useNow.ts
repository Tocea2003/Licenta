import { onMounted, onUnmounted, ref } from 'vue'

/**
 * Ceasul componentei, pentru numărătorile inverse. Se actualizează și când fila redevine
 * vizibilă (browserul rărește cronometrele în fundal).
 */
export function useNow(intervalMs = 1000) {
  const now = ref(Date.now())
  const tick = () => { now.value = Date.now() }
  let timer: number | undefined

  onMounted(() => {
    tick()
    timer = window.setInterval(tick, intervalMs)
    document.addEventListener('visibilitychange', tick)
  })

  onUnmounted(() => {
    window.clearInterval(timer)
    document.removeEventListener('visibilitychange', tick)
  })

  return { now, tick }
}
