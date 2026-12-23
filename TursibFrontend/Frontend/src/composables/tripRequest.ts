// „Mergi aici” din favorite sau din pagina stației: panoul de planificare preia cererea.
import { shallowRef } from 'vue'

export interface TripPlace {
  name: string
  lat: number
  lon: number
  /** Dacă destinația e chiar o stație. */
  stationId?: number
}

export const tripRequest = shallowRef<TripPlace | null>(null)

export const requestTripTo = (place: TripPlace) => { tripRequest.value = place }
