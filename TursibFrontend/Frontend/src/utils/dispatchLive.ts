/**
 * Îmbinarea pură dintre starea completă citită prin REST și mesajele SignalR primite între două citiri
 * (consola dispecerului). REST rămâne sursa stării; mesajele doar o aduc la zi până la următoarea citire.
 */
import type { BunchingEvent, RouteTrajectories, TwinVehicle, VehicleTrajectory } from '@/types/dispatch'

/**
 * Un mesaj live și numărul ultimei cereri REST pornite când a sosit. Dacă `seq` >= numărul cererii
 * care a dat starea de bază, mesajul poate conține ceva ce răspunsul REST nu știe încă.
 */
export interface LiveEntry<T> {
  seq: number
  data: T
}

export type LiveMap<T> = ReadonlyMap<string, LiveEntry<T>>

/** O distanță mai mică cu atât la schimbarea cursei înseamnă o cursă nouă (ca `NewRunBackwardM` în TwinService). */
const NEW_RUN_BACKWARD_M = 150

const isRecord = (v: unknown): v is Record<string, unknown> => typeof v === 'object' && v !== null

/** Mesajul `twin`: câmpurile null lipsesc din JSON; intrările fără id sau timestamp se ignoră. */
export function normalizeTwinVehicles(raw: unknown): TwinVehicle[] {
  if (!Array.isArray(raw)) return []
  return raw
    .filter((v): v is TwinVehicle => isRecord(v) && typeof v.vehicleId === 'string' && Number.isFinite(v.timestamp))
    .map((v) => ({
      ...v,
      tripId: v.tripId ?? null,
      directionId: v.directionId ?? null,
      distanceAlongM: v.distanceAlongM ?? null,
      progress: v.progress ?? null,
      delaySec: v.delaySec ?? null,
      nextStopId: v.nextStopId ?? null,
      status: v.status ?? null,
    }))
}

/** Mesajul `bunching`: un `endedAt` lipsă înseamnă episod deschis. */
export function normalizeEpisode(raw: unknown): BunchingEvent | null {
  if (!isRecord(raw) || typeof raw.id !== 'string' || !Number.isFinite(raw.startedAt)) return null
  const e = raw as unknown as BunchingEvent
  return {
    id: e.id,
    routeId: e.routeId,
    directionId: e.directionId,
    leaderVehicleId: e.leaderVehicleId,
    followerVehicleId: e.followerVehicleId,
    startedAt: e.startedAt,
    endedAt: e.endedAt ?? null,
    minRatio: e.minRatio,
    minDistanceM: e.minDistanceM,
    maxSeverity: e.maxSeverity,
  }
}

/** Adaugă pozițiile noi peste cele cunoscute; o poziție mai veche decât cea păstrată se ignoră. */
export function addVehicles(known: LiveMap<TwinVehicle>, vehicles: TwinVehicle[], seq: number): Map<string, LiveEntry<TwinVehicle>> {
  const next = new Map(known)
  for (const v of vehicles) {
    const previous = next.get(v.vehicleId)
    if (previous && previous.data.timestamp > v.timestamp) continue
    next.set(v.vehicleId, { seq, data: v })
  }
  return next
}

/** Adaugă un episod deschis/actualizat/închis; un episod închis nu se redeschide. */
export function addEpisode(known: LiveMap<BunchingEvent>, episode: BunchingEvent, seq: number): Map<string, LiveEntry<BunchingEvent>> {
  const next = new Map(known)
  const previous = next.get(episode.id)
  if (previous && previous.data.endedAt !== null && episode.endedAt === null) return next
  next.set(episode.id, { seq, data: episode })
  return next
}

/** Episoadele din REST aduse la zi cu cele live: fără duplicate, cele mai noi primele. */
export function mergeEpisodes(base: BunchingEvent[], live: LiveMap<BunchingEvent>, baseSeq: number): BunchingEvent[] {
  const byId = new Map(base.map((e) => [e.id, e]))
  for (const { seq, data } of live.values()) {
    const known = byId.get(data.id)
    const newer = seq >= baseSeq
    if (!known) {
      if (newer) byId.set(data.id, data)
    } else if (known.endedAt === null && (newer || data.endedAt !== null)) {
      byId.set(data.id, data)
    }
  }
  return [...byId.values()].sort((a, b) => b.startedAt - a.startedAt || (a.id < b.id ? -1 : a.id > b.id ? 1 : 0))
}

/** Traiectoriile din REST cu ultima poziție live a fiecărui vehicul adăugată la capăt. */
export function mergeTrajectories(base: RouteTrajectories, live: LiveMap<TwinVehicle>, baseSeq: number): RouteTrajectories {
  if (live.size === 0) return base
  const byId = new Map<string, VehicleTrajectory>(base.vehicles.map((v) => [v.vehicleId, v]))

  for (const { seq, data } of live.values()) {
    const known = byId.get(data.vehicleId)
    const newer = seq >= baseSeq
    const distance = data.distanceAlongM

    // a trecut pe cealaltă direcție sau nu mai e potrivit pe o cursă: nici REST nu l-ar mai lista
    if (distance === null || data.directionId !== base.directionId) {
      if (newer) byId.delete(data.vehicleId)
      continue
    }

    const point = { unixTime: data.timestamp, distanceAlongM: distance }
    if (!known) {
      // un mesaj mai vechi decât răspunsul REST e al unui vehicul eliminat între timp
      if (newer) byId.set(data.vehicleId, { vehicleId: data.vehicleId, tripId: data.tripId, points: [point] })
      continue
    }

    const tripChanged = known.tripId !== data.tripId
    if (tripChanged && !newer) continue
    const last = known.points[known.points.length - 1]
    if (last && last.unixTime >= data.timestamp) continue
    const newRun = tripChanged && last !== undefined && distance < last.distanceAlongM - NEW_RUN_BACKWARD_M
    byId.set(data.vehicleId, {
      vehicleId: data.vehicleId,
      tripId: data.tripId,
      points: newRun ? [point] : [...known.points, point],
    })
  }
  return { ...base, vehicles: [...byId.values()] }
}
