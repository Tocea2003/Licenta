/**
 * Geometrie pură pentru diagrama Marey (stage 4D): x = timp (secunde de la începutul zilei de serviciu),
 * y = distanța pe traseul canonic (m). Fără DOM, fără Vue: totul e testabil.
 */
import type {
  BunchingEvent,
  BunchingSeverity,
  CanonicalStop,
  HeadwaySample,
  RouteTrajectories,
  TrajectorySample,
} from '@/types/dispatch'

export interface Point {
  t: number
  d: number
}

export interface LinearScale {
  (v: number): number
  invert(px: number): number
  domain: [number, number]
  range: [number, number]
}

export const BUCHAREST_TZ = 'Europe/Bucharest'

/** Scară liniară; domeniu degenerat (min == max) se mapează la mijlocul intervalului. */
export function linearScale(domain: [number, number], range: [number, number]): LinearScale {
  const [d0, d1] = domain
  const [r0, r1] = range
  const span = d1 - d0
  const fn = ((v: number) => (span === 0 ? (r0 + r1) / 2 : r0 + ((v - d0) / span) * (r1 - r0))) as LinearScale
  fn.invert = (px: number) => (r1 === r0 ? d0 : d0 + ((px - r0) / (r1 - r0)) * span)
  fn.domain = domain
  fn.range = range
  return fn
}

/** Offset-ul fusului orar (ms) față de UTC la instantul dat. */
function tzOffsetMs(instantMs: number, timeZone: string): number {
  const parts = new Intl.DateTimeFormat('en-US', {
    timeZone,
    hourCycle: 'h23',
    year: 'numeric',
    month: '2-digit',
    day: '2-digit',
    hour: '2-digit',
    minute: '2-digit',
    second: '2-digit',
  }).formatToParts(new Date(instantMs))
  const get = (type: string) => Number(parts.find((p) => p.type === type)?.value)
  const asUtc = Date.UTC(get('year'), get('month') - 1, get('day'), get('hour'), get('minute'), get('second'))
  return asUtc - Math.floor(instantMs / 1000) * 1000
}

/** Momentul unix (secunde) al miezului nopții locale din `serviceDate` (yyyy-MM-dd). */
export function serviceDayStartUnix(serviceDate: string, timeZone = BUCHAREST_TZ): number | null {
  const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(serviceDate)
  if (!m) return null
  const guess = Date.UTC(Number(m[1]), Number(m[2]) - 1, Number(m[3]))
  let result = guess - tzOffsetMs(guess, timeZone)
  // a doua trecere acoperă zilele în care offset-ul se schimbă (DST)
  result = guess - tzOffsetMs(result, timeZone)
  return Math.round(result / 1000)
}

/** Secunde unix → secunde de la începutul zilei de serviciu. */
export const unixToServiceSec = (unix: number, dayStartUnix: number): number => unix - dayStartUnix

/** Pragurile unei „pauze” într-o traiectorie: salt în timp sau mers înapoi (cursă nouă / reset de potrivire). */
export interface GapOptions {
  maxGapSec: number
  maxBackwardM: number
}
export const DEFAULT_GAP: GapOptions = { maxGapSec: 90, maxBackwardM: 150 }

/** Împarte o serie de puncte în segmente continue; segmentele cu un singur punct sunt păstrate (pot fi desenate ca punct). */
export function splitOnGaps(points: Point[], opts: GapOptions = DEFAULT_GAP): Point[][] {
  const segments: Point[][] = []
  let current: Point[] = []
  for (const p of points) {
    const prev = current[current.length - 1]
    if (prev && (p.t - prev.t > opts.maxGapSec || prev.d - p.d > opts.maxBackwardM || p.t < prev.t)) {
      segments.push(current)
      current = []
    }
    current.push(p)
  }
  if (current.length) segments.push(current)
  return segments
}

/** Traiectorie observată (unix) → puncte în secunde de serviciu, sortate și fără valori invalide. */
export function trajectoryToPoints(samples: TrajectorySample[], dayStartUnix: number): Point[] {
  return samples
    .filter((s) => Number.isFinite(s.unixTime) && Number.isFinite(s.distanceAlongM))
    .map((s) => ({ t: unixToServiceSec(s.unixTime, dayStartUnix), d: s.distanceAlongM }))
    .sort((a, b) => a.t - b.t)
}

/** Interpolează distanța la momentul `t` (null în afara seriei). */
export function distanceAt(points: Point[], t: number): number | null {
  const first = points[0]
  const last = points[points.length - 1]
  if (!first || !last || t < first.t || t > last.t) return null
  for (let i = 1; i < points.length; i++) {
    const a = points[i - 1]
    const b = points[i]
    if (!a || !b) continue
    if (t <= b.t) {
      if (b.t === a.t) return b.d
      return a.d + ((t - a.t) / (b.t - a.t)) * (b.d - a.d)
    }
  }
  return last.d
}

/** Decupează seria la [from, to] cu puncte interpolate la capete. */
export function clipPoints(points: Point[], from: number, to: number): Point[] {
  const firstPoint = points[0]
  const lastPoint = points[points.length - 1]
  if (!firstPoint || !lastPoint || to < from) return []
  const lo = Math.max(from, firstPoint.t)
  const hi = Math.min(to, lastPoint.t)
  if (hi < lo) return []
  const out: Point[] = []
  const dLo = distanceAt(points, lo)
  if (dLo !== null) out.push({ t: lo, d: dLo })
  for (const p of points) if (p.t > lo && p.t < hi) out.push(p)
  const dHi = distanceAt(points, hi)
  if (dHi !== null && hi > lo) out.push({ t: hi, d: dHi })
  return out
}

/** `M x y L x y …` (coordonatele rotunjite la 0.1 px pentru DOM mai mic). */
export function toPath(points: Point[], x: (t: number) => number, y: (d: number) => number): string {
  const r = (n: number) => Math.round(n * 10) / 10
  return points.map((p, i) => `${i === 0 ? 'M' : 'L'}${r(x(p.t))} ${r(y(p.d))}`).join(' ')
}

/** O pereche (lider, urmăritor) de evidențiat, pe un interval de timp în secunde de serviciu. */
export interface BunchedInterval {
  leaderVehicleId: string
  followerVehicleId: string
  fromSec: number
  toSec: number
  severity: Exclude<BunchingSeverity, 'none'>
}

export const FALLBACK_HIGHLIGHT_SEC = 5 * 60

/**
 * Intervalele de evidențiat: episoadele din istoric (deschise = până la `nowSec`), iar pentru perechile
 * semnalate acum fără episod cunoscut, ultimele `FALLBACK_HIGHLIGHT_SEC` secunde.
 */
export function bunchedIntervals(
  samples: HeadwaySample[],
  events: BunchingEvent[],
  dayStartUnix: number,
  nowSec: number,
): BunchedInterval[] {
  const out: BunchedInterval[] = []
  const covered = new Set<string>()
  const key = (l: string, f: string) => `${l}|${f}`

  for (const e of events) {
    const open = e.endedAt === null || e.endedAt === undefined
    out.push({
      leaderVehicleId: e.leaderVehicleId,
      followerVehicleId: e.followerVehicleId,
      fromSec: unixToServiceSec(e.startedAt, dayStartUnix),
      toSec: open ? nowSec : unixToServiceSec(e.endedAt as number, dayStartUnix),
      severity: e.maxSeverity,
    })
    if (open) covered.add(key(e.leaderVehicleId, e.followerVehicleId))
  }

  for (const s of samples) {
    if (s.severity === 'none') continue
    if (covered.has(key(s.leaderVehicleId, s.followerVehicleId))) continue
    out.push({
      leaderVehicleId: s.leaderVehicleId,
      followerVehicleId: s.followerVehicleId,
      fromSec: nowSec - FALLBACK_HIGHLIGHT_SEC,
      toSec: nowSec,
      severity: s.severity,
    })
  }
  return out.filter((i) => i.toSec >= i.fromSec)
}

/** Segmentele (clip) unui vehicul care cad în intervalele în care e lider sau urmăritor al unei perechi evidențiate. */
export function highlightedSegments(vehicleId: string, points: Point[], intervals: BunchedInterval[], opts: GapOptions = DEFAULT_GAP): Point[][] {
  const out: Point[][] = []
  for (const iv of intervals) {
    if (iv.leaderVehicleId !== vehicleId && iv.followerVehicleId !== vehicleId) continue
    for (const seg of splitOnGaps(points, opts)) {
      const clipped = clipPoints(seg, iv.fromSec, iv.toSec)
      if (clipped.length >= 2) out.push(clipped)
    }
  }
  return out
}

/** Alege o treaptă „rotundă” de timp astfel încât să încapă cel mult `maxTicks` gradații. */
export function niceTimeStep(spanSec: number, maxTicks = 8): number {
  const steps = [60, 120, 300, 600, 900, 1800, 3600, 7200, 14400]
  for (const s of steps) if (spanSec / s <= maxTicks) return s
  return 14400
}

export function timeTicks(domain: [number, number], maxTicks = 8): number[] {
  const [a, b] = domain
  if (b <= a) return []
  const step = niceTimeStep(b - a, maxTicks)
  const out: number[] = []
  for (let t = Math.ceil(a / step) * step; t <= b; t += step) out.push(t)
  return out
}

/** HH:MM dintr-un număr de secunde de serviciu (24:30 → 00:30). */
export function formatClock(sec: number): string {
  const s = ((Math.round(sec) % 86400) + 86400) % 86400
  const hh = String(Math.floor(s / 3600)).padStart(2, '0')
  const mm = String(Math.floor((s % 3600) / 60)).padStart(2, '0')
  return `${hh}:${mm}`
}

/** Păstrează doar etichetele care nu se suprapun (distanță minimă în px între două etichete vizibile). */
export function thinLabels<T extends { y: number }>(items: T[], minGapPx: number): Array<T & { visible: boolean }> {
  let lastY = Number.NEGATIVE_INFINITY
  return items.map((it) => {
    const visible = it.y - lastY >= minGapPx
    if (visible) lastY = it.y
    return { ...it, visible }
  })
}

/** Fereastra de timp vizibilă (minute), centrată pe „acum”; implicit now−45 … now+45. */
export const DEFAULT_WINDOW_MIN = 90
export const WINDOW_OPTIONS_MIN = [30, 60, 90, 120] as const

export interface MareyOptions {
  width: number
  height?: number
  /** secunde unix „acum”, pentru linia curentă și fereastra vizibilă */
  nowUnix: number
  /** lățimea ferestrei de timp în minute, centrată pe „acum” (implicit `DEFAULT_WINDOW_MIN`) */
  windowMin?: number
  /** deplasare de ceas (minute) pentru demo-uri cu `Twin:ClockOffsetMinutes` */
  clockOffsetMin?: number
  samples?: HeadwaySample[]
  events?: BunchingEvent[]
  /** suprascrie fereastra calculată din `windowMin` (secunde de serviciu) */
  fallbackWindowSec?: [number, number]
}

/**
 * Marcaj desenat peste traiectorie: `current` = ultima poziție observată (punct pe polilinie),
 * `single` = punct izolat (un vehicul cu un singur punct sau un punct rămas singur după o pauză).
 */
export interface MareyDot {
  x: number
  y: number
  kind: 'current' | 'single'
}

export interface MareyVehicle {
  vehicleId: string
  tripId: string | null
  paths: string[]
  dots: MareyDot[]
  /** segmentele evidențiate (ambră) ale vehiculului */
  highlights: string[]
  bunched: boolean
}

export interface MareyModel {
  width: number
  height: number
  plot: { left: number; top: number; right: number; bottom: number }
  xDomain: [number, number]
  x: LinearScale
  y: LinearScale
  xTicks: Array<{ x: number; label: string }>
  yGrid: Array<{ y: number; label: string; stopId: number; visible: boolean }>
  scheduled: Array<{ tripId: string; path: string }>
  vehicles: MareyVehicle[]
  nowX: number | null
  isEmpty: boolean
  hasActual: boolean
}

const MARGIN = { top: 16, right: 16, bottom: 28, left: 150 }
const MIN_LABEL_GAP = 13

export function chartHeight(stopCount: number): number {
  return Math.min(720, Math.max(360, stopCount * 20 + MARGIN.top + MARGIN.bottom))
}

const round1 = (n: number) => Math.round(n * 10) / 10

export function buildMareyModel(data: RouteTrajectories | null, opts: MareyOptions): MareyModel {
  const stops: CanonicalStop[] = (data?.stops ?? []).filter((s) => Number.isFinite(s.distanceAlongM))
  const height = opts.height ?? chartHeight(stops.length)
  const plot = {
    left: MARGIN.left,
    top: MARGIN.top,
    right: Math.max(MARGIN.left + 1, opts.width - MARGIN.right),
    bottom: Math.max(MARGIN.top + 1, height - MARGIN.bottom),
  }

  const dayStart = data?.serviceDate ? serviceDayStartUnix(data.serviceDate) : null
  const offsetSec = (opts.clockOffsetMin ?? 0) * 60
  const empty: MareyModel = {
    width: opts.width,
    height,
    plot,
    xDomain: [0, 1],
    x: linearScale([0, 1], [plot.left, plot.right]),
    y: linearScale([0, 1], [plot.top, plot.bottom]),
    xTicks: [],
    yGrid: [],
    scheduled: [],
    vehicles: [],
    nowX: null,
    isEmpty: true,
    hasActual: false,
  }
  if (!data || dayStart === null || stops.length === 0) return empty

  // timpul real al observațiilor se deplasează cu offset-ul de ceas al twin-ului (demo)
  const base = dayStart - offsetSec
  const nowSec = unixToServiceSec(opts.nowUnix, base)

  const actual = (data.vehicles ?? []).map((v) => ({
    v,
    points: trajectoryToPoints(v.points ?? [], base),
  }))
  const hasActual = actual.some((a) => a.points.length > 0)

  // fereastra vizibilă e centrată pe „acum”: câteva minute de traiectorie reală rămân lizibile
  const windowSec = Math.max(60, (Number.isFinite(opts.windowMin) ? (opts.windowMin as number) : DEFAULT_WINDOW_MIN) * 60)
  const [lo, hi] = opts.fallbackWindowSec ?? [nowSec - windowSec / 2, nowSec + windowSec / 2]
  const xDomain: [number, number] = [lo, hi]

  const maxD = Math.max(...[data.shapeLengthM, ...stops.map((s) => s.distanceAlongM)].filter(Number.isFinite), 1)
  const x = linearScale(xDomain, [plot.left, plot.right])
  const y = linearScale([0, maxD], [plot.top, plot.bottom])

  const scheduled = (data.scheduled ?? [])
    .map((trip) => ({
      tripId: trip.tripId,
      points: (trip.points ?? [])
        .filter((p) => Number.isFinite(p.serviceSec) && Number.isFinite(p.distanceAlongM))
        .map((p) => ({ t: p.serviceSec, d: p.distanceAlongM })),
    }))
    .filter((trip) => {
      if (trip.points.length < 2) return false
      const first = trip.points[0]?.t ?? 0
      const last = trip.points[trip.points.length - 1]?.t ?? 0
      return last >= lo && first <= hi
    })
    .map((trip) => ({ tripId: trip.tripId, path: toPath(trip.points, x, y) }))

  // evidențierea se limitează la fereastra vizibilă: un episod în afara ei nu marchează vehiculul ca aglomerat
  const intervals = bunchedIntervals(opts.samples ?? [], opts.events ?? [], base, nowSec)
    .map((iv) => ({ ...iv, fromSec: Math.max(iv.fromSec, lo), toSec: Math.min(iv.toSec, hi) }))
    .filter((iv) => iv.toSec >= iv.fromSec)
  const vehicles: MareyVehicle[] = []
  for (const { v, points } of actual) {
    const lastObserved = points[points.length - 1]
    if (!lastObserved) continue
    const paths: string[] = []
    const dots: MareyDot[] = []
    for (const seg of splitOnGaps(points)) {
      const clipped = clipPoints(seg, lo, hi)
      const only = clipped[0]
      if (seg.length === 1) {
        // punct izolat: se desenează ca marcaj, nu ca liniuță
        if (only) dots.push({ x: round1(x(only.t)), y: round1(y(only.d)), kind: 'single' })
      } else if (clipped.length >= 2) {
        paths.push(toPath(clipped, x, y))
      }
    }
    // poziția curentă: ultimul punct real, doar dacă e în fereastră și nu e deja un punct izolat
    const lastIsolated = dots.some((d) => d.x === round1(x(lastObserved.t)) && d.y === round1(y(lastObserved.d)))
    if (lastObserved.t >= lo && lastObserved.t <= hi && !lastIsolated) {
      dots.push({ x: round1(x(lastObserved.t)), y: round1(y(lastObserved.d)), kind: 'current' })
    }
    if (paths.length === 0 && dots.length === 0) continue // tot ce a observat e în afara ferestrei
    const hl = highlightedSegments(v.vehicleId, points, intervals)
    vehicles.push({
      vehicleId: v.vehicleId,
      tripId: v.tripId,
      paths,
      dots,
      highlights: hl.map((s) => toPath(s, x, y)),
      bunched: hl.length > 0,
    })
  }

  const yGrid = thinLabels(
    stops.map((s) => ({ y: y(s.distanceAlongM), label: s.name, stopId: s.stopId })),
    MIN_LABEL_GAP,
  )
  const xTicks = timeTicks(xDomain).map((t) => ({ x: x(t), label: formatClock(t) }))
  const nowX = nowSec >= lo && nowSec <= hi ? x(nowSec) : null

  return {
    width: opts.width,
    height,
    plot,
    xDomain,
    x,
    y,
    xTicks,
    yGrid,
    scheduled,
    vehicles,
    nowX,
    isEmpty: scheduled.length === 0 && vehicles.length === 0,
    hasActual,
  }
}
