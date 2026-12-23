<script setup lang="ts">
// Stațiile văzute recent, ca pastile de o atingere.
import { History, X } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'
import type { RecentStop } from '@/composables/useRecentStops'
import '@/assets/motion.css'

defineProps<{ stops: readonly RecentStop[] }>()

defineEmits<{
  pick: [stop: RecentStop]
  clear: []
}>()

const { t } = useLanguage()
</script>

<template>
  <section v-if="stops.length" class="recent-stops" :aria-label="t('uxRecentStops')">
    <div class="recent-stops__head">
      <h2 class="recent-stops__title">
        <History :size="14" aria-hidden="true" />{{ t('uxRecentStops') }}
      </h2>
      <button type="button" class="recent-stops__clear" @click="$emit('clear')">
        <X :size="14" aria-hidden="true" />{{ t('uxClearRecent') }}
      </button>
    </div>
    <ul class="recent-stops__list">
      <li v-for="(stop, index) in stops" :key="stop.id" class="ux-rise" :style="{ '--ux-i': index }">
        <button type="button" class="recent-stops__chip" @click="$emit('pick', stop)">{{ stop.name }}</button>
      </li>
    </ul>
  </section>
</template>

<style scoped>
.recent-stops {
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.recent-stops__head {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}

.recent-stops__title {
  display: flex;
  align-items: center;
  gap: 6px;
  margin: 0;
  font-family: var(--font-sans);
  font-size: 12px;
  font-weight: var(--fw-bold);
  letter-spacing: 0.06em;
  text-transform: uppercase;
  color: var(--text-secondary);
}

.recent-stops__clear {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  min-height: 44px;
  padding: 0 8px;
  border: none;
  border-radius: var(--radius-md);
  background: none;
  color: var(--text-secondary);
  font: inherit;
  font-size: 13px;
  cursor: pointer;
}

.recent-stops__list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.recent-stops__chip {
  min-height: 44px;
  padding: 0 16px;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-full);
  background: var(--bg-primary);
  color: var(--text-primary);
  font: inherit;
  font-size: 14px;
  font-weight: var(--fw-semibold);
  cursor: pointer;
}

.recent-stops__chip:hover {
  border-color: var(--accent-primary);
  color: var(--accent-primary);
}

.recent-stops__clear:focus-visible,
.recent-stops__chip:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}
</style>
