import { onScopeDispose, ref } from 'vue'

/** Un media query reactiv. */
export function useMediaQuery(query: string) {
  const list = typeof window.matchMedia === 'function' ? window.matchMedia(query) : null
  const matches = ref(list?.matches ?? false)
  const update = (event: MediaQueryListEvent) => { matches.value = event.matches }
  list?.addEventListener('change', update)
  onScopeDispose(() => list?.removeEventListener('change', update))
  return matches
}

/** Aceeași limită ca stilurile de telefon (BottomNav dispare de la 768px). */
export const PHONE_QUERY = '(max-width: 767px)'
