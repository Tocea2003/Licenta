import { ref } from 'vue'

export type LocationProblem = 'denied' | 'unavailable' | null

/**
 * Locația pentru ecranul principal. `locateIfAllowed` nu deschide niciodată fereastra de permisiune:
 * aceasta apare doar la o apăsare a utilizatorului (`locate`).
 */
export function useHomeLocation(
  onFound: (lat: number, lon: number) => void,
  onSilentFound: (lat: number, lon: number) => void = onFound,
) {
  const locating = ref(false)
  const problem = ref<LocationProblem>(null)

  function request(found: (lat: number, lon: number) => void) {
    if (!navigator.geolocation) {
      problem.value = 'unavailable'
      return
    }
    if (locating.value) return
    locating.value = true
    navigator.geolocation.getCurrentPosition(
      position => {
        locating.value = false
        problem.value = null
        found(position.coords.latitude, position.coords.longitude)
      },
      error => {
        locating.value = false
        problem.value = error.code === error.PERMISSION_DENIED ? 'denied' : 'unavailable'
      },
      { enableHighAccuracy: true, timeout: 12_000, maximumAge: 60_000 },
    )
  }

  const locate = () => request(onFound)

  async function locateIfAllowed() {
    try {
      const status = await navigator.permissions?.query({ name: 'geolocation' })
      if (status?.state === 'granted') request(onSilentFound)
      else if (status?.state === 'denied') problem.value = 'denied'
    } catch {
      // fără Permissions API: așteptăm apăsarea utilizatorului
    }
  }

  return { locating, problem, locate, locateIfAllowed }
}
