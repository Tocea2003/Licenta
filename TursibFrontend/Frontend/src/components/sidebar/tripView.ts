// Ce arată panoul de pe hartă pentru o călătorie.
import { minutesBetween, type TripLeg } from '@/utils/tripPlan'
import type { PlanResult } from '@/components/Sidebar.vue'

export type ViewLeg = TripLeg & {
  distanceM?: number
  /** Stațiile porțiunii, dacă le avem deja. */
  stationNames?: string[]
}

export interface TripView {
  destination: string
  /** "HH:MM" sau gol când nu știm ora. */
  departure: string
  arrival: string
  minutes: number | null
  estimated: boolean
  legs: ViewLeg[]
}

export const viewFromPlan = (plan: PlanResult): TripView => ({
  destination: plan.destName,
  departure: plan.departureTime,
  arrival: plan.arrivalTime,
  minutes: minutesBetween(plan.departureAt, plan.arrivalAt),
  estimated: plan.estimated,
  legs: plan.legs
})
