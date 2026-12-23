// Textul din insigna de stare a datelor live.
import type { BusLocation } from '@/types/bus'
import { updatedText } from '@/utils/busCard'
import { busCountKey, formatAge, type LiveStatus } from '@/utils/mapStatus'

export interface StatusTextInput {
  status: LiveStatus
  buses: readonly Pick<BusLocation, 'routeId'>[]
  latestPositionAt: number | null
  /** ceasul de 5 s, pentru vârsta ultimei poziții */
  now: number
  /** ceasul de o secundă, pentru „actualizat acum N s” */
  secondNow: number
  selectedRouteId: number | null
  routeNumbers: Record<number, string>
  language: string
  t: (key: string, fallback?: string, params?: Record<string, string | number>) => string
}

export function mapStatusText(input: StatusTextInput): { title: string; detail: string } {
  const { status, buses, latestPositionAt: latest, language, t } = input
  const busCount = (count: number) => t(busCountKey(count, language), '', { count })
  const lastSeen = latest === null
    ? ''
    : t('mapLastPosition', '', { age: formatAge(input.now - latest, language) })

  switch (status) {
    case 'live':
    case 'delayed': {
      const routeId = input.selectedRouteId
      let detail = busCount(buses.length)
      if (routeId != null) {
        const line = input.routeNumbers[routeId] ?? String(routeId)
        const onLine = buses.filter(bus => bus.routeId === routeId).length
        detail = onLine > 0
          ? t('mapOnLine', '', { line, buses: busCount(onLine) })
          : t('mapNoneOnLine', '', { line })
      }
      if (status === 'delayed') return { title: t('mapStatusDelayed'), detail: lastSeen }
      const updated = latest === null ? '' : updatedText(latest, input.secondNow, language, t)
      return { title: t('mapStatusLive'), detail: [updated, detail].filter(Boolean).join(' · ') }
    }
    case 'stale': return { title: t('mapStatusStale'), detail: lastSeen }
    case 'empty': return { title: t('mapStatusEmpty'), detail: t('mapStatusEmptyDetail') }
    case 'offline': return { title: t('mapStatusOffline'), detail: t('mapStatusOfflineDetail') }
    case 'disconnected': return { title: t('mapStatusDisconnected'), detail: t('mapStatusDisconnectedDetail') }
    default: return { title: t('mapStatusConnecting'), detail: '' }
  }
}
