import { describe, expect, it } from 'vitest'
import {
  addAdvice,
  addEpisode,
  addVehicles,
  mergeAdvice,
  mergeEpisodes,
  normalizeAdvice,
  mergeTrajectories,
  normalizeEpisode,
  normalizeTwinVehicles,
} from '@/utils/dispatchLive'
import type { BunchingEvent, HoldAdvice, RouteTrajectories, TwinVehicle } from '@/types/dispatch'

const ep = (id: string, extra: Partial<BunchingEvent> = {}): BunchingEvent => ({
  id, routeId: 1, directionId: 0, leaderVehicleId: 'A', followerVehicleId: 'B',
  startedAt: 100, endedAt: null, minRatio: 0.2, minDistanceM: 50, maxSeverity: 'warning', ...extra,
})
const vehicle = (extra: Partial<TwinVehicle> = {}): TwinVehicle => ({
  vehicleId: 'A', tripId: 't1', routeId: 1, directionId: 0, lat: 45, lon: 24, distanceAlongM: 500,
  progress: 0.5, delaySec: 0, nextStopId: 2, status: null, timestamp: 110, ...extra,
})
const base = (vehicles: RouteTrajectories['vehicles']): RouteTrajectories => ({
  routeId: 1, directionId: 0, serviceDate: '2026-06-15', shapeLengthM: 1000, stops: [], scheduled: [], vehicles,
})
const known = { vehicleId: 'A', tripId: 't1', points: [{ unixTime: 100, distanceAlongM: 400 }] }
const live = (v: TwinVehicle, seq: number) => addVehicles(new Map(), [v], seq)

describe('message normalization', () => {
  it('fills omitted nulls and skips unusable entries', () => {
    expect(normalizeTwinVehicles([{ vehicleId: 'A', routeId: 1, lat: 1, lon: 2, timestamp: 5 }, { vehicleId: 'B' }, null])).toEqual([
      { vehicleId: 'A', routeId: 1, lat: 1, lon: 2, timestamp: 5, tripId: null, directionId: null, distanceAlongM: null, progress: null, delaySec: null, nextStopId: null, status: null },
    ])
    expect(normalizeTwinVehicles(undefined)).toEqual([])
  })

  it('reads a bunching message without endedAt as open and drops the closed flag', () => {
    const { endedAt: _omitted, ...open } = ep('e1')
    expect(normalizeEpisode({ ...open, closed: false })).toEqual(ep('e1'))
    expect(normalizeEpisode({})).toBeNull()
    expect(normalizeEpisode(null)).toBeNull()
  })
})

describe('mergeEpisodes', () => {
  it('goes opened → updated → closed as one row, newest first', () => {
    const rest = [ep('old', { startedAt: 50, endedAt: 60 })]
    let map = addEpisode(new Map(), ep('new'), 1)
    expect(mergeEpisodes(rest, map, 1).map((e) => e.id)).toEqual(['new', 'old'])
    map = addEpisode(map, ep('new', { minRatio: 0.1, maxSeverity: 'bunched' }), 1)
    expect(mergeEpisodes(rest, map, 1)[0]).toMatchObject({ minRatio: 0.1, maxSeverity: 'bunched', endedAt: null })
    map = addEpisode(map, ep('new', { endedAt: 130 }), 1)
    const merged = mergeEpisodes(rest, map, 1)
    expect(merged).toHaveLength(2)
    expect(merged[0]?.endedAt).toBe(130)
  })

  it('never reopens a closed episode', () => {
    const closed = addEpisode(new Map(), ep('e', { endedAt: 130 }), 1)
    expect(addEpisode(closed, ep('e'), 2).get('e')?.data.endedAt).toBe(130)
    // REST pornit înainte de închidere: rândul e încă deschis
    expect(mergeEpisodes([ep('e')], closed, 1)[0]?.endedAt).toBe(130)
    // REST știe închiderea, mesajul live nu
    expect(mergeEpisodes([ep('e', { endedAt: 125 })], addEpisode(new Map(), ep('e'), 5), 1)[0]?.endedAt).toBe(125)
  })

  it('lets a later REST answer win over older live messages', () => {
    const map = addEpisode(new Map(), ep('e', { minRatio: 0.3 }), 1)
    expect(mergeEpisodes([], map, 2)).toEqual([])
    expect(mergeEpisodes([ep('e', { minRatio: 0.1 })], map, 2)[0]?.minRatio).toBe(0.1)
  })
})

describe('mergeTrajectories', () => {
  it('appends the live position without mutating the REST data', () => {
    const data = base([known])
    const merged = mergeTrajectories(data, live(vehicle(), 1), 1)
    expect(merged.vehicles[0]?.points).toEqual([...known.points, { unixTime: 110, distanceAlongM: 500 }])
    expect(data.vehicles[0]?.points).toHaveLength(1)
  })

  it('keeps extending a vehicle after a newer REST answer whose last sample is older', () => {
    expect(mergeTrajectories(base([known]), live(vehicle(), 1), 2).vehicles[0]?.points).toHaveLength(2)
  })

  it('ignores a position not newer than the last sample, and out-of-order messages', () => {
    expect(mergeTrajectories(base([known]), live(vehicle({ timestamp: 100 }), 1), 1).vehicles[0]).toBe(known)
    const map = addVehicles(live(vehicle(), 1), [vehicle({ timestamp: 105, distanceAlongM: 1 })], 1)
    expect(map.get('A')?.data.distanceAlongM).toBe(500)
  })

  it('adds a new vehicle, but not one that a later REST answer no longer lists', () => {
    const map = live(vehicle({ vehicleId: 'N' }), 1)
    expect(mergeTrajectories(base([known]), map, 1).vehicles.map((v) => v.vehicleId)).toEqual(['A', 'N'])
    expect(mergeTrajectories(base([known]), map, 2).vehicles.map((v) => v.vehicleId)).toEqual(['A'])
  })

  it('removes a vehicle that changed direction or lost its match', () => {
    expect(mergeTrajectories(base([known]), live(vehicle({ directionId: 1 }), 1), 1).vehicles).toEqual([])
    expect(mergeTrajectories(base([known]), live(vehicle({ distanceAlongM: null }), 1), 1).vehicles).toEqual([])
  })

  it('starts over on a new run and keeps the history on a trip correction', () => {
    const far = { ...known, points: [{ unixTime: 100, distanceAlongM: 900 }] }
    const newRun = mergeTrajectories(base([far]), live(vehicle({ tripId: 't2', distanceAlongM: 5 }), 1), 1).vehicles[0]
    expect(newRun).toEqual({ vehicleId: 'A', tripId: 't2', points: [{ unixTime: 110, distanceAlongM: 5 }] })
    const corrected = mergeTrajectories(base([known]), live(vehicle({ tripId: 't2' }), 1), 1).vehicles[0]
    expect(corrected?.points).toHaveLength(2)
  })
})

describe('holding advice (stage 4C)', () => {
  const advice = (extra: Partial<HoldAdvice> = {}): HoldAdvice => ({
    id: 'a1', routeId: 1, directionId: 0, vehicleId: 'bus', tripId: 't', stopId: 2, stopName: 'S', holdSec: 40,
    forwardHeadwaySec: 60, scheduledHeadwaySec: 300, policy: 'threshold', issuedAt: 100, expiresAt: 280,
    state: 'sent', stateAt: 100, reason: null, ...extra,
  })

  it('normalizes a message (null reason omitted) and rejects junk', () => {
    const { reason: _omitted, ...wire } = advice()
    expect(normalizeAdvice(wire)).toEqual(advice())
    expect(normalizeAdvice({ ...wire, state: 'maybe' })).toBeNull()
    expect(normalizeAdvice({ state: 'sent' })).toBeNull()
    expect(normalizeAdvice(null)).toBeNull()
  })

  it('never takes a finished advice back to sent; a timeout can still turn into applied', () => {
    const applied = addAdvice(new Map(), advice({ state: 'applied' }), 1)
    expect(addAdvice(applied, advice(), 2).get('a1')?.data.state).toBe('applied')

    const expired = addAdvice(new Map(), advice({ state: 'expired', reason: 'timeout' }), 1)
    expect(addAdvice(expired, advice({ state: 'applied' }), 2).get('a1')?.data.state).toBe('applied')
  })

  it('merges live messages over the REST answer, newest first, without duplicates', () => {
    const base = [advice(), advice({ id: 'a0', issuedAt: 50, state: 'applied' })]
    let live = addAdvice(new Map(), advice({ state: 'applied' }), 3)
    live = addAdvice(live, advice({ id: 'a2', issuedAt: 200 }), 3)
    live = addAdvice(live, advice({ id: 'old', issuedAt: 10 }), 1) // older than the REST answer and unknown to it

    const merged = mergeAdvice(base, live, 2)

    expect(merged.map((a) => [a.id, a.state])).toEqual([['a2', 'sent'], ['a1', 'applied'], ['a0', 'applied']])
  })
})
