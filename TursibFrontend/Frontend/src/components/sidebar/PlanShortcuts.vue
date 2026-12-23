<script setup lang="ts">
// Pastile de o atingere sub câmpurile planificatorului.
import { computed, type Component } from 'vue'
import { Briefcase, History, Home, LoaderCircle, LocateFixed } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'
import type { LocationProblem } from '@/composables/useHomeLocation'
import type { Shortcut } from '@/utils/planShortcuts'
import '@/assets/motion.css'

const props = defineProps<{
  shortcuts: Shortcut[]
  /** Capătul pe care îl completează pastilele. */
  target: 'origin' | 'dest'
  /** „Locația mea” apare doar cât plecarea e goală. */
  showLocation: boolean
  locating: boolean
  problem: LocationProblem
}>()

defineEmits<{
  pick: [shortcut: Shortcut]
  locate: []
}>()

const { t } = useLanguage()

const ICONS: Record<Shortcut['kind'], Component> = { home: Home, work: Briefcase, recent: History }

const hint = computed(() => props.target === 'origin' ? t('uxFillFrom') : t('uxFillTo'))
</script>

<template>
  <div v-if="shortcuts.length || showLocation" class="shortcuts" role="group" :aria-label="t('uxShortcuts')">
    <div class="shortcuts__row">
      <button
        v-if="showLocation"
        type="button"
        class="shortcuts__chip shortcuts__chip--location ux-rise"
        :disabled="locating"
        @click="$emit('locate')"
      >
        <LoaderCircle v-if="locating" :size="16" class="ux-spin" aria-hidden="true" />
        <LocateFixed v-else :size="16" aria-hidden="true" />
        {{ locating ? t('uxLocating') : t('myLocation') }}
      </button>
      <button
        v-for="(shortcut, index) in shortcuts"
        :key="shortcut.key"
        type="button"
        class="shortcuts__chip ux-rise"
        :style="{ '--ux-i': index + 1 }"
        :title="`${hint}: ${shortcut.place.name}`"
        :aria-label="`${hint}: ${shortcut.label}`"
        @click="$emit('pick', shortcut)"
      >
        <component :is="ICONS[shortcut.kind]" :size="16" aria-hidden="true" />
        <span class="shortcuts__label">{{ shortcut.label }}</span>
      </button>
    </div>
    <p v-if="problem && showLocation" class="shortcuts__problem" role="alert">
      {{ problem === 'denied' ? t('uxLocationDenied') : t('uxLocationUnavailable') }}
    </p>
  </div>
</template>

<style scoped>
.shortcuts {
  display: flex;
  flex-direction: column;
  gap: 6px;
  min-width: 0;
}

/* Un singur rând care se derulează lateral, ca formularul să rămână scurt */
.shortcuts__row {
  display: flex;
  gap: 8px;
  overflow-x: auto;
  padding: 3px;
  margin: -3px;
  scrollbar-width: none;
}

.shortcuts__row::-webkit-scrollbar {
  display: none;
}

.shortcuts__chip {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  min-height: 44px;
  flex-shrink: 0;
  max-width: 220px;
  padding: 0 14px;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-full);
  background: var(--bg-primary);
  color: var(--text-primary);
  font: inherit;
  font-size: 14px;
  font-weight: var(--fw-semibold);
  cursor: pointer;
}

.shortcuts__chip:hover:not(:disabled) {
  border-color: var(--accent-primary);
}

.shortcuts__chip--location {
  border-color: transparent;
  background: var(--accent-primary-soft);
  color: var(--accent-primary);
}

.shortcuts__chip:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.shortcuts__chip svg {
  flex-shrink: 0;
}

.shortcuts__label {
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.shortcuts__problem {
  margin: 0;
  font-size: 13px;
  color: var(--color-danger);
}
</style>
