import { adminApi } from '@/services/adminService'
import type {
  BunchingEvent,
  ControlStatus,
  HeadwayStats,
  HoldAdvice,
  Resource,
  RouteHeadways,
  RouteOption,
  RouteTrajectories,
  TwinVehicle,
  WhatIfLine,
  WhatIfRequest,
  WhatIfResult,
} from '@/types/dispatch'

/** 2xx și 404 se întorc ca răspuns normal (404 = twin oprit / endpoint absent); restul aruncă (401 → login). */
const optionalStatus = (status: number) => (status >= 200 && status < 300) || status === 404

type Query = Record<string, string | number | undefined | null>

const cleanParams = (params: Query): Record<string, string | number> => {
  const out: Record<string, string | number> = {}
  for (const [k, v] of Object.entries(params)) {
    if (v !== undefined && v !== null) out[k] = v
  }
  return out
}

/** GET tolerant: 404 → `missing`, orice altă eroare → `error`, niciodată excepție. */
async function fetchResource<T>(url: string, params: Query, normalize: (raw: unknown) => T): Promise<Resource<T>> {
  try {
    const response = await adminApi.get(url, { params: cleanParams(params), validateStatus: optionalStatus })
    if (response.status === 404) return { state: 'missing' }
    return { state: 'ok', data: normalize(response.data) }
  } catch (e: unknown) {
    const err = e as { response?: { status?: number }; message?: string }
    if (err.response?.status === 404) return { state: 'missing' }
    return { state: 'error', message: err.message ?? 'Request failed' }
  }
}

const asArray = <T>(v: unknown): T[] => (Array.isArray(v) ? (v as T[]) : [])

export const emptyHeadwayStats = (): HeadwayStats => ({
  count: 0,
  meanHeadwaySec: null,
  cv: null,
  meanWaitSec: null,
})

export function normalizeTrajectories(raw: unknown): RouteTrajectories {
  const r = (raw ?? {}) as Partial<RouteTrajectories>
  return {
    routeId: r.routeId ?? 0,
    directionId: r.directionId ?? 0,
    serviceDate: r.serviceDate ?? null,
    shapeLengthM: r.shapeLengthM ?? 0,
    stops: asArray(r.stops),
    vehicles: asArray<RouteTrajectories['vehicles'][number]>(r.vehicles).map((v) => ({
      ...v,
      tripId: v.tripId ?? null,
      points: asArray(v.points),
    })),
    scheduled: asArray<RouteTrajectories['scheduled'][number]>(r.scheduled).map((s) => ({
      ...s,
      points: asArray(s.points),
    })),
  }
}

export function normalizeHeadways(raw: unknown): RouteHeadways {
  const r = (raw ?? {}) as Partial<RouteHeadways>
  return {
    routeId: r.routeId ?? 0,
    directionId: r.directionId ?? null,
    asOf: r.asOf ?? '',
    samples: asArray(r.samples),
    stats: { ...emptyHeadwayStats(), ...r.stats },
  }
}

/** SignalR/JSON omit câmpurile null: un `endedAt` lipsă înseamnă episod încă deschis. */
export function normalizeEvents(raw: unknown): BunchingEvent[] {
  return asArray<BunchingEvent>(raw).map((e) => ({ ...e, endedAt: e.endedAt ?? null }))
}

export function normalizeControl(raw: unknown): ControlStatus {
  const r = (raw ?? {}) as Partial<ControlStatus>
  return {
    enabled: r.enabled === true,
    policy: r.policy ?? null,
    advice: asArray<HoldAdvice>(r.advice).map((a) => ({ ...a, reason: a.reason ?? null })),
  }
}

export const dispatchService = {
  /** Lista de trasee pentru selector (endpoint public). */
  async getRoutes(): Promise<RouteOption[]> {
    const response = await adminApi.get('/Routes')
    return asArray<RouteOption>(response.data)
  },

  getTrajectories(routeId: number, directionId: number, minutes = 120): Promise<Resource<RouteTrajectories>> {
    return fetchResource(`/twin/routes/${routeId}/trajectories`, { directionId, minutes }, normalizeTrajectories)
  },

  getVehicles(routeId?: number): Promise<Resource<TwinVehicle[]>> {
    return fetchResource('/twin/vehicles', { routeId }, (raw) => asArray<TwinVehicle>(raw))
  },

  getHeadways(routeId: number, directionId?: number): Promise<Resource<RouteHeadways>> {
    return fetchResource(`/twin/routes/${routeId}/headways`, { directionId }, normalizeHeadways)
  },

  /** Intervalul e în secunde unix; fără from/to backend-ul întoarce ultimele 24 h, cele mai noi primele. */
  getBunchingEvents(routeId?: number, from?: number, to?: number): Promise<Resource<BunchingEvent[]>> {
    return fetchResource('/bunching/events', { from, to, routeId }, normalizeEvents)
  },

  /** Sfaturile de reținere, cele mai noi primele; `enabled: false` când controlul live e oprit. */
  getControlAdvice(routeId?: number): Promise<Resource<ControlStatus>> {
    return fetchResource('/control/advice', { routeId }, normalizeControl)
  },

  /** Stațiile liniei, pentru închiderea unei străzi. `missing` = fără serviciu în ziua de azi. */
  getWhatIfLine(routeId: number, directionId: number): Promise<Resource<WhatIfLine>> {
    return fetchResource('/whatif/line', { routeId, directionId }, (raw) => {
      const r = (raw ?? {}) as Partial<WhatIfLine>
      return { date: r.date ?? '', stops: asArray(r.stops) }
    })
  },

  /** Simulează schimbarea față de orarul de azi; mesajul serverului ajunge în `error` când cererea e greșită. */
  async runWhatIf(request: WhatIfRequest): Promise<Resource<WhatIfResult>> {
    try {
      const response = await adminApi.post('/whatif', request)
      return { state: 'ok', data: response.data as WhatIfResult }
    } catch (e: unknown) {
      const err = e as { response?: { status?: number; data?: { message?: string } }; message?: string }
      if (err.response?.status === 404) return { state: 'missing' }
      return { state: 'error', message: err.response?.data?.message ?? err.message ?? 'Request failed' }
    }
  },
}
