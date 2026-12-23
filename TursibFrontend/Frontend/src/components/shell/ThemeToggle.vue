<script setup lang="ts">
import { nextTick } from 'vue'
import { Moon, Sun } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'
import { useDarkMode } from '@/composables/useDarkMode'
import './shell.css'

const { t } = useLanguage()
const { isDarkMode, toggleDarkMode } = useDarkMode()

const WIPE_CLASS = 'shell-theme-wipe'

/** Tema nouă se întinde în cerc din buton, acolo unde browserul știe View Transitions. */
const toggle = async (event: MouseEvent) => {
  const reduced = window.matchMedia?.('(prefers-reduced-motion: reduce)').matches
  if (reduced || typeof document.startViewTransition !== 'function') {
    toggleDarkMode()
    return
  }

  const rect = (event.currentTarget as HTMLElement).getBoundingClientRect()
  const x = rect.left + rect.width / 2
  const y = rect.top + rect.height / 2
  const radius = Math.hypot(Math.max(x, window.innerWidth - x), Math.max(y, window.innerHeight - y))

  const root = document.documentElement
  root.classList.add(WIPE_CLASS)
  const transition = document.startViewTransition(async () => {
    toggleDarkMode()
    await nextTick()
  })
  try {
    await transition.ready
    root.animate(
      { clipPath: [`circle(0 at ${x}px ${y}px)`, `circle(${radius}px at ${x}px ${y}px)`] },
      { duration: 420, easing: 'cubic-bezier(0.4, 0, 0.2, 1)', pseudoElement: '::view-transition-new(root)' }
    )
    await transition.finished
  } catch {
    // Tranziție sărită (ex. alt click între timp): tema e deja schimbată
  } finally {
    root.classList.remove(WIPE_CLASS)
  }
}
</script>

<template>
  <button
    type="button"
    class="shell-btn shell-theme"
    :aria-label="t('darkMode')"
    :aria-pressed="isDarkMode"
    :title="t('darkMode')"
    @click="toggle"
  >
    <Transition name="shell-spin" mode="out-in">
      <Sun v-if="isDarkMode" :size="18" aria-hidden="true" />
      <Moon v-else :size="18" aria-hidden="true" />
    </Transition>
  </button>
</template>

<style>
html.shell-theme-wipe::view-transition-old(root),
html.shell-theme-wipe::view-transition-new(root) {
  animation: none;
  mix-blend-mode: normal;
}

.shell-spin-enter-active,
.shell-spin-leave-active { transition: opacity 0.12s ease, transform 0.12s ease; }
.shell-spin-enter-from { opacity: 0; transform: rotate(-60deg) scale(0.6); }
.shell-spin-leave-to { opacity: 0; transform: rotate(60deg) scale(0.6); }
</style>
