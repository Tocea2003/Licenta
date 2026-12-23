import { describe, expect, it } from 'vitest'
import type { PlanResult } from '@/components/Sidebar.vue'
import {
  emptyMultimodalData,
  multimodalFromPlan,
  planBusLegs,
  planTransfers,
  transferFromAlternative,
  transferFromPlan,
  walkOnlyData,
} from './tripView'
import type { Alternative } from './tripAlternatives'

const stop = (id: number, name: string) => ({ id, name, latitude: 45, longitude: 24 })
const [A, B, C, D] = [stop(1, 'A'), stop(2, 'B'), stop(3, 'C'), stop(4, 'D')]
const stations = [A, B, C, D]
const segment = (routeId: number, endStationName: string) =>
  ({ routeId, routeNumber: `${routeId}`, routeName: '', color: `#00${routeId}`, startStationName: '', endStationName, stationCount: 4 })

const plan = (extra: Partial<PlanResult> = {}) => ({
  type: 'direct', route1Id: 1, route1Number: '1', route1Color: '', stationsBetween: 5,
  boardingStation: A, alightingStation: D, originName: 'Acasă', destName: 'Birou',
  busSegments: [],
  ...extra,
}) as unknown as PlanResult

describe('planBusLegs', () => {
  it('rides the only bus from boarding to alighting', () => {
    expect(planBusLegs(plan(), stations)).toEqual([{ routeId: 1, from: A, to: D }, null, null])
  })

  it('splits three buses at the transfer stops named by the segments', () => {
    const three = plan({ type: 'transfer', transferStation: B, busSegments: [segment(1, 'B'), segment(2, 'C'), segment(3, 'D')] })
    expect(planTransfers(three, stations)).toEqual({ first: B, second: C })
    expect(planBusLegs(three, stations)).toEqual([
      { routeId: 1, from: A, to: B }, { routeId: 2, from: B, to: C }, { routeId: 3, from: C, to: D },
    ])
  })

  it('skips legs without a known route and falls back to the plan ids', () => {
    const two = plan({ type: 'transfer', transferStation: B, route2Id: 7, busSegments: [segment(0, 'B')] })
    expect(planBusLegs(two, stations)).toEqual([{ routeId: 1, from: A, to: B }, { routeId: 7, from: B, to: D }, null])
  })
})

describe('panel data', () => {
  it('estimates two minutes per stop for a planned direct trip', () => {
    expect(multimodalFromPlan(plan({ walkToStartMinutes: 3 }))).toEqual({
      ...emptyMultimodalData(),
      startLocation: 'Acasă', endLocation: 'Birou', boardingStation: 'A', alightingStation: 'D',
      busLine: '1', busStationsList: ['A', 'D'], firstWalkTime: 3, busTime: 10, busStationsCount: 5,
    })
  })

  it('uses default colours and the second segment for a planned transfer', () => {
    const data = transferFromPlan(plan({
      type: 'transfer', transferStation: B, route1StationsCount: 3,
      busSegments: [segment(1, 'B'), { ...segment(2, 'D'), color: '' }],
    }), stations)
    expect(data).toMatchObject({
      route1Color: '#3b82f6', route2Number: '2', route2Color: '#10b981', route3Number: '', route3Color: '#dc2626',
      busTime1: 6, busTime2: 8, busTime3: 0, transferStation: B, transferStation2: null,
    })
  })

  it('describes a two-bus alternative without a transfer segment', () => {
    const route = {
      segments: [
        { type: 'bus', routeNumber: '1', duration: 4, startStation: A, endStation: B },
        { type: 'bus', routeNumber: '2', duration: 6, startStation: B, endStation: D },
      ],
    } as Alternative
    expect(transferFromAlternative(route, { yourLocation: 'Aici', theDestination: 'Acolo' })).toMatchObject({
      startName: 'Aici', endName: 'Acolo', boardingStation: A, transferStation: B, transferStation2: null,
      alightingStation: D, busTime1: 4, busTime2: 6,
    })
  })

  it('takes the walking distance and time of a walk-only choice', () => {
    const route = { segments: [{ type: 'walk', duration: 12, distance: 900 }] } as Alternative
    expect(walkOnlyData(route, { yourLocation: 'Aici', theDestination: '' }, 'Parc')).toMatchObject({
      startLocation: 'Aici', endLocation: 'Parc', firstWalkTime: 12, firstWalkDistance: 900, busColor: '',
    })
  })
})
