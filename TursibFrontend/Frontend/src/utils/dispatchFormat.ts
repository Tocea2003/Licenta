/** Formatări mici pentru consola dispecerului (pure, testabile). */

/** Secunde → „M:SS min” (null → liniuță). */
export function formatMinutes(sec: number | null | undefined): string {
  if (sec === null || sec === undefined || !Number.isFinite(sec)) return '—'
  const total = Math.max(0, Math.round(sec))
  const m = Math.floor(total / 60)
  const s = total % 60
  return `${m}:${String(s).padStart(2, '0')} min`
}

/** Durata unui episod în secunde; episod deschis = până la `nowUnix`. */
export function eventDurationSec(startedAt: number, endedAt: number | null | undefined, nowUnix: number): number {
  return Math.max(0, (endedAt ?? nowUnix) - startedAt)
}

export function formatUnixTime(unix: number, locale = 'ro-RO'): string {
  return new Date(unix * 1000).toLocaleTimeString(locale, { hour: '2-digit', minute: '2-digit', second: '2-digit' })
}

/** Statistici ale intervalului în metri (cădere pe distanță când nu există interval în timp). */
export interface DistanceHeadwayStats {
  count: number
  meanM: number
  /** coeficientul de variație (abatere standard / medie); null sub 2 perechi sau medie 0 */
  cv: number | null
}

export function distanceHeadwayStats(samples: ReadonlyArray<{ distanceHeadwayM: number }>): DistanceHeadwayStats | null {
  const xs = samples.map((s) => s.distanceHeadwayM).filter((n) => Number.isFinite(n))
  if (xs.length === 0) return null
  const mean = xs.reduce((a, b) => a + b, 0) / xs.length
  let cv: number | null = null
  if (xs.length >= 2 && mean > 0) {
    const variance = xs.reduce((a, b) => a + (b - mean) ** 2, 0) / xs.length
    cv = Math.sqrt(variance) / mean
  }
  return { count: xs.length, meanM: mean, cv }
}
