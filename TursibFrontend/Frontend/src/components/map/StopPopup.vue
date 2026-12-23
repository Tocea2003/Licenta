<script setup lang="ts">
import { useLanguage } from '@/composables/useLanguage'
import type { StationEta } from '@/types/bus'

defineProps<{
  name: string
  arrivals: StationEta[]
  /** există poziții live din care putem estima sosiri */
  live: boolean
}>()

const { t } = useLanguage()
</script>

<template>
  <div class="stop-popup">
    <strong class="stop-popup__name">{{ name }}</strong>
    <template v-if="live && arrivals.length > 0">
      <span class="stop-popup__eyebrow">{{ t('mapArrivals') }}</span>
      <ul>
        <li v-for="arrival in arrivals.slice(0, 4)" :key="arrival.busId">
          <span class="line-pill" :style="{ background: arrival.color }">{{ arrival.routeNumber }}</span>
          <span class="stop-popup__eta">{{ arrival.eta }}</span>
        </li>
      </ul>
      <span class="stop-popup__note">{{ t('mapEstimated') }}</span>
    </template>
    <p v-else class="stop-popup__note">{{ live ? t('mapNoArrivals') : t('mapNoLiveData') }}</p>
  </div>
</template>

<style scoped>
.stop-popup {
  display: flex;
  flex-direction: column;
  gap: 8px;
  min-width: 190px;
}

.stop-popup__name {
  padding-right: 12px;
  font-family: var(--font-display);
  font-size: 17px;
  line-height: 1.25;
}

.stop-popup__eyebrow {
  font-size: 11px;
  font-weight: var(--fw-bold);
  letter-spacing: 0.06em;
  text-transform: uppercase;
  color: var(--text-secondary);
}

.stop-popup ul {
  margin: 0;
  padding: 0;
  list-style: none;
}

.stop-popup li {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 6px 0;
  border-top: 1px solid var(--border-subtle);
}

.stop-popup__eta {
  font-family: var(--font-display);
  font-size: 18px;
  font-weight: var(--fw-heavy);
}

.stop-popup p.stop-popup__note {
  margin: 0;
}

.stop-popup__note {
  font-size: 12px;
  color: var(--text-secondary);
}
</style>
