// HTML-ul popup-ului unui autobuz (markerii sunt imperativi, deci nu trece prin template-ul Vue).

export interface BusPopupModel {
  color: string
  line: string
  routeName: string
  /** „spre X” sau „Tur”/„Retur” */
  directionLabel: string
  nextLabel: string
  nextName?: string
  eta?: string
  upcoming: string[]
  statusLabel: string
  statusTone: 'ok' | 'live' | 'neutral'
  speedLabel: string
  occupancyLabel: string
  occupancyLevel: 'unknown' | 'low' | 'medium' | 'high'
  occupancy: number | null
  updatedLabel?: string
  delayed: boolean
}

export const escapeHtml = (value: unknown): string =>
  String(value ?? '').replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]!))

export function formatEta(seconds: number | undefined): string {
  if (!seconds || seconds <= 0) return ''
  if (seconds < 60) return '<1 min'
  return `${Math.round(seconds / 60)} min`
}

export function occupancyLevel(occupancy: number | undefined | null): BusPopupModel['occupancyLevel'] {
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

export function busPopupHtml(model: BusPopupModel): string {
  const next = model.nextName
    ? `<div class="bus-popup__next">
      <div class="bus-popup__stops">
        <span class="bus-popup__eyebrow">${escapeHtml(model.nextLabel)}</span>
        <strong class="bus-popup__stop">${escapeHtml(model.nextName)}</strong>
      </div>
      ${model.eta ? `<span class="bus-popup__eta">${escapeHtml(model.eta)}</span>` : ''}
    </div>`
    : ''
  const upcoming = model.upcoming.length
    ? `<ul class="bus-popup__upcoming">${model.upcoming.map(name => `<li>${escapeHtml(name)}</li>`).join('')}</ul>`
    : ''
  const occupancy = model.occupancy === null
    ? ''
    : `<div class="bus-popup__bar"><div style="width:${Math.min(100, Math.max(0, Math.round(model.occupancy)))}%"></div></div>`
  const updated = model.updatedLabel
    ? `<div class="bus-popup__updated${model.delayed ? ' is-delayed' : ''}">${escapeHtml(model.updatedLabel)}</div>`
    : ''

  return `<div class="bus-popup">
    <div class="bus-popup__head">
      <span class="line-pill line-pill--lg" style="background:${escapeHtml(model.color)}">${escapeHtml(model.line)}</span>
      <div class="bus-popup__title">
        <span class="bus-popup__name">${escapeHtml(model.routeName)}</span>
        <span class="bus-popup__direction">${escapeHtml(model.directionLabel)}</span>
      </div>
    </div>
    ${next}
    ${upcoming}
    <div class="bus-popup__tags">
      <span class="bus-popup__tag is-${model.statusTone}">${escapeHtml(model.statusLabel)}</span>
      <span class="bus-popup__tag is-neutral">${escapeHtml(model.speedLabel)}</span>
    </div>
    <div class="bus-popup__occupancy occupancy-${model.occupancyLevel}">
      <span>${escapeHtml(model.occupancyLabel)}</span>
      ${occupancy}
    </div>
    ${updated}
  </div>`
}
