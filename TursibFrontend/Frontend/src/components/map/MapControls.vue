<script setup lang="ts">
import { onMounted, onUnmounted, ref, useTemplateRef } from 'vue'
import {
  BarChart3, Bus, EllipsisVertical, Heart, History, Languages, LogIn, LogOut, Minus, Moon,
  Plus, Settings, ShieldCheck, Sun, Ticket
} from 'lucide-vue-next'
import LocationButton from '@/components/LocationButton.vue'
import { useLanguage } from '@/composables/useLanguage'

export type MapMenuAction =
  | 'favorites' | 'tickets' | 'statistics' | 'settings' | 'history' | 'admin' | 'login' | 'logout'

defineProps<{
  showAllBuses: boolean
  isDark: boolean
  isAuthenticated: boolean
  isAdmin: boolean
}>()

const emit = defineEmits<{
  locationFound: [lat: number, lon: number]
  toggleBuses: []
  toggleLanguage: []
  toggleDark: []
  zoomIn: []
  zoomOut: []
  menu: [action: MapMenuAction]
}>()

const { t, currentLanguage } = useLanguage()

const menuOpen = ref(false)
const moreWrapper = useTemplateRef<HTMLElement>('moreWrapper')

const choose = (action: MapMenuAction) => {
  menuOpen.value = false
  emit('menu', action)
}

const closeOnOutsideClick = (event: MouseEvent) => {
  if (!moreWrapper.value?.contains(event.target as Node)) menuOpen.value = false
}
const closeOnEscape = (event: KeyboardEvent) => {
  if (event.key === 'Escape') menuOpen.value = false
}
onMounted(() => {
  document.addEventListener('click', closeOnOutsideClick)
  document.addEventListener('keydown', closeOnEscape)
})
onUnmounted(() => {
  document.removeEventListener('click', closeOnOutsideClick)
  document.removeEventListener('keydown', closeOnEscape)
})
</script>

<template>
  <div class="map-controls" :class="{ 'map-controls--open': menuOpen }" role="group" :aria-label="t('mapControls')">
    <div class="control-group">
      <LocationButton @location-found="(lat: number, lon: number) => emit('locationFound', lat, lon)" />
      <button
        type="button"
        class="control-btn"
        :class="{ active: showAllBuses }"
        :aria-pressed="showAllBuses"
        :aria-label="t('showAllBusesLabel')"
        :title="showAllBuses ? t('showLimitedBuses') : t('showAllBusesLabel')"
        @click="emit('toggleBuses')"
      >
        <Bus :size="20" aria-hidden="true" />
      </button>
    </div>

    <div class="control-group control-group--desktop">
      <button type="button" class="control-btn" :aria-label="t('mapZoomIn')" :title="t('mapZoomIn')" @click="emit('zoomIn')">
        <Plus :size="20" aria-hidden="true" />
      </button>
      <button type="button" class="control-btn" :aria-label="t('mapZoomOut')" :title="t('mapZoomOut')" @click="emit('zoomOut')">
        <Minus :size="20" aria-hidden="true" />
      </button>
    </div>

    <div class="control-group">
      <button
        type="button"
        class="control-btn control-btn--text control-btn--desktop"
        :aria-label="`${t('language')}: ${currentLanguage.toUpperCase()}`"
        :title="t('language')"
        @click="emit('toggleLanguage')"
      >
        {{ currentLanguage.toUpperCase() }}
      </button>
      <button
        type="button"
        class="control-btn control-btn--desktop"
        :aria-label="t('darkMode')"
        :aria-pressed="isDark"
        :title="t('darkMode')"
        @click="emit('toggleDark')"
      >
        <Sun v-if="isDark" :size="20" aria-hidden="true" />
        <Moon v-else :size="20" aria-hidden="true" />
      </button>

      <div ref="moreWrapper" class="more-wrapper">
        <button
          type="button"
          class="control-btn"
          :class="{ active: menuOpen }"
          :aria-expanded="menuOpen"
          :aria-label="t('more')"
          :title="t('more')"
          @click="menuOpen = !menuOpen"
        >
          <EllipsisVertical :size="20" aria-hidden="true" />
        </button>

        <transition name="menu">
          <div v-if="menuOpen" class="more-menu">
            <button type="button" class="more-menu-item more-menu-item--mobile" @click="emit('toggleLanguage')">
              <Languages :size="18" aria-hidden="true" />
              <span>{{ t('language') }}</span>
              <span class="more-menu-value">{{ currentLanguage.toUpperCase() }}</span>
            </button>
            <button type="button" class="more-menu-item more-menu-item--mobile" :aria-pressed="isDark" @click="emit('toggleDark')">
              <Sun v-if="isDark" :size="18" aria-hidden="true" />
              <Moon v-else :size="18" aria-hidden="true" />
              <span>{{ t('darkMode') }}</span>
            </button>
            <div class="more-menu-divider more-menu-item--mobile"></div>
            <button type="button" class="more-menu-item" @click="choose('favorites')">
              <Heart :size="18" aria-hidden="true" /><span>{{ t('favorites') }}</span>
            </button>
            <button v-if="isAuthenticated" type="button" class="more-menu-item" @click="choose('tickets')">
              <Ticket :size="18" aria-hidden="true" /><span>{{ t('tickets') }}</span>
            </button>
            <button type="button" class="more-menu-item" @click="choose('statistics')">
              <BarChart3 :size="18" aria-hidden="true" /><span>{{ t('statistics') }}</span>
            </button>
            <button type="button" class="more-menu-item" @click="choose('settings')">
              <Settings :size="18" aria-hidden="true" /><span>{{ t('settings') }}</span>
            </button>
            <button type="button" class="more-menu-item" @click="choose('history')">
              <History :size="18" aria-hidden="true" /><span>{{ t('tripHistory') }}</span>
            </button>
            <div class="more-menu-divider"></div>
            <button v-if="isAdmin" type="button" class="more-menu-item" @click="choose('admin')">
              <ShieldCheck :size="18" aria-hidden="true" /><span>{{ t('adminPanel') }}</span>
            </button>
            <button v-if="!isAuthenticated" type="button" class="more-menu-item" @click="choose('login')">
              <LogIn :size="18" aria-hidden="true" /><span>{{ t('loginButton') }}</span>
            </button>
            <button v-else type="button" class="more-menu-item more-menu-item--danger" @click="choose('logout')">
              <LogOut :size="18" aria-hidden="true" /><span>{{ t('logout') }}</span>
            </button>
          </div>
        </transition>
      </div>
    </div>
  </div>
</template>

<style scoped>
.map-controls {
  position: fixed;
  top: 16px;
  right: 14px;
  z-index: 900;
  display: flex;
  flex-direction: column;
  gap: 10px;
}

/* Meniul deschis trece peste panourile laterale */
.map-controls--open {
  z-index: 1260;
}

.control-group {
  display: flex;
  flex-direction: column;
  gap: 2px;
  padding: 2px;
  border: 1px solid var(--border-subtle);
  border-radius: var(--radius-lg);
  background: var(--bg-primary);
  box-shadow: var(--shadow-md);
}

.control-btn,
.control-group :deep(.location-button) {
  width: 44px;
  height: 44px;
  display: flex;
  align-items: center;
  justify-content: center;
  border: none;
  border-radius: var(--radius-md);
  background: transparent;
  box-shadow: none;
  color: var(--text-primary);
  cursor: pointer;
  transition: var(--transition-colors);
}

.control-group :deep(.location-button) {
  color: var(--accent-primary);
}

.control-btn:hover,
.control-group :deep(.location-button:hover:not(:disabled)) {
  background: var(--bg-tertiary);
}

.control-btn.active {
  background: var(--bg-inverse);
  color: var(--text-inverse);
}

.control-btn:focus-visible,
.control-group :deep(.location-button:focus-visible) {
  outline: none;
  box-shadow: var(--ring-focus);
}

.control-btn--text {
  font-family: var(--font-display);
  font-size: 13px;
  font-weight: var(--fw-heavy);
  letter-spacing: 0.04em;
}

.more-wrapper {
  position: relative;
}

.more-menu {
  position: absolute;
  /* pe desktop butonul e jos în coloană, deci meniul crește în sus */
  bottom: 0;
  right: calc(100% + 10px);
  width: 220px;
  max-height: 348px;
  overflow-y: auto;
  padding: 6px;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-lg);
  background: var(--bg-elevated);
  box-shadow: var(--shadow-xl);
}

.more-menu-item {
  display: flex;
  align-items: center;
  gap: 12px;
  width: 100%;
  min-height: 44px;
  padding: 8px 12px;
  border: none;
  border-radius: var(--radius-md);
  background: none;
  color: var(--text-primary);
  font: inherit;
  font-size: 15px;
  font-weight: var(--fw-semibold);
  text-align: left;
  cursor: pointer;
}

.more-menu-item:hover,
.more-menu-item:focus-visible {
  outline: none;
  background: var(--bg-tertiary);
}

.more-menu-item svg {
  flex-shrink: 0;
}

.more-menu-value {
  margin-left: auto;
  color: var(--text-secondary);
  font-family: var(--font-display);
  font-size: 13px;
}

.more-menu-item--danger {
  color: var(--color-danger);
}

.more-menu-item--danger:hover {
  background: var(--color-danger-soft);
}

.more-menu-divider {
  height: 1px;
  margin: 4px 8px;
  background: var(--border-primary);
}

.menu-enter-active,
.menu-leave-active {
  transition: opacity 0.15s, transform 0.15s;
}

.menu-enter-from,
.menu-leave-to {
  opacity: 0;
  transform: translateX(6px);
}

@media (min-width: 768px) {
  .more-menu-item--mobile {
    display: none;
  }
}

@media (max-width: 767px) {
  .map-controls {
    right: 10px;
  }

  .more-menu {
    top: 0;
    bottom: auto;
    max-height: calc(100dvh - 240px);
  }

  .control-group--desktop,
  .control-btn--desktop {
    display: none;
  }
}
</style>
