// Culorile și numerele liniilor. Aceeași cerere spune și dacă serverul răspunde.

import { computed, onMounted, ref } from 'vue'
import apiService from '@/services/apiService'
import { useApiHealth } from '@/composables/useApiHealth'

export function useRouteCatalog(stationCount: () => number) {
  const routeColors = ref<Record<number, string>>({})
  const routeNumbers = ref<Record<number, string>>({})

  // Culorile din cache apar imediat; răspunsul API le actualizează
  try {
    const cachedColors = localStorage.getItem('routeColors.v2')
    if (cachedColors) routeColors.value = JSON.parse(cachedColors)
  } catch {
    // cache stricat: așteptăm API-ul
  }

  const { state: apiState, hadFailure, check: checkApi } = useApiHealth(async () => {
    const routes = await apiService.getRoutes()
    const colors: Record<number, string> = {}
    const numbers: Record<number, string> = {}
    for (const route of routes) {
      if (route.color) colors[route.id] = route.color
      numbers[route.id] = route.routeNumber
    }
    routeColors.value = colors
    routeNumbers.value = numbers
    localStorage.setItem('routeColors.v2', JSON.stringify(colors))
  })
  onMounted(() => void checkApi())

  // Stațiile vin din HomeView; dacă au eșuat cât serverul era oprit, doar o reîncărcare le aduce
  const needsReload = computed(() => apiState.value === 'ok' && hadFailure.value && stationCount() === 0)

  return { routeColors, routeNumbers, apiState, checkApi, needsReload }
}
