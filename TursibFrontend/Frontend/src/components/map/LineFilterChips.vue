<script setup lang="ts">
import { Star } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'
import type { LineFilter } from '@/utils/busFilter'

defineProps<{ modelValue: LineFilter }>()
const emit = defineEmits<{ 'update:modelValue': [filter: LineFilter] }>()

const { t } = useLanguage()

const chips: { id: LineFilter; label: string }[] = [
  { id: 'all', label: 'homeFilterAll' },
  { id: 'favorites', label: 'homeFilterFavorites' },
  { id: 'nearby', label: 'homeFilterNearby' },
]
</script>

<template>
  <div class="line-chips" role="group" :aria-label="t('homeFilterGroup')">
    <button
      v-for="chip in chips"
      :key="chip.id"
      type="button"
      class="line-chip"
      :class="{ 'line-chip--active': modelValue === chip.id }"
      :aria-pressed="modelValue === chip.id"
      @click="emit('update:modelValue', chip.id)"
    >
      <Star v-if="chip.id === 'favorites'" :size="14" aria-hidden="true" />
      {{ t(chip.label) }}
    </button>
  </div>
</template>

<style scoped>
.line-chips {
  position: fixed;
  left: 0;
  right: 0;
  /* sub bara de căutare: 16 + 52 + 10, minus spațiul pentru umbre și ținte de 44px */
  top: calc(max(16px, env(safe-area-inset-top, 0px)) + 58px);
  z-index: 1040;
  display: flex;
  gap: 8px;
  overflow-x: auto;
  padding: 4px 16px 8px;
  scrollbar-width: none;
  font-family: var(--font-sans);
}
.line-chips::-webkit-scrollbar { display: none; }

.line-chip {
  position: relative;
  display: inline-flex;
  flex-shrink: 0;
  align-items: center;
  gap: 6px;
  height: 36px;
  padding: 0 12px;
  border: none;
  border-radius: 18px;
  background: var(--bg-primary);
  color: var(--text-primary);
  box-shadow: 0 2px 6px rgba(22, 24, 29, 0.1);
  font: inherit;
  font-size: 14px;
  font-weight: var(--fw-semibold);
  white-space: nowrap;
  cursor: pointer;
}
.line-chip:first-child { padding: 0 14px; }
.line-chip::after {
  content: '';
  position: absolute;
  inset: -4px 0;
}
.line-chip--active {
  background: var(--bg-inverse);
  color: var(--text-inverse);
  box-shadow: none;
}
.line-chip:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}
</style>
