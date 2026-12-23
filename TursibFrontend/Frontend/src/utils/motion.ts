/** Utilizatorul a cerut mai puțină mișcare (setarea sistemului). */
export function prefersReducedMotion(): boolean {
  return typeof window.matchMedia === 'function' && !!window.matchMedia('(prefers-reduced-motion: reduce)')?.matches
}
