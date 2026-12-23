// Locația utilizatorului pe hartă: cerută cu butonul sau aflată în liniște, dacă e deja permisă.

import { nextTick, onMounted, ref, type Ref } from 'vue'
import { useHomeLocation } from '@/composables/useHomeLocation'
import { SIBIU } from '@/composables/useMapCamera'
import { haversineKm } from '@/utils/geo'

/** Cât de departe de centru mai considerăm că utilizatorul e în Sibiu. */
const SIBIU_RADIUS_KM = 15

export interface MapLocationOptions {
  isPhone: Ref<boolean>
  centerMap: (lat: number, lon: number, zoom: number) => void
  /** utilizatorul privește altceva, deci o locație nesolicitată nu mută harta */
  busy: () => boolean
  /** locație cerută de utilizator pe desktop: arătăm stațiile apropiate */
  onShowNearby: () => void
}

export function useMapLocation(options: MapLocationOptions) {
  const userLocation = ref<{ lat: number; lon: number } | null>(null)

  function handleLocationFound(lat: number, lon: number) {
    userLocation.value = { lat, lon }
    // Pe telefon stațiile apropiate sunt deja în panoul de jos, deci rămânem puțin mai depărtați
    const zoom = options.isPhone.value ? 16 : 18
    options.centerMap(lat, lon, zoom)

    // Reaplică centrul după ce markerul și layout-ul sunt actualizate
    void nextTick(() => {
      window.setTimeout(() => options.centerMap(lat, lon, zoom), 200)
    })

    if (!options.isPhone.value) options.onShowNearby()
  }

  /** O locație aflată fără să fie cerută mută harta doar dacă nu strică ce privește utilizatorul. */
  function applySilentLocation(lat: number, lon: number) {
    userLocation.value = { lat, lon }
    if (haversineKm(lat, lon, SIBIU[0], SIBIU[1]) < SIBIU_RADIUS_KM && !options.busy()) {
      options.centerMap(lat, lon, 16)
    }
  }

  const { locating, problem, locate, locateIfAllowed } = useHomeLocation(handleLocationFound, applySilentLocation)
  onMounted(() => {
    if (options.isPhone.value) void locateIfAllowed()
  })

  return { userLocation, locating, locationProblem: problem, locate, handleLocationFound }
}
