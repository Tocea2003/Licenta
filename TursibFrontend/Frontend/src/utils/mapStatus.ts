// Logica pură pentru starea datelor live afișată pe hartă.
import { STALE_AFTER_SECONDS } from '@/utils/liveBuses'

/** Peste această vârstă o poziție e afișată ca întârziată (dar autobuzul rămâne pe hartă). */
export const DELAYED_AFTER_SECONDS = 45

export type LiveStatus =
  | 'connecting'
  | 'live'
  | 'delayed'
  | 'stale'
  | 'empty'
  | 'offline'
  | 'disconnected'

export interface LiveStatusInput {
  online: boolean
  connected: boolean
  busCount: number
  /** momentul celei mai noi poziții primite, inclusiv cele prea vechi pentru hartă (ms) */
  newestAt: number | null
  now: number
  /** a trecut timpul de așteptare de la pornire */
  settled: boolean
}

export function deriveLiveStatus(input: LiveStatusInput): LiveStatus {
  const { online, connected, busCount, newestAt, now, settled } = input
  if (!online) return 'offline'

  const ageSeconds = newestAt === null ? null : (now - newestAt) / 1000

  if (busCount > 0) {
    if (!connected) return 'disconnected'
    return ageSeconds !== null && ageSeconds > DELAYED_AFTER_SECONDS ? 'delayed' : 'live'
  }
  if (ageSeconds !== null && ageSeconds > STALE_AFTER_SECONDS) return 'stale'
  if (!settled) return 'connecting'
  return connected ? 'empty' : 'disconnected'
}

const LOCALES: Record<string, string> = { ro: 'ro-RO', en: 'en-GB', de: 'de-DE' }

/** „acum 3 zile” / „3 days ago”. Ceasul clientului poate fi în urmă, deci nu afișăm viitorul. */
export function formatAge(ageMs: number, language: string): string {
  const format = new Intl.RelativeTimeFormat(LOCALES[language] ?? 'ro-RO', { numeric: 'auto' })
  const seconds = Math.max(0, Math.floor(ageMs / 1000))
  if (seconds < 5) return format.format(0, 'second')
  if (seconds < 60) return format.format(-seconds, 'second')
  if (seconds < 3600) return format.format(-Math.floor(seconds / 60), 'minute')
  if (seconds < 86400) return format.format(-Math.floor(seconds / 3600), 'hour')
  return format.format(-Math.floor(seconds / 86400), 'day')
}

/** Cheia i18n pentru „N autobuze” (în română: 1 autobuz, 2 autobuze, 20 de autobuze). */
export function busCountKey(count: number, language: string): 'mapBusesOne' | 'mapBusesFew' | 'mapBusesOther' {
  const category = new Intl.PluralRules(LOCALES[language] ?? 'ro-RO').select(count)
  if (category === 'one') return 'mapBusesOne'
  if (language === 'ro' && category === 'other') return 'mapBusesOther'
  return 'mapBusesFew'
}
