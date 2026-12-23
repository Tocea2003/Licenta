<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { useOnboarding } from '@/composables/useOnboarding'
import { useStatistics } from '@/composables/useStatistics'
import { useLanguage } from '@/composables/useLanguage'
import OnboardingTutorial from '@/components/OnboardingTutorial.vue'
import HomeView from '@/views/HomeView.vue'
import BottomNav from '@/components/BottomNav.vue'
import AppBar from '@/components/shell/AppBar.vue'
import type { ShellPlace } from '@/components/shell/ShellSearch.vue'
import { PHONE_QUERY, useMediaQuery } from '@/composables/useMediaQuery'
import type { Station } from '@/services/apiService'
import '@/assets/pages.css'
import { X } from 'lucide-vue-next'

const { t } = useLanguage()

const { showOnboarding } = useOnboarding()
const { addTimeUsed } = useStatistics()
const route = useRoute()
const router = useRouter()

let sessionTimer: number | null = null
onMounted(() => {
  sessionTimer = window.setInterval(() => addTimeUsed(1), 60000)
})
onUnmounted(() => {
  if (sessionTimer) clearInterval(sessionTimer)
})

// Routes that replace the map entirely (full-page)
const FULL_PAGE_PREFIXES = ['/admin', '/loginadmin', '/login', '/signup']

const isFullPageRoute = computed(() =>
  FULL_PAGE_PREFIXES.some(p => route.path === p || route.path.startsWith(p + '/'))
)

// Secondary app routes show as a panel over the map
const isPanelRoute = computed(() =>
  !isFullPageRoute.value && route.path !== '/'
)

function goHome() {
  router.push('/')
}

// Pe ecrane late: bară de sus, iar paginile iau locul panoului din stânga. Telefonul rămâne ca înainte.
const isPhone = useMediaQuery(PHONE_QUERY)
const showShell = computed(() => !isFullPageRoute.value && !isPhone.value)

const homeRef = ref<InstanceType<typeof HomeView> | null>(null)

const showStation = async (station: Station) => {
  await router.push(`/station/${station.id}`)
  homeRef.value?.showAddress({ lat: station.latitude, lon: station.longitude, name: station.name })
}
const showLine = async (routeId: number) => {
  await router.push('/')
  homeRef.value?.showLine(routeId)
}
const showPlace = async (place: ShellPlace) => {
  await router.push('/')
  homeRef.value?.showAddress(place)
}

// Titlul din bara panoului apare după ce titlul paginii a ieșit din ecran
const PANEL_TITLES: Record<string, string> = {
  favorites: 'favorites',
  stationDetails: 'stationLabel',
  settings: 'settings',
  statistics: 'statistics',
  about: 'aboutApp',
  tickets: 'tickets',
  'ticket-checkout': 'buyTicket'
}
const panelTitle = computed(() => {
  const key = PANEL_TITLES[String(route.name)]
  return key ? t(key) : ''
})

const sheet = ref<HTMLElement | null>(null)
const scrolled = ref(false)
const onSheetScroll = () => { scrolled.value = (sheet.value?.scrollTop ?? 0) > 56 }

// Fiecare pagină din panou începe de sus
watch(() => route.path, async () => {
  scrolled.value = false
  await nextTick()
  if (sheet.value) sheet.value.scrollTop = 0
})

// Focusul intră în panou la deschidere și se întoarce de unde a plecat
let returnFocusTo: HTMLElement | null = null
watch(isPanelRoute, async open => {
  if (open) {
    returnFocusTo = document.activeElement as HTMLElement | null
    await nextTick()
    sheet.value?.focus({ preventScroll: true })
  } else {
    await nextTick()
    // Pe ecrane late pagina nu e modală: dacă focusul e deja în altă parte, rămâne acolo
    const active = document.activeElement
    if (!active || active === document.body || active.closest('.panel-overlay')) {
      returnFocusTo?.focus?.({ preventScroll: true })
    }
  }
}, { immediate: true })

const onKeydown = (event: KeyboardEvent) => {
  if (event.key !== 'Escape' || event.defaultPrevented) return
  if (isPanelRoute.value && !showOnboarding.value) goHome()
}
onMounted(() => window.addEventListener('keydown', onKeydown))
onUnmounted(() => window.removeEventListener('keydown', onKeydown))

</script>

<template>
  <OnboardingTutorial
    v-if="!isFullPageRoute"
    :show="showOnboarding"
    @close="showOnboarding = false"
  />

  <AppBar
    v-if="showShell"
    :tab="homeRef?.activeTab ?? 'plan'"
    :stations="homeRef?.stations ?? []"
    :stations-status="homeRef?.stationsStatus ?? 'loading'"
    @station="showStation"
    @line="showLine"
    @place="showPlace"
    @retry-stations="homeRef?.retryStations()"
  />

  <!-- Map always visible in background for all non-admin/auth routes.
       `inert` cât timp panoul de pe telefon e deschis, ca focusul să nu ajungă în spatele lui;
       pe ecrane late harta rămâne folosibilă lângă pagină. -->
  <HomeView
    v-if="!isFullPageRoute"
    ref="homeRef"
    class="map-background"
    :class="{ 'map-background--shell': showShell }"
    :inert="isPanelRoute && !showShell"
  />

  <!-- Panel overlay for secondary routes (tickets, settings, favorites, etc.) -->
  <Transition :name="showShell ? 'shell-page' : 'panel-slide'">
    <div
      v-if="isPanelRoute"
      class="panel-overlay"
      :class="{ 'panel-overlay--shell': showShell }"
      :role="showShell ? 'region' : 'dialog'"
      :aria-modal="showShell ? undefined : 'true'"
      :aria-label="panelTitle || 'Tursib'"
      @click.self="goHome"
    >
      <div ref="sheet" class="panel-sheet" tabindex="-1" @scroll.passive="onSheetScroll">
        <div class="panel-header" :class="{ 'is-scrolled': scrolled }">
          <div class="panel-handle"></div>
          <span class="panel-title" aria-hidden="true">{{ panelTitle }}</span>
          <button type="button" class="panel-close" @click="goHome" :aria-label="t('close')">
            <X :size="20" aria-hidden="true" />
          </button>
        </div>
        <RouterView v-slot="{ Component: Page, route: pageRoute }">
          <!-- Cheia e numele rutei: /station/1 → /station/2 păstrează aceeași pagină, ca înainte -->
          <Transition name="shell-swap" :css="showShell" :mode="showShell ? 'out-in' : undefined">
            <div :key="String(pageRoute.name)" class="panel-page">
              <component :is="Page" />
            </div>
          </Transition>
        </RouterView>
      </div>
      <!-- Pe telefon tab-urile rămân la îndemână și cu un panou deschis -->
      <BottomNav />
    </div>
  </Transition>

  <!-- Full-page routes: login, signup, admin -->
  <RouterView v-if="isFullPageRoute" />
</template>

<style>
/* ---- Global reset ---- */
*, *::before, *::after { margin: 0; padding: 0; box-sizing: border-box; }

html, body, #app {
  height: 100%;
  font-family: var(--font-sans);
}

/* ---- Cadrul de pe ecrane late ---- */
:root {
  --shell-bar-height: calc(64px + env(safe-area-inset-top, 0px));
  --shell-panel-width: min(420px, 44vw);
}

/* ---- Map always in background ---- */
.map-background {
  position: fixed !important;
  inset: 0;
  z-index: 0;
}

.map-background.map-background--shell {
  top: var(--shell-bar-height);
}

/* ---- Panel overlay backdrop ---- */
.panel-overlay {
  position: fixed;
  inset: 0;
  z-index: 950;
  background: var(--bg-overlay);
  display: flex;
  align-items: flex-end;
  overflow: hidden;
  /* loc pentru bara de jos */
  padding-bottom: max(var(--nav-height), calc(59px + env(safe-area-inset-bottom, 0px)));
}

/* ---- Panel sheet (slides from bottom on mobile) ---- */
.panel-sheet {
  position: relative;
  width: 100%;
  height: calc(100% - 20px - env(safe-area-inset-top, 0px));
  background: var(--bg-secondary);
  border-radius: var(--radius-xl) var(--radius-xl) 0 0;
  overflow-y: auto;
  overscroll-behavior: contain;
  -webkit-overflow-scrolling: touch;
  display: flex;
  flex-direction: column;
}

.panel-sheet:focus {
  outline: none;
}

.panel-sheet > :not(.panel-header) {
  flex-shrink: 0;
}

.panel-page {
  flex: 1 0 auto;
  display: flex;
  flex-direction: column;
}

.panel-page > * {
  flex-shrink: 0;
}

/* ---- Sticky drag handle + close button ---- */
.panel-header {
  position: sticky;
  top: 0;
  z-index: 5;
  background: var(--bg-secondary);
  display: flex;
  align-items: center;
  justify-content: center;
  min-height: 56px;
  padding: 6px 12px;
  flex-shrink: 0;
  border-bottom: 1px solid transparent;
  transition: border-color 0.15s ease;
}

.panel-header.is-scrolled {
  border-bottom-color: var(--border-primary);
}

.panel-handle {
  position: absolute;
  top: 6px;
  width: 36px;
  height: 4px;
  border-radius: 2px;
  background: var(--border-secondary);
}

.panel-title {
  font-family: var(--font-display);
  font-size: 16px;
  font-weight: var(--fw-bold);
  color: var(--text-primary);
  opacity: 0;
  transition: opacity 0.15s ease;
}

.panel-header.is-scrolled .panel-title {
  opacity: 1;
}

.panel-close {
  position: absolute;
  right: 12px;
  top: 50%;
  transform: translateY(-50%);
  width: 44px;
  height: 44px;
  border-radius: 50%;
  background: var(--bg-tertiary);
  border: none;
  color: var(--text-primary);
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
  transition: background 0.15s ease;
  flex-shrink: 0;
}
.panel-close:hover {
  background: var(--border-primary);
}
.panel-close:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

/* ---- Desktop: panel slides from right ---- */
@media (min-width: 768px) {
  .panel-overlay {
    align-items: stretch;
    justify-content: flex-end;
    padding-bottom: 0;
  }
  .panel-sheet {
    width: 500px;
    height: 100%;
    border-radius: 0;
    box-shadow: var(--shadow-xl);
  }
  .panel-handle {
    display: none;
  }
  .panel-header {
    justify-content: flex-start;
    padding: 6px 16px;
  }
}

/* ---- Panel slide transition ---- */
.panel-slide-enter-active {
  transition: opacity 0.3s ease;
}
.panel-slide-enter-active .panel-sheet {
  transition: transform 0.35s cubic-bezier(0.32, 0.72, 0, 1);
}
.panel-slide-leave-active {
  transition: opacity 0.25s ease;
}
.panel-slide-leave-active .panel-sheet {
  transition: transform 0.25s ease-in;
}
.panel-slide-enter-from,
.panel-slide-leave-to {
  opacity: 0;
}
.panel-slide-enter-from .panel-sheet,
.panel-slide-leave-to .panel-sheet {
  transform: translateY(100%);
}
@media (min-width: 768px) {
  .panel-slide-enter-from .panel-sheet,
  .panel-slide-leave-to .panel-sheet {
    transform: translateX(100%);
  }
}

/* ---- Ecran lat: pagina ia locul panoului din stânga, fără fundal întunecat ---- */
@media (min-width: 768px) {
  .panel-overlay.panel-overlay--shell {
    top: var(--shell-bar-height);
    right: auto;
    width: var(--shell-panel-width);
    background: transparent;
    justify-content: flex-start;
  }
  .panel-overlay--shell .panel-sheet {
    width: 100%;
    border-right: 1px solid var(--border-primary);
    box-shadow: var(--shadow-lg);
  }
}

.shell-page-enter-active { transition: opacity 0.2s ease, transform 0.24s cubic-bezier(0.32, 0.72, 0, 1); }
.shell-page-leave-active { transition: opacity 0.15s ease, transform 0.15s ease-in; }
.shell-page-enter-from,
.shell-page-leave-to { opacity: 0; transform: translateX(-24px); }

.shell-swap-enter-active { transition: opacity 0.16s ease, transform 0.18s ease-out; }
.shell-swap-leave-active { transition: opacity 0.08s ease; }
.shell-swap-enter-from { opacity: 0; transform: translateY(8px); }
.shell-swap-leave-to { opacity: 0; }

@media (prefers-reduced-motion: reduce) {
  .shell-page-enter-from,
  .shell-page-leave-to,
  .shell-swap-enter-from { transform: none; }
}

/* ---- Legacy page transitions (used by full-page routes) ---- */
.fade-enter-active, .fade-leave-active { transition: opacity 0.2s ease; }
.fade-enter-from, .fade-leave-to { opacity: 0; }

.slide-enter-active, .slide-leave-active { transition: all 0.3s ease; }
.slide-enter-from { transform: translateX(20px); opacity: 0; }
.slide-leave-to  { transform: translateX(-20px); opacity: 0; }

.slide-up-enter-active, .slide-up-leave-active { transition: all 0.3s cubic-bezier(0.4, 0, 0.2, 1); }
.slide-up-enter-from, .slide-up-leave-to { transform: translateY(100%); opacity: 0; }

.scale-enter-active, .scale-leave-active { transition: all 0.2s cubic-bezier(0.34, 1.56, 0.64, 1); }
.scale-enter-from, .scale-leave-to { transform: scale(0.9); opacity: 0; }

.zoom-enter-active, .zoom-leave-active { transition: all 0.3s ease; }
.zoom-enter-from { transform: scale(1.1); opacity: 0; }
.zoom-leave-to   { transform: scale(0.9); opacity: 0; }
</style>
