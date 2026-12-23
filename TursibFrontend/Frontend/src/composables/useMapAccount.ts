// Contul afișat pe hartă (verificat periodic, ca să prindem autentificarea) și meniul lui.

import { computed, onActivated, onMounted, onUnmounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import type { MapMenuAction } from '@/components/map/MapControls.vue'
import { authService } from '@/services/adminService'

const AUTH_CHECK_MS = 2000

export interface MapAccountOptions {
  onToggleHistory: () => void
  /** favoritele cer cont */
  onLoginRequired: () => void
}

export function useMapAccount(options: MapAccountOptions) {
  const router = useRouter()
  const isAuthenticated = ref(false)
  const currentUser = ref<{ username: string; role: string } | null>(null)
  const isAdmin = computed(() => isAuthenticated.value && currentUser.value?.role?.toLowerCase() === 'admin')
  let timer: ReturnType<typeof setInterval> | null = null

  function checkAuthStatus() {
    isAuthenticated.value = authService.isAuthenticated()
    currentUser.value = authService.getUser()
  }

  onMounted(() => {
    checkAuthStatus()
    timer = setInterval(checkAuthStatus, AUTH_CHECK_MS)
  })
  onActivated(checkAuthStatus)
  onUnmounted(() => {
    if (timer) clearInterval(timer)
  })

  function logout() {
    authService.logout()
    isAuthenticated.value = false
    currentUser.value = null
  }

  function handleMenuAction(action: MapMenuAction) {
    const actions: Record<MapMenuAction, () => void> = {
      favorites: () => {
        if (!isAuthenticated.value) options.onLoginRequired()
        else void router.push('/favorites')
      },
      tickets: () => void router.push('/tickets'),
      statistics: () => void router.push('/statistics'),
      settings: () => void router.push('/settings'),
      history: options.onToggleHistory,
      admin: () => void router.push('/admin/routes'),
      login: () => void router.push('/login'),
      logout
    }
    actions[action]()
  }

  return { isAuthenticated, currentUser, isAdmin, handleMenuAction }
}
