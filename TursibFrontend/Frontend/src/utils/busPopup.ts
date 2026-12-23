// Date afișate despre un autobuz (cardul, popup-urile de pe hartă, pagina stației).

export const escapeHtml = (value: unknown): string =>
  String(value ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]!))

export function formatEta(seconds: number | undefined): string {
  if (!seconds || seconds <= 0) return ''
  if (seconds < 60) return '<1 min'
  return `${Math.round(seconds / 60)} min`
}

export function occupancyLevel(occupancy: number | undefined | null): 'unknown' | 'low' | 'medium' | 'high' {
  if (occupancy === undefined || occupancy === null) return 'unknown'
  if (occupancy < 30) return 'low'
  if (occupancy < 70) return 'medium'
  return 'high'
}

/**
 * Stațiile de după următoarea, în ordinea de mers. `stops` sunt stațiile liniei în ordinea „tur”;
 * pe retur (directionId 1) le parcurgem invers, cum face simulatorul care publică în Firebase.
 */
export function upcomingStops(
  stops: ReadonlyArray<{ id: number; name: string }>,
  nextStationId: number | undefined,
  directionId: number | undefined,
  count = 2
): { names: string[]; destination?: string } {
  const ordered = directionId === 1 ? [...stops].reverse() : stops
  const index = ordered.findIndex(stop => stop.id === nextStationId)
  if (index < 0) return { names: [] }
  return {
    names: ordered.slice(index + 1, index + 1 + count).map(stop => stop.name),
    destination: ordered[ordered.length - 1]?.name
  }
}
