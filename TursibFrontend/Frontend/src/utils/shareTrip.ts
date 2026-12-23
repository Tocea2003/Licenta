// Textul unei călătorii distribuite: doar orele și liniile din rezultat.
import { formatClock, minutesBetween, type TripLeg } from '@/utils/tripPlan'

export interface SharedTrip {
  originName: string
  destName: string
  departureAt: number
  arrivalAt: number
  estimated: boolean
  legs: readonly TripLeg[]
  boardingStation: { name: string }
  /** Plecarea e poziția utilizatorului: numele ei nu spune nimic altcuiva. */
  fromMyLocation?: boolean
  /** La fel pentru destinație (după inversarea capetelor). */
  toMyLocation?: boolean
  alightingStation?: { name: string }
}

export interface ShareLabels {
  line: string
  estimated: string
  /** Data, doar când călătoria nu e azi. */
  day?: string
}

export function tripShareText(trip: SharedTrip, labels: ShareLabels): string {
  const from = trip.fromMyLocation ? trip.boardingStation.name : trip.originName
  const to = (trip.toMyLocation && trip.alightingStation?.name) || trip.destName
  const notes = [labels.day, trip.estimated ? labels.estimated : ''].filter(Boolean).join(', ')
  const times = `${formatClock(trip.departureAt)} – ${formatClock(trip.arrivalAt)} (${minutesBetween(trip.departureAt, trip.arrivalAt)} min)`

  const rides = trip.legs
    .filter(leg => leg.type === 'bus')
    .map(leg => {
      const at = leg.start === undefined ? '' : `${formatClock(leg.start)} `
      return `${labels.line} ${leg.routeNumber}: ${at}${leg.fromName} → ${leg.toName}`
    })

  return [`Tursib: ${from} → ${to}`, notes ? `${times} · ${notes}` : times, ...rides].join('\n')
}
