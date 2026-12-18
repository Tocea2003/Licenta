export interface Throttled<A extends unknown[]> {
  (...args: A): void
  /** Renunță la apelul final programat (ex. la demontarea componentei). */
  cancel(): void
}

/**
 * Rulează `fn` cel mult o dată la `waitMs`: primul apel imediat, iar apelurile venite între timp
 * sunt comasate într-un singur apel final (cu ultimele argumente), ca ultima actualizare să nu se piardă.
 */
export function throttle<A extends unknown[]>(fn: (...args: A) => void, waitMs: number): Throttled<A> {
  let lastRun = Number.NEGATIVE_INFINITY
  let timer: ReturnType<typeof setTimeout> | null = null
  let pendingArgs: A | null = null

  const run = (args: A) => {
    lastRun = Date.now()
    fn(...args)
  }

  const trailing = () => {
    timer = null
    if (!pendingArgs) return
    const args = pendingArgs
    pendingArgs = null
    run(args)
  }

  const throttled = (...args: A) => {
    const elapsed = Date.now() - lastRun
    if (elapsed >= waitMs && !timer) {
      run(args)
      return
    }
    pendingArgs = args
    if (!timer) timer = setTimeout(trailing, Math.max(0, waitMs - elapsed))
  }

  throttled.cancel = () => {
    if (timer) clearTimeout(timer)
    timer = null
    pendingArgs = null
  }

  return throttled
}
