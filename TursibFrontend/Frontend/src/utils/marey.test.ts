import { describe, it, expect } from 'vitest'
import {
  buildMareyModel,
  DEFAULT_WINDOW_MIN,
  bunchedIntervals,
  clipPoints,
  distanceAt,
  formatClock,
  highlightedSegments,
  linearScale,
  serviceDayStartUnix,
  splitOnGaps,
  thinLabels,
  timeTicks,
  toPath,
  trajectoryToPoints,
} from '@/utils/marey'
import type { BunchingEvent, HeadwaySample, RouteTrajectories } from '@/types/dispatch'

// 2026-06-15 la Bucharest = UTC+3 (vară): miezul nopții local = 2026-06-14T21:00Z
const DAY = '2026-06-15'
const DAY_START = Date.UTC(2026, 5, 14, 21, 0, 0) / 1000

describe('linearScale', () => {
  it('maps the domain to the range and inverts', () => {
    const s = linearScale([0, 100], [10, 210])
    expect(s(0)).toBe(10)
    expect(s(50)).toBe(110)
    expect(s(100)).toBe(210)
    expect(s.invert(110)).toBe(50)
  })

  it('maps a degenerate domain to the middle of the range', () => {
    expect(linearScale([5, 5], [0, 100])(5)).toBe(50)
  })
})

describe('serviceDayStartUnix', () => {
  it('uses Bucharest summer time (UTC+3)', () => {
    expect(serviceDayStartUnix(DAY)).toBe(DAY_START)
  })

  it('uses Bucharest winter time (UTC+2)', () => {
    expect(serviceDayStartUnix('2026-01-15')).toBe(Date.UTC(2026, 0, 14, 22, 0, 0) / 1000)
  })

  it('handles the DST change day (midnight is still UTC+2 on 2026-03-29)', () => {
    expect(serviceDayStartUnix('2026-03-29')).toBe(Date.UTC(2026, 2, 28, 22, 0, 0) / 1000)
  })

  it('rejects malformed dates', () => {
    expect(serviceDayStartUnix('15.06.2026')).toBeNull()
  })
})

describe('trajectoryToPoints', () => {
  it('converts to service seconds, sorts and drops invalid samples', () => {
    const pts = trajectoryToPoints(
      [
        { unixTime: DAY_START + 120, distanceAlongM: 300 },
        { unixTime: DAY_START + 60, distanceAlongM: 100 },
        { unixTime: Number.NaN, distanceAlongM: 5 },
      ],
      DAY_START,
    )
    expect(pts).toEqual([
      { t: 60, d: 100 },
      { t: 120, d: 300 },
    ])
  })
})

describe('splitOnGaps', () => {
  it('splits on a long time gap', () => {
    const segs = splitOnGaps([
      { t: 0, d: 0 },
      { t: 5, d: 10 },
      { t: 500, d: 20 },
      { t: 505, d: 30 },
    ])
    expect(segs.map((s) => s.length)).toEqual([2, 2])
  })

  it('splits when the distance jumps backwards (trip change)', () => {
    const segs = splitOnGaps([
      { t: 0, d: 5000 },
      { t: 5, d: 5100 },
      { t: 10, d: 100 },
      { t: 15, d: 150 },
    ])
    expect(segs).toHaveLength(2)
  })

  it('tolerates small GPS jitter backwards', () => {
    expect(splitOnGaps([{ t: 0, d: 100 }, { t: 5, d: 60 }, { t: 10, d: 120 }])).toHaveLength(1)
  })

  it('returns no segments for empty input', () => {
    expect(splitOnGaps([])).toEqual([])
  })
})

describe('distanceAt / clipPoints', () => {
  const line = [
    { t: 0, d: 0 },
    { t: 100, d: 1000 },
    { t: 200, d: 1500 },
  ]

  it('interpolates and returns null outside the series', () => {
    expect(distanceAt(line, 50)).toBe(500)
    expect(distanceAt(line, 150)).toBe(1250)
    expect(distanceAt(line, -1)).toBeNull()
    expect(distanceAt(line, 201)).toBeNull()
  })

  it('clips with interpolated end points', () => {
    expect(clipPoints(line, 50, 150)).toEqual([
      { t: 50, d: 500 },
      { t: 100, d: 1000 },
      { t: 150, d: 1250 },
    ])
  })

  it('returns empty when the window misses the series', () => {
    expect(clipPoints(line, 300, 400)).toEqual([])
  })
})

describe('toPath', () => {
  it('builds an SVG path', () => {
    expect(toPath([{ t: 0, d: 0 }, { t: 10, d: 5 }], (t) => t * 2, (d) => d * 3)).toBe('M0 0 L20 15')
  })
})

describe('time axis helpers', () => {
  it('formats clock times and wraps past midnight', () => {
    expect(formatClock(8 * 3600 + 5 * 60)).toBe('08:05')
    expect(formatClock(24 * 3600 + 30 * 60)).toBe('00:30')
  })

  it('produces round ticks inside the domain', () => {
    const ticks = timeTicks([8 * 3600 + 7 * 60, 9 * 3600], 8)
    expect(ticks.length).toBeGreaterThan(0)
    expect(ticks.length).toBeLessThanOrEqual(8)
    expect(ticks.every((t) => t >= 8 * 3600 + 7 * 60 && t <= 9 * 3600)).toBe(true)
    expect(ticks.every((t) => t % 60 === 0)).toBe(true)
  })

  it('thins overlapping labels', () => {
    const out = thinLabels([{ y: 0 }, { y: 5 }, { y: 14 }, { y: 16 }, { y: 30 }], 13)
    expect(out.map((o) => o.visible)).toEqual([true, false, true, false, true])
  })
})

describe('bunchedIntervals / highlightedSegments', () => {
  const nowSec = 9 * 3600
  const sample = (l: string, f: string, severity: HeadwaySample['severity']): HeadwaySample => ({
    leaderVehicleId: l,
    followerVehicleId: f,
    leaderTripId: null,
    followerTripId: null,
    distanceHeadwayM: 100,
    timeHeadwaySec: 30,
    scheduledHeadwaySec: 600,
    ratio: 0.05,
    severity,
  })
  const ev = (over: Partial<BunchingEvent>): BunchingEvent => ({
    id: 'e1',
    routeId: 1,
    directionId: 0,
    leaderVehicleId: 'A',
    followerVehicleId: 'B',
    startedAt: DAY_START + nowSec - 600,
    endedAt: null,
    minRatio: 0.1,
    minDistanceM: 80,
    maxSeverity: 'bunched',
    ...over,
  })

  it('uses open episodes up to now and suppresses the fallback for the same pair', () => {
    const iv = bunchedIntervals([sample('A', 'B', 'bunched')], [ev({})], DAY_START, nowSec)
    expect(iv).toHaveLength(1)
    expect(iv[0]).toMatchObject({ fromSec: nowSec - 600, toSec: nowSec, severity: 'bunched' })
  })

  it('closes finished episodes at endedAt', () => {
    const iv = bunchedIntervals([], [ev({ endedAt: DAY_START + nowSec - 300 })], DAY_START, nowSec)
    expect(iv[0]?.toSec).toBe(nowSec - 300)
  })

  it('falls back to the last minutes for flagged pairs without an episode and ignores severity none', () => {
    const iv = bunchedIntervals([sample('A', 'B', 'warning'), sample('C', 'D', 'none')], [], DAY_START, nowSec)
    expect(iv).toHaveLength(1)
    expect(iv[0]).toMatchObject({ leaderVehicleId: 'A', followerVehicleId: 'B', severity: 'warning', toSec: nowSec })
  })

  it('clips a vehicle trajectory to the highlighted interval (leader and follower)', () => {
    const pts = [
      { t: 0, d: 0 },
      { t: 60, d: 600 },
      { t: 120, d: 1200 },
    ]
    const iv = [{ leaderVehicleId: 'A', followerVehicleId: 'B', fromSec: 30, toSec: 90, severity: 'bunched' as const }]
    const segs = highlightedSegments('B', pts, iv)
    expect(segs).toEqual([[{ t: 30, d: 300 }, { t: 60, d: 600 }, { t: 90, d: 900 }]])
    expect(highlightedSegments('A', pts, iv)).toHaveLength(1)
    expect(highlightedSegments('Z', pts, iv)).toEqual([])
  })
})

describe('buildMareyModel', () => {
  const nowUnix = DAY_START + 8 * 3600 + 30 * 60
  const data: RouteTrajectories = {
    routeId: 1,
    directionId: 0,
    serviceDate: DAY,
    shapeLengthM: 2000,
    stops: [
      { stopId: 1, name: 'A', distanceAlongM: 0 },
      { stopId: 2, name: 'B', distanceAlongM: 1000 },
      { stopId: 3, name: 'C', distanceAlongM: 2000 },
    ],
    scheduled: [
      { tripId: 's1', points: [{ serviceSec: 8 * 3600, distanceAlongM: 0 }, { serviceSec: 8 * 3600 + 2400, distanceAlongM: 2000 }] },
      { tripId: 'far', points: [{ serviceSec: 20 * 3600, distanceAlongM: 0 }, { serviceSec: 20 * 3600 + 900, distanceAlongM: 2000 }] },
    ],
    vehicles: [
      {
        vehicleId: 'A',
        tripId: 's1',
        points: [
          { unixTime: DAY_START + 8 * 3600 + 1500, distanceAlongM: 500 },
          { unixTime: DAY_START + 8 * 3600 + 1505, distanceAlongM: 520 },
          { unixTime: DAY_START + 8 * 3600 + 1900, distanceAlongM: 900 }, // pauză lungă
          { unixTime: DAY_START + 8 * 3600 + 1905, distanceAlongM: 920 },
        ],
      },
      { vehicleId: 'B', tripId: 's1', points: [{ unixTime: DAY_START + 8 * 3600 + 1500, distanceAlongM: 100 }, { unixTime: DAY_START + 8 * 3600 + 1505, distanceAlongM: 130 }] },
    ],
  }

  it('is empty without data or stops', () => {
    expect(buildMareyModel(null, { width: 800, nowUnix }).isEmpty).toBe(true)
    expect(buildMareyModel({ ...data, stops: [] }, { width: 800, nowUnix }).isEmpty).toBe(true)
  })

  it('builds one grid line per stop, drops far-away scheduled trips and splits gaps', () => {
    const m = buildMareyModel(data, { width: 800, nowUnix })
    expect(m.yGrid).toHaveLength(3)
    expect(m.yGrid[0]?.y).toBe(m.plot.top)
    expect(m.yGrid[2]?.y).toBe(m.plot.bottom)
    expect(m.scheduled.map((s) => s.tripId)).toEqual(['s1'])
    const a = m.vehicles.find((v) => v.vehicleId === 'A')!
    expect(a.paths).toHaveLength(2)
    expect(m.hasActual).toBe(true)
    expect(m.nowX).not.toBeNull()
  })

  it('highlights the vehicles of a bunched pair only', () => {
    const samples: HeadwaySample[] = [
      {
        leaderVehicleId: 'A',
        followerVehicleId: 'B',
        leaderTripId: 's1',
        followerTripId: 's1',
        distanceHeadwayM: 100,
        timeHeadwaySec: 20,
        scheduledHeadwaySec: 600,
        ratio: 0.03,
        severity: 'bunched',
      },
    ]
    const m = buildMareyModel(data, { width: 800, nowUnix: DAY_START + 8 * 3600 + 1505, samples })
    expect(m.vehicles.every((v) => v.bunched)).toBe(true)
    const none = buildMareyModel(data, { width: 800, nowUnix })
    expect(none.vehicles.some((v) => v.bunched)).toBe(false)
  })

  it('applies the clock offset to observed samples', () => {
    const shifted = buildMareyModel(data, { width: 800, nowUnix, clockOffsetMin: 60 })
    const plain = buildMareyModel(data, { width: 800, nowUnix })
    expect(shifted.xDomain[0]).toBe(plain.xDomain[0] + 3600)
  })
})

describe('buildMareyModel visible window', () => {
  const nowUnix = DAY_START + 8 * 3600 + 30 * 60
  const nowSec = 8 * 3600 + 30 * 60
  const at = (secFromDayStart: number) => DAY_START + secFromDayStart
  const base: RouteTrajectories = {
    routeId: 1,
    directionId: 0,
    serviceDate: DAY,
    shapeLengthM: 2000,
    stops: [
      { stopId: 1, name: 'A', distanceAlongM: 0 },
      { stopId: 2, name: 'B', distanceAlongM: 2000 },
    ],
    scheduled: [],
    vehicles: [],
  }
  const withVehicles = (vehicles: RouteTrajectories['vehicles']): RouteTrajectories => ({ ...base, vehicles })

  it('defaults to now-45 .. now+45 minutes and honours windowMin', () => {
    const m = buildMareyModel(base, { width: 800, nowUnix })
    expect(DEFAULT_WINDOW_MIN).toBe(90)
    expect(m.xDomain).toEqual([nowSec - 45 * 60, nowSec + 45 * 60])
    const w30 = buildMareyModel(base, { width: 800, nowUnix, windowMin: 30 })
    expect(w30.xDomain).toEqual([nowSec - 15 * 60, nowSec + 15 * 60])
    const w120 = buildMareyModel(base, { width: 800, nowUnix, windowMin: 120 })
    expect(w120.xDomain[1] - w120.xDomain[0]).toBe(7200)
    expect(w120.nowX).toBeCloseTo((w120.plot.left + w120.plot.right) / 2, 5)
  })

  it('clips a polyline at the window edge and drops vehicles entirely outside it', () => {
    const m = buildMareyModel(
      withVehicles([
        {
          vehicleId: 'in',
          tripId: null,
          // window 30 starts at now-15 min; the first sample is before it, gaps stay <= 90 s
          points: [
            { unixTime: at(nowSec - 16 * 60), distanceAlongM: 0 },
            { unixTime: at(nowSec - 16 * 60 + 90), distanceAlongM: 600 },
            { unixTime: at(nowSec - 16 * 60 + 180), distanceAlongM: 1000 },
          ],
        },
        { vehicleId: 'old', tripId: null, points: [{ unixTime: at(nowSec - 3600), distanceAlongM: 0 }, { unixTime: at(nowSec - 3000), distanceAlongM: 500 }] },
      ]),
      { width: 800, nowUnix, windowMin: 30 },
    )
    expect(m.vehicles.map((v) => v.vehicleId)).toEqual(['in'])
    const xs = (m.vehicles[0]?.paths[0] ?? '').match(/[ML](-?\d+(\.\d+)?) /g)!.map((t) => Number(t.slice(1)))
    expect(Math.min(...xs)).toBeCloseTo(m.plot.left, 0)
    expect(m.hasActual).toBe(true)
  })

  it('draws a vehicle with a single point as a visible marker, not an invisible line', () => {
    const m = buildMareyModel(
      withVehicles([{ vehicleId: 'solo', tripId: null, points: [{ unixTime: at(nowSec - 120), distanceAlongM: 800 }] }]),
      { width: 800, nowUnix },
    )
    const v = m.vehicles[0]!
    expect(v.paths).toEqual([])
    expect(v.dots).toHaveLength(1)
    expect(v.dots[0]?.kind).toBe('single')
    expect(v.dots[0]?.x).toBeCloseTo(m.x(nowSec - 120), 0)
    expect(v.dots[0]?.y).toBeCloseTo(m.y(800), 0)
  })

  it('marks the latest position of a polyline as the current dot', () => {
    const m = buildMareyModel(
      withVehicles([
        {
          vehicleId: 'v',
          tripId: null,
          points: [
            { unixTime: at(nowSec - 120), distanceAlongM: 100 },
            { unixTime: at(nowSec - 60), distanceAlongM: 200 },
            { unixTime: at(nowSec), distanceAlongM: 300 },
          ],
        },
      ]),
      { width: 800, nowUnix },
    )
    const v = m.vehicles[0]!
    expect(v.paths).toHaveLength(1)
    expect(v.dots).toHaveLength(1)
    expect(v.dots[0]?.kind).toBe('current')
    expect(v.dots[0]?.x).toBeCloseTo(m.x(nowSec), 0)
    expect(v.dots[0]?.y).toBeCloseTo(m.y(300), 0)
  })

  it('does not draw a current dot when the last observation is outside the window', () => {
    const m = buildMareyModel(
      withVehicles([
        {
          vehicleId: 'v',
          tripId: null,
          points: [
            { unixTime: at(nowSec + 30 * 60), distanceAlongM: 100 },
            { unixTime: at(nowSec + 40 * 60), distanceAlongM: 200 },
          ],
        },
      ]),
      { width: 800, nowUnix, windowMin: 30 },
    )
    expect(m.vehicles).toHaveLength(0)
  })

  it('draws a dot for an isolated point after a gap and a separate current dot', () => {
    const m = buildMareyModel(
      withVehicles([
        {
          vehicleId: 'v',
          tripId: null,
          points: [
            { unixTime: at(nowSec - 600), distanceAlongM: 100 },
            { unixTime: at(nowSec - 590), distanceAlongM: 120 },
            { unixTime: at(nowSec - 100), distanceAlongM: 900 }, // singur după pauză
          ],
        },
      ]),
      { width: 800, nowUnix },
    )
    const v = m.vehicles[0]!
    expect(v.paths).toHaveLength(1)
    expect(v.dots.map((d) => d.kind)).toEqual(['single'])
  })

  it('limits amber highlights to the window and does not mark a vehicle bunched outside it', () => {
    const pts = (from: number) => [
      { unixTime: at(from), distanceAlongM: 100 },
      { unixTime: at(from + 60), distanceAlongM: 200 },
      { unixTime: at(from + 120), distanceAlongM: 300 },
    ]
    const data = withVehicles([
      { vehicleId: 'L', tripId: null, points: pts(nowSec - 180) },
      { vehicleId: 'F', tripId: null, points: pts(nowSec - 180) },
    ])
    const outside: BunchingEvent[] = [
      {
        id: 'e1',
        routeId: 1,
        directionId: 0,
        leaderVehicleId: 'L',
        followerVehicleId: 'F',
        startedAt: at(nowSec - 3 * 3600),
        endedAt: at(nowSec - 2 * 3600),
        minRatio: 0.1,
        minDistanceM: 50,
        maxSeverity: 'bunched',
      },
    ]
    const m = buildMareyModel(data, { width: 800, nowUnix, events: outside })
    expect(m.vehicles.every((v) => !v.bunched && v.highlights.length === 0)).toBe(true)

    // episod care începe înaintea ferestrei și continuă în ea: evidențierea nu depășește marginea stângă
    const straddling: BunchingEvent[] = [{ ...outside[0]!, startedAt: at(nowSec - 3 * 3600), endedAt: null }]
    const m2 = buildMareyModel(data, { width: 800, nowUnix, events: straddling, windowMin: 30 })
    expect(m2.vehicles.every((v) => v.bunched)).toBe(true)
    for (const v of m2.vehicles) {
      for (const h of v.highlights) {
        const xs = h.match(/[ML](-?\d+(\.\d+)?) /g)!.map((t) => Number(t.slice(1)))
        expect(Math.min(...xs)).toBeGreaterThanOrEqual(m2.plot.left - 0.1)
        expect(Math.max(...xs)).toBeLessThanOrEqual(m2.plot.right + 0.1)
      }
    }
  })

  it('survives vehicles with empty or missing points (no NaN anywhere)', () => {
    const data = withVehicles([
      { vehicleId: 'empty', tripId: null, points: [] },
      { vehicleId: 'missing', tripId: null, points: undefined as unknown as [] },
      { vehicleId: 'bad', tripId: null, points: [{ unixTime: Number.NaN, distanceAlongM: 5 }] },
      { vehicleId: 'ok', tripId: null, points: [{ unixTime: at(nowSec - 30), distanceAlongM: 10 }, { unixTime: at(nowSec), distanceAlongM: 20 }] },
    ])
    const m = buildMareyModel(data, { width: 800, nowUnix })
    expect(m.vehicles.map((v) => v.vehicleId)).toEqual(['ok'])
    expect(JSON.stringify(m)).not.toMatch(/NaN|Infinity/)
    const onlyEmpty = buildMareyModel(withVehicles([{ vehicleId: 'e', tripId: null, points: [] }]), { width: 800, nowUnix })
    expect(onlyEmpty.vehicles).toEqual([])
    expect(onlyEmpty.hasActual).toBe(false)
    expect(onlyEmpty.nowX).not.toBeNull()
  })
})
