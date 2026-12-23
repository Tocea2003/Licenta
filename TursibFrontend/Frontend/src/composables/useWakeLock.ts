import { onScopeDispose, ref, watch } from 'vue'

interface Sentinel {
  release: () => Promise<void>
  addEventListener: (type: 'release', listener: () => void) => void
}

/** Ține ecranul aprins cât `active` e adevărat, acolo unde browserul permite. */
export function useWakeLock(active: () => boolean) {
  const held = ref(false)
  let sentinel: Sentinel | null = null
  let pending = false
  let disposed = false

  const release = () => {
    const current = sentinel
    sentinel = null
    held.value = false
    current?.release().catch(() => {})
  }

  const acquire = async () => {
    const api = (navigator as Navigator & { wakeLock?: { request: (type: 'screen') => Promise<Sentinel> } }).wakeLock
    if (!api || sentinel || pending || !active() || document.visibilityState !== 'visible') return
    pending = true
    try {
      const next = await api.request('screen')
      // între timp fereastra s-a putut închide
      if (disposed || !active()) {
        next.release().catch(() => {})
        return
      }
      sentinel = next
      held.value = true
      next.addEventListener('release', () => {
        if (sentinel !== next) return
        sentinel = null
        held.value = false
      })
    } catch {
      // refuzat (baterie slabă, fără permisiune): ecranul se poate stinge
    } finally {
      pending = false
    }
  }

  // Sistemul eliberează blocarea când fila e ascunsă: o cerem din nou la întoarcere
  const onVisibility = () => { void acquire() }
  document.addEventListener('visibilitychange', onVisibility)

  watch(active, value => {
    if (value) void acquire()
    else release()
  }, { immediate: true })

  onScopeDispose(() => {
    disposed = true
    document.removeEventListener('visibilitychange', onVisibility)
    release()
  })

  return { held }
}
