import { describe, it, expect, beforeEach, vi } from 'vitest'

const mockGet = vi.hoisted(() => vi.fn())
vi.mock('@/services/adminService', () => ({ adminApi: { get: mockGet } }))

import { dispatchService, normalizeEvents, normalizeHeadways } from '@/services/dispatchService'

describe('dispatchService', () => {
  beforeEach(() => mockGet.mockReset())

  it('requests trajectories with direction and minutes and normalizes missing arrays', async () => {
    mockGet.mockResolvedValue({ status: 200, data: { routeId: 5, directionId: 1, serviceDate: '2026-06-15', shapeLengthM: 10 } })
    const res = await dispatchService.getTrajectories(5, 1, 60)
    expect(mockGet).toHaveBeenCalledWith('/twin/routes/5/trajectories', expect.objectContaining({ params: { directionId: 1, minutes: 60 } }))
    expect(res.state).toBe('ok')
    if (res.state === 'ok') {
      expect(res.data.stops).toEqual([])
      expect(res.data.vehicles).toEqual([])
      expect(res.data.scheduled).toEqual([])
    }
  })

  it('treats a 404 response as missing', async () => {
    mockGet.mockResolvedValue({ status: 404, data: { message: 'x' } })
    expect(await dispatchService.getHeadways(5, 0)).toEqual({ state: 'missing' })
  })

  it('treats a rejected 404 as missing and other failures as error without throwing', async () => {
    mockGet.mockRejectedValueOnce({ response: { status: 404 } })
    expect(await dispatchService.getHeadways(5)).toEqual({ state: 'missing' })
    mockGet.mockRejectedValueOnce(new Error('Network Error'))
    expect(await dispatchService.getBunchingEvents(5)).toEqual({ state: 'error', message: 'Network Error' })
  })

  it('omits undefined query params for events (backend defaults to the last 24 h)', async () => {
    mockGet.mockResolvedValue({ status: 200, data: [] })
    await dispatchService.getBunchingEvents(7)
    expect(mockGet).toHaveBeenCalledWith('/bunching/events', expect.objectContaining({ params: { routeId: 7 } }))
  })

  it('sends an explicit time window in unix seconds', async () => {
    mockGet.mockResolvedValue({ status: 200, data: [] })
    await dispatchService.getBunchingEvents(7, 100, 200)
    expect(mockGet).toHaveBeenCalledWith('/bunching/events', expect.objectContaining({ params: { routeId: 7, from: 100, to: 200 } }))
  })

  it('maps a missing endedAt (null fields omitted by the backend) to null', () => {
    const events = normalizeEvents([
      { id: 'e2', routeId: 1, directionId: 0, leaderVehicleId: 'A', followerVehicleId: 'B', startedAt: 10, minRatio: 0.1, minDistanceM: 5, maxSeverity: 'bunched' },
      { id: 'e1', routeId: 1, directionId: 0, leaderVehicleId: 'A', followerVehicleId: 'B', startedAt: 1, endedAt: 5, minRatio: 0.1, minDistanceM: 5, maxSeverity: 'warning' },
    ])
    expect(events.map((e) => e.endedAt)).toEqual([null, 5])
  })

  it('fills in empty stats for sparse headway payloads', () => {
    const h = normalizeHeadways({ routeId: 1, asOf: 'x', samples: [], stats: { count: 0 } })
    expect(h.stats).toEqual({ count: 0, meanHeadwaySec: null, cv: null, meanWaitSec: null })
    expect(h.directionId).toBeNull()
  })

  it('returns an empty list for a non-array routes payload', async () => {
    mockGet.mockResolvedValue({ data: null })
    expect(await dispatchService.getRoutes()).toEqual([])
  })

  it('reads the twin vehicles for a route', async () => {
    mockGet.mockResolvedValue({ status: 200, data: [{ vehicleId: 'A' }] })
    const res = await dispatchService.getVehicles(3)
    expect(mockGet).toHaveBeenCalledWith('/twin/vehicles', expect.objectContaining({ params: { routeId: 3 } }))
    expect(res.state === 'ok' && res.data).toHaveLength(1)
  })
})
