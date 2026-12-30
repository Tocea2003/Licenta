/**
 * Tipuri pentru consola dispecerului (stage 4D). Oglindesc DTO-urile backend-ului (camelCase):
 * `TursibBackend/Services/Twin/TwinDtos.cs` (trajectories, vehicles) și contractul
 * headways / bunching events din stage 4A.
 */

export type BunchingSeverity = 'none' | 'warning' | 'bunched'

export interface CanonicalStop {
  stopId: number
  name: string
  distanceAlongM: number
}

/** Un punct observat al unui vehicul: timp unix (secunde) și distanța pe shape (m). */
export interface TrajectorySample {
  unixTime: number
  distanceAlongM: number
}

export interface VehicleTrajectory {
  vehicleId: string
  tripId: string | null
  points: TrajectorySample[]
}

/** Un punct al cursei programate: secunde de la începutul zilei de serviciu (pot depăși 86 400). */
export interface SchedulePoint {
  serviceSec: number
  distanceAlongM: number
}

export interface ScheduledTrip {
  tripId: string
  points: SchedulePoint[]
}

export interface RouteTrajectories {
  routeId: number
  directionId: number
  /** yyyy-MM-dd, null când twin-ul nu are rețea încărcată */
  serviceDate: string | null
  shapeLengthM: number
  stops: CanonicalStop[]
  vehicles: VehicleTrajectory[]
  scheduled: ScheduledTrip[]
}

export interface TwinVehicle {
  vehicleId: string
  tripId: string | null
  routeId: number
  directionId: number | null
  lat: number
  lon: number
  distanceAlongM: number | null
  progress: number | null
  delaySec: number | null
  nextStopId: number | null
  status: string | null
  timestamp: number
}

export interface HeadwaySample {
  leaderVehicleId: string
  followerVehicleId: string
  leaderTripId: string | null
  followerTripId: string | null
  distanceHeadwayM: number
  timeHeadwaySec: number | null
  scheduledHeadwaySec: number
  ratio: number | null
  severity: BunchingSeverity
}

export interface HeadwayStats {
  count: number
  meanHeadwaySec: number | null
  cv: number | null
  meanWaitSec: number | null
}

export interface RouteHeadways {
  routeId: number
  directionId: number | null
  asOf: string
  samples: HeadwaySample[]
  stats: HeadwayStats
}

export interface BunchingEvent {
  /** Guid */
  id: string
  routeId: number
  directionId: number
  leaderVehicleId: string
  followerVehicleId: string
  /** unix, secunde */
  startedAt: number
  endedAt: number | null
  minRatio: number
  minDistanceM: number
  maxSeverity: 'warning' | 'bunched'
}

/** `sent`: trimisă vehiculului; `applied`: reținerea a fost adăugată la stație; `expired`: nu se mai aplică. */
export type AdviceState = 'sent' | 'applied' | 'expired'

/** Un sfat de reținere (stage 4C): `GET /api/control/advice` și mesajul SignalR `control`. */
export interface HoldAdvice {
  id: string
  routeId: number
  directionId: number
  vehicleId: string
  tripId: string
  stopId: number
  stopName: string
  holdSec: number
  forwardHeadwaySec: number
  scheduledHeadwaySec: number
  policy: string
  /** unix, secunde */
  issuedAt: number
  expiresAt: number
  state: AdviceState
  stateAt: number
  /** de ce a expirat (valori fixe din backend); null în rest */
  reason: string | null
}

export interface ControlStatus {
  enabled: boolean
  policy: string | null
  advice: HoldAdvice[]
}

/** Linie din lista de trasee (selectorul de rută). */
export interface RouteOption {
  id: number
  routeNumber: string
  name: string
  color?: string
}

/**
 * Rezultatul unui apel opțional: `missing` = endpoint absent / 404 (twin oprit sau fără serviciu),
 * `error` = eroare de rețea sau server. Nu aruncăm, ca polling-ul să nu moară la prima eroare.
 */
export type Resource<T> =
  | { state: 'ok'; data: T }
  | { state: 'missing' }
  | { state: 'error'; message: string }

/** Medie cu jumătatea intervalului de încredere de 95%; null când nu s-a putut măsura. */
export interface Mean95 {
  mean: number | null
  ci95: number | null
}

export interface WhatIfLine {
  date: string
  stops: { id: number; name: string }[]
}

export interface WhatIfRequest {
  routeId: number
  directionId: number
  from: string
  to: string
  headwaySec?: number
  extraTrips?: number
  closedFromStopId?: number
  closedToStopId?: number
  detourSec?: number
}

export interface WhatIfOutcome {
  trips: number
  peakBuses: number
  vehicleKm: number
  waitSec: Mean95
  tripTimeSec: Mean95
  headwayCv: Mean95
  bunchingEpisodes: Mean95
}

/** Azi față de schimbare; diferențele sunt „cu schimbarea” minus „azi”. */
export interface WhatIfResult {
  date: string
  seeds: number
  today: WhatIfOutcome
  changed: WhatIfOutcome
  deltaWaitSec: Mean95
  deltaTripTimeSec: Mean95
  deltaHeadwayCv: Mean95
  deltaBunchingEpisodes: Mean95
  closedStops: { id: number; name: string; passengersPerHour: number; walkM: number }[]
}
