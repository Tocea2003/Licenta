<script setup lang="ts">
import { computed } from 'vue'
import { RouterLink, useRoute } from 'vue-router'
import { BusFront } from 'lucide-vue-next'
import type { Station } from '@/services/apiService'
import AccountMenu from './AccountMenu.vue'
import LanguageMenu from './LanguageMenu.vue'
import LiveCountPill from './LiveCountPill.vue'
import ShellNav, { type ShellSection } from './ShellNav.vue'
import ShellSearch, { type ShellPlace } from './ShellSearch.vue'
import ThemeToggle from './ThemeToggle.vue'

const props = defineProps<{
  /** tabul deschis în panoul de pe hartă */
  tab: string
  stations: Station[]
  stationsStatus: 'loading' | 'ready' | 'error'
}>()

const emit = defineEmits<{
  station: [station: Station]
  line: [routeId: number]
  place: [place: ShellPlace]
  retryStations: []
}>()

const route = useRoute()

const section = computed<ShellSection | null>(() => {
  const path = route.path
  if (path === '/') return props.tab === 'schedule' ? 'departures' : 'map'
  if (path.startsWith('/station/')) return 'departures'
  if (path === '/tickets' || path.startsWith('/tickets/')) return 'tickets'
  if (path === '/favorites') return 'favorites'
  return null
})
</script>

<template>
  <header class="app-bar">
    <RouterLink to="/" class="app-bar__brand" aria-label="Tursib">
      <span class="app-bar__mark" aria-hidden="true"><BusFront :size="18" /></span>
      <span class="app-bar__name" aria-hidden="true">Tursib</span>
    </RouterLink>

    <LiveCountPill />

    <ShellSearch
      :stations="stations"
      :stations-status="stationsStatus"
      @station="emit('station', $event)"
      @line="emit('line', $event)"
      @place="emit('place', $event)"
      @retry-stations="emit('retryStations')"
    />

    <ShellNav :active="section" :schedule-open="tab === 'schedule'" />

    <div class="app-bar__tools">
      <LanguageMenu />
      <ThemeToggle />
      <AccountMenu />
    </div>
  </header>
</template>

<style scoped>
.app-bar {
  position: fixed;
  top: 0;
  left: 0;
  right: 0;
  z-index: 1000;
  display: flex;
  align-items: center;
  gap: 24px;
  height: var(--shell-bar-height);
  padding: env(safe-area-inset-top, 0px) max(24px, env(safe-area-inset-right, 0px)) 0 max(24px, env(safe-area-inset-left, 0px));
  background: var(--bg-primary);
  border-bottom: 1px solid var(--border-primary);
  color: var(--text-primary);
  font-family: var(--font-sans);
}

.app-bar__brand {
  display: flex;
  align-items: center;
  gap: 10px;
  min-width: 44px;
  min-height: 44px;
  flex-shrink: 0;
  border-radius: var(--radius-md);
  color: var(--text-primary);
  text-decoration: none;
}

.app-bar__brand:hover {
  color: var(--text-primary);
  text-decoration: none;
}

.app-bar__brand:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.app-bar__mark {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 32px;
  height: 32px;
  margin: 0 auto;
  border-radius: 8px;
  background: var(--bg-inverse);
  color: var(--text-inverse);
  transition: transform 0.2s cubic-bezier(0.34, 1.56, 0.64, 1);
}

.app-bar__brand:hover .app-bar__mark { transform: rotate(-6deg) scale(1.06); }

.app-bar__name {
  font-family: var(--font-display);
  font-size: 20px;
  font-weight: var(--fw-heavy);
  letter-spacing: -0.02em;
}

.app-bar__tools {
  display: flex;
  align-items: center;
  gap: 8px;
  flex-shrink: 0;
}

@media (max-width: 1279px) {
  .app-bar {
    gap: 14px;
    padding-left: max(16px, env(safe-area-inset-left, 0px));
    padding-right: max(16px, env(safe-area-inset-right, 0px));
  }
}

@media (max-width: 899px) {
  .app-bar { gap: 8px; padding-left: max(10px, env(safe-area-inset-left, 0px)); padding-right: max(10px, env(safe-area-inset-right, 0px)); }
  .app-bar__name { display: none; }
  .app-bar__tools { gap: 4px; }
}

@media (prefers-reduced-motion: reduce) {
  .app-bar__brand:hover .app-bar__mark { transform: none; }
}
</style>
