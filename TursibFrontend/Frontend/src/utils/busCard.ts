// Ce arată cardul autobuzului ales: doar valori care vin din poziția live, cu vârsta lor reală.

import type { BusLocation } from '@/types/bus'
import { formatEta, occupancyLevel, upcomingStops } from '@/utils/busPopup'
import { isStaleBus, timestampToMs } from '@/utils/liveBuses'
import { DELAYED_AFTER_SECONDS, formatAge } from '@/utils/mapStatus'

/** Cu cât poate trece de ETA-ul anunțat până nu mai are sens să-l arătăm (s). */
const ETA_OVERDUE_SECONDS = 30

export interface BusCardModel {
  nextStop: string | null
  /** „3 min” / „<1 min”, sau null când nu există un ETA real și proaspăt */
  eta: string | null
  destination: string | null
  /** stațiile de după următoarea */
  later: string[]
  occupancy: ReturnType<typeof occupancyLevel>
  speedKmh: number | null
  delayed: boolean
}

/**
 * ETA-ul rămas: cel trimis de autobuz, minus vârsta poziției. Null dacă autobuzul nu l-a trimis,
 * poziția e întârziată sau timpul anunțat a trecut demult.
 */
export function remainingEta(bus: BusLocation, now: number): string | null {
  if (!bus.nextStationName || !bus.nextStationEta || bus.nextStationEta <= 0) return null
  if (isStaleBus(bus, now, DELAYED_AFTER_SECONDS)) return null
  const seenAt = timestampToMs(bus.timestamp)
  const remaining = bus.nextStationEta - (seenAt === null ? 0 : Math.max(0, now - seenAt) / 1000)
  if (remaining < -ETA_OVERDUE_SECONDS) return null
  return formatEta(Math.max(1, remaining))
}

export function busCardModel(
  bus: BusLocation,
  now: number,
  stops: ReadonlyArray<{ id: number; name: string }> = [],
): BusCardModel {
  const { names, destination } = upcomingStops(stops, bus.nextStationId, bus.directionId)
  return {
    nextStop: bus.nextStationName ?? null,
    eta: remainingEta(bus, now),
    destination: destination ?? null,
    later: names,
    occupancy: occupancyLevel(bus.occupancy),
    speedKmh: typeof bus.speed === 'number' && Number.isFinite(bus.speed) ? Math.round(bus.speed) : null,
    delayed: isStaleBus(bus, now, DELAYED_AFTER_SECONDS),
  }
}

/** „actualizat acum 8 s”; peste un minut, forma relativă obișnuită. */
export function updatedText(
  seenAt: number,
  now: number,
  language: string,
  t: (key: string, fallback?: string, params?: Record<string, string | number>) => string,
): string {
  const seconds = Math.max(0, Math.floor((now - seenAt) / 1000))
  return seconds < 60
    ? t('liveUpdatedSec', '', { n: seconds })
    : t('mapUpdated', '', { age: formatAge(now - seenAt, language) })
}
