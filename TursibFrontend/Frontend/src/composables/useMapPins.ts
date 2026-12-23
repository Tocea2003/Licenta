// Pinul plasat de utilizator pe hartă (cu adresa lui) și adresa aleasă din căutare.

import { ref, type Ref } from 'vue'
import { useFavorites } from '@/composables/useFavorites'
import type { NoticeType } from '@/composables/useMapNotices'
import { reverseGeocode } from '@/services/geocodingService'

export interface NamedPoint {
  lat: number
  lon: number
  name: string
}

export interface MapPinOptions {
  isAuthenticated: Ref<boolean>
  notify: (message: string, type: NoticeType) => void
  /** „Navighează aici” și „Plecare de aici” */
  onDestination: (place: NamedPoint) => void
  onOrigin: (place: NamedPoint) => void
  t: (key: string) => string
}

export function useMapPins(options: MapPinOptions) {
  const { t, notify } = options
  const pinnedLocation = ref<NamedPoint | null>(null)
  const selectedAddress = ref<NamedPoint | null>(null)
  const { addFavorite } = useFavorites()

  async function dropPin(lat: number, lon: number) {
    pinnedLocation.value = { lat, lon, name: t('loadingAddress') }
    const address = await reverseGeocode(lat, lon)
    pinnedLocation.value = { lat, lon, name: address }
  }

  function closePin() {
    pinnedLocation.value = null
  }

  /** Scoate pinul de pe hartă și îl dă mai departe. */
  function take(receive: (place: NamedPoint) => void) {
    const pin = pinnedLocation.value
    if (!pin) return
    const place = { lat: pin.lat, lon: pin.lon, name: pin.name }
    pinnedLocation.value = null
    receive(place)
  }

  async function addPinToFavorites() {
    const pin = pinnedLocation.value
    if (!pin) return
    if (!options.isAuthenticated.value) {
      notify(t('loginRequired'), 'error')
      return
    }
    const result = await addFavorite({
      name: pin.name,
      address: pin.name,
      lat: pin.lat,
      lon: pin.lon,
      type: 'custom',
      icon: 'pin'
    })
    if (result) notify(t('addedToFavorites'), 'success')
    pinnedLocation.value = null
  }

  return {
    pinnedLocation,
    selectedAddress,
    dropPin,
    closePin,
    navigateToPin: () => take(options.onDestination),
    departFromPin: () => take(options.onOrigin),
    addPinToFavorites
  }
}
