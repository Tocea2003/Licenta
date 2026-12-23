<script setup lang="ts">
import type { TimetableGroup } from '@/utils/stationBoard'
import { useLanguage } from '@/composables/useLanguage'

defineProps<{ groups: TimetableGroup[] }>()

const { t } = useLanguage()
</script>

<template>
  <div class="timetable">
    <p class="pg-field-hint">{{ t('stnAllDaysNote') }}</p>
    <section v-for="group in groups" :key="group.key" class="timetable-group pg-card" :aria-label="`${group.routeNumber} · ${group.direction}`">
      <h2 class="timetable-title">
        <span class="line-pill" :style="{ background: group.color }">{{ group.routeNumber }}</span>
        {{ group.direction }}
      </h2>
      <ul class="timetable-times">
        <li v-for="time in group.times" :key="time">{{ time }}</li>
      </ul>
    </section>
  </div>
</template>

<style scoped>
.timetable {
  display: flex;
  flex-direction: column;
  gap: 8px;
}

.timetable-group {
  padding: 12px;
}

.timetable-title {
  display: flex;
  align-items: center;
  gap: 10px;
  margin: 0 0 10px;
  font-family: var(--font-sans);
  font-size: 15px;
  font-weight: var(--fw-bold);
}

.timetable-times {
  list-style: none;
  margin: 0;
  padding: 0;
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(52px, 1fr));
  gap: 6px 10px;
  font-family: var(--font-display);
  font-size: 15px;
  font-weight: var(--fw-semibold);
}
</style>
