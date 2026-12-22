<script setup lang="ts">
// O variantă de călătorie: ore și durată sus, liniile la mijloc, pașii când e selectată.
import { computed } from 'vue'
import { ArrowRight, ChevronRight, Footprints, MapPinned } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'
import type { PlanResult } from '@/components/Sidebar.vue'

const props = defineProps<{
  result: PlanResult
  selected: boolean
  best: boolean
}>()

defineEmits<{
  select: []
  showMap: []
}>()

const { t } = useLanguage()

/** Durata din orele "HH:MM" (trece peste miezul nopții). */
const duration = computed(() => {
  const toMin = (hhmm: string) => {
    const [h, m] = hhmm.split(':').map(Number)
    return (h ?? 0) * 60 + (m ?? 0)
  }
  let minutes = toMin(props.result.arrivalTime) - toMin(props.result.departureTime)
  if (minutes < 0) minutes += 24 * 60
  return `${minutes} min`
})

const transferStops = computed(() => {
  const stops = props.result.busSegments
    .slice(0, -1)
    .map(segment => segment.endStationName)
    .filter(Boolean)
  return stops.length ? stops.join(' → ') : (props.result.transferStation?.name ?? '')
})

const transferCount = computed(() => {
  const count = props.result.busSegments.length - 1
  return `${count} ${count === 1 ? t('transferLabel') : t('transfersPlural')}`
})

const startsIn = computed(() =>
  props.result.minutesUntil <= 0 ? t('now') : t('inMinutes', 'in {n} min', { n: props.result.minutesUntil }))
</script>

<template>
  <article class="result-card" :class="{ selected }">
    <button type="button" class="result-main" :aria-pressed="selected" @click="$emit('select')">
      <span class="result-top">
        <span v-if="result.minutesUntil <= 15" class="live-badge">{{ startsIn }}</span>
        <span v-else class="result-when">{{ startsIn }}</span>
        <span v-if="best" class="result-tag">{{ t('fastest') }}</span>
      </span>

      <span class="result-times">
        <span class="time">{{ result.departureTime }}</span>
        <ArrowRight :size="18" class="time-arrow" aria-hidden="true" />
        <span class="time">{{ result.arrivalTime }}</span>
        <span class="duration">{{ duration }}</span>
      </span>

      <span class="result-legs">
        <template v-if="result.walkToStartMinutes">
          <span class="leg-walk"><Footprints :size="15" aria-hidden="true" />{{ result.walkToStartMinutes }}</span>
          <ChevronRight :size="14" class="leg-sep" aria-hidden="true" />
        </template>
        <span v-if="result.type === 'direct'" class="line-pill" :style="{ background: result.route1Color }">{{ result.route1Number }}</span>
        <template v-else>
          <template v-for="(segment, index) in result.busSegments" :key="`${segment.routeId}-${index}`">
            <span class="line-pill" :style="{ background: segment.color }">{{ segment.routeNumber }}</span>
            <ChevronRight v-if="index < result.busSegments.length - 1" :size="14" class="leg-sep" aria-hidden="true" />
          </template>
        </template>
        <template v-if="result.walkToEndMinutes">
          <ChevronRight :size="14" class="leg-sep" aria-hidden="true" />
          <span class="leg-walk"><Footprints :size="15" aria-hidden="true" />{{ result.walkToEndMinutes }}</span>
        </template>
      </span>

      <span class="result-meta">
        <template v-if="result.type === 'transfer'">{{ transferCount }} · {{ transferStops }}</template>
        <template v-else>{{ t('directRoute') }} · {{ result.stationsBetween }} {{ t('stations') }}</template>
      </span>
    </button>

    <div v-if="selected" class="result-details">
      <ol class="result-steps">
        <li v-if="result.walkToStartMinutes" class="step step--walk">
          {{ t('walkToStation') }} <strong>{{ result.boardingStation.name }}</strong> ({{ result.walkToStartMinutes }} {{ t('minutes') }}).
        </li>
        <li class="step">{{ t('planBoardAt') }} <strong>{{ result.boardingStation.name }}</strong></li>
        <li class="step">{{ t('planAlightAt') }} <strong>{{ result.alightingStation.name }}</strong></li>
        <li v-if="result.walkToEndMinutes" class="step step--walk">
          {{ t('afterAlightingAt') }} <strong>{{ result.alightingStation.name }}</strong>, {{ t('walkMore') }} {{ result.walkToEndMinutes }} {{ t('minutes') }} {{ t('toDestination') }}
        </li>
      </ol>
      <button type="button" class="map-btn" @click="$emit('showMap')">
        <MapPinned :size="18" aria-hidden="true" />
        {{ t('planShowOnMap') }}
      </button>
    </div>
  </article>
</template>

<style scoped>
.result-card {
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-lg);
  background: var(--bg-primary);
  box-shadow: var(--shadow-xs);
  transition: border-color 0.15s ease, box-shadow 0.15s ease;
}

.result-card:hover {
  border-color: var(--border-secondary);
  box-shadow: var(--shadow-sm);
}

.result-card.selected {
  border-color: var(--accent-primary);
  box-shadow: 0 0 0 1px var(--accent-primary), var(--shadow-md);
}

.result-main {
  display: flex;
  flex-direction: column;
  gap: 10px;
  width: 100%;
  padding: 14px 16px;
  border: none;
  border-radius: var(--radius-lg);
  background: transparent;
  color: var(--text-primary);
  font: inherit;
  text-align: left;
  cursor: pointer;
}

.result-main:focus-visible,
.map-btn:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.result-top {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}

.result-when {
  font-size: 13px;
  font-weight: var(--fw-semibold);
  color: var(--text-secondary);
}

.result-tag {
  margin-left: auto;
  padding: 2px 8px;
  border-radius: var(--radius-full);
  background: var(--color-success-soft);
  color: var(--color-success);
  font-size: 12px;
  font-weight: var(--fw-bold);
}

.result-times {
  display: flex;
  align-items: center;
  gap: 8px;
}

.time {
  font-family: var(--font-display);
  font-size: 26px;
  font-weight: var(--fw-heavy);
  line-height: 1.1;
  letter-spacing: -0.02em;
  font-variant-numeric: tabular-nums;
}

.time-arrow {
  color: var(--text-tertiary);
  flex-shrink: 0;
}

.duration {
  margin-left: auto;
  padding: 4px 8px;
  border-radius: var(--radius-sm);
  background: var(--bg-tertiary);
  font-size: 14px;
  font-weight: var(--fw-bold);
  white-space: nowrap;
}

.result-legs {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 6px;
}

.leg-walk {
  display: inline-flex;
  align-items: center;
  gap: 3px;
  font-size: 13px;
  font-weight: var(--fw-semibold);
  color: var(--text-secondary);
}

.leg-sep {
  color: var(--text-tertiary);
}

.result-meta {
  font-size: 13px;
  color: var(--text-secondary);
}

.result-details {
  display: flex;
  flex-direction: column;
  gap: 12px;
  margin: 0 16px;
  padding: 12px 0 14px;
  border-top: 1px solid var(--border-subtle);
}

.result-steps {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
}

.step {
  position: relative;
  padding: 0 0 10px 22px;
  font-size: 14px;
  line-height: 1.45;
}

.step:last-child {
  padding-bottom: 0;
}

.step::before {
  content: '';
  position: absolute;
  left: 2px;
  top: 5px;
  width: 10px;
  height: 10px;
  box-sizing: border-box;
  border-radius: 50%;
  border: 2px solid var(--text-primary);
  background: var(--bg-primary);
}

.step:not(:last-child)::after {
  content: '';
  position: absolute;
  left: 6px;
  top: 17px;
  bottom: -3px;
  width: 2px;
  background: var(--border-primary);
}

.step--walk::before {
  border-style: dotted;
  border-color: var(--text-secondary);
}

/* Pe telefon panoul acoperă harta: buton ca s-o dezvăluie */
.map-btn {
  display: none;
  align-items: center;
  justify-content: center;
  gap: 8px;
  min-height: 44px;
  border: none;
  border-radius: var(--radius-md);
  background: var(--accent-primary-soft);
  color: var(--accent-primary);
  font: inherit;
  font-size: 14px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

@media (max-width: 767px) {
  .map-btn {
    display: flex;
  }
}
</style>
