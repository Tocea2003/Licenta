<script setup lang="ts">
import { computed, onMounted, onUnmounted } from 'vue'
import { LocateFixed, X } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'
import type { BusCardModel } from '@/utils/busCard'

const props = defineProps<{
  line: string
  color: string
  routeName: string
  /** „spre X” sau „Tur”/„Retur” */
  direction: string
  /** starea anunțată de autobuz: în stație, se apropie… */
  status: string
  model: BusCardModel
  /** „actualizat acum N s”, din timestamp-ul poziției; gol dacă lipsește */
  updated: string
  following: boolean
}>()

const emit = defineEmits<{ close: []; follow: [] }>()

const { t } = useLanguage()

const OCCUPANCY_KEYS = {
  unknown: '',
  low: 'mapOccupancyLow',
  medium: 'mapOccupancyMedium',
  high: 'mapOccupancyHigh'
} as const

const details = computed(() => {
  const { occupancy, speedKmh } = props.model
  const parts = [props.status]
  if (speedKmh !== null) parts.push(`${speedKmh} km/h`)
  if (occupancy !== 'unknown') parts.push(`${t('mapOccupancy')}: ${t(OCCUPANCY_KEYS[occupancy])}`)
  return parts.filter(Boolean).join(' · ')
})

const onKeydown = (event: KeyboardEvent) => {
  // Un meniu sau căutarea au folosit deja acest Escape
  if (event.key === 'Escape' && !event.defaultPrevented) emit('close')
}
onMounted(() => window.addEventListener('keydown', onKeydown))
onUnmounted(() => window.removeEventListener('keydown', onKeydown))
</script>

<template>
  <section class="bus-card" :aria-label="t('liveCardLabel', '', { line })">
    <header class="bus-card__head">
      <span class="line-pill line-pill--lg" :style="{ background: color }">{{ line }}</span>
      <span class="bus-card__title">
        <span class="bus-card__direction">{{ direction }}</span>
        <span v-if="routeName" class="bus-card__name">{{ routeName }}</span>
      </span>
      <button type="button" class="bus-card__close" :aria-label="t('liveCloseCard')" @click="emit('close')">
        <X :size="18" aria-hidden="true" />
      </button>
    </header>

    <div v-if="model.nextStop" class="bus-card__next">
      <span class="bus-card__stop">
        <span class="bus-card__eyebrow">{{ t('mapUpcoming') }}</span>
        <strong>{{ model.nextStop }}</strong>
      </span>
      <span v-if="model.eta" class="bus-card__eta">{{ model.eta }}</span>
    </div>
    <p v-if="model.later.length" class="bus-card__then">{{ t('liveThen') }} {{ model.later.join(' · ') }}</p>
    <p class="bus-card__details">{{ details }}</p>

    <footer class="bus-card__foot">
      <span class="bus-card__updated" :class="{ 'bus-card__updated--delayed': model.delayed }">
        <span class="bus-card__dot" aria-hidden="true"></span>
        {{ updated }}
      </span>
      <button type="button" class="bus-card__follow" :aria-pressed="following" @click="emit('follow')">
        <LocateFixed :size="18" aria-hidden="true" />
        {{ following ? t('liveFollowing') : t('liveFollow') }}
      </button>
    </footer>
  </section>
</template>

<style scoped>
.bus-card {
  display: flex;
  flex-direction: column;
  gap: 6px;
  width: 340px;
  max-width: 100%;
  /* stă în dock-ul de stare, care lasă atingerile să treacă spre hartă */
  pointer-events: auto;
  padding: 10px 10px 8px 14px;
  border: 1px solid var(--border-subtle);
  border-radius: var(--radius-lg);
  background: var(--bg-primary);
  color: var(--text-primary);
  box-shadow: var(--shadow-lg);
  animation: bus-card-in 0.25s ease-out;
}

@keyframes bus-card-in {
  from { opacity: 0; transform: translateY(8px); }
}

.bus-card p {
  margin: 0;
}

.bus-card__head {
  display: flex;
  align-items: center;
  gap: 10px;
}

.bus-card__title {
  display: flex;
  flex: 1;
  flex-direction: column;
  min-width: 0;
}

.bus-card__direction {
  font-size: 14px;
  font-weight: var(--fw-bold);
  line-height: 1.3;
}

.bus-card__name {
  overflow: hidden;
  font-size: 12px;
  color: var(--text-secondary);
  text-overflow: ellipsis;
  white-space: nowrap;
}

.bus-card__close,
.bus-card__follow {
  display: inline-flex;
  flex-shrink: 0;
  align-items: center;
  justify-content: center;
  min-height: 44px;
  border: none;
  border-radius: var(--radius-md);
  font: inherit;
  cursor: pointer;
}

.bus-card__close {
  width: 44px;
  background: transparent;
  color: var(--text-secondary);
}

.bus-card__close:hover {
  background: var(--bg-tertiary);
}

.bus-card__close:focus-visible,
.bus-card__follow:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.bus-card__next {
  display: flex;
  align-items: flex-end;
  justify-content: space-between;
  gap: 12px;
  padding-right: 4px;
}

.bus-card__stop {
  display: flex;
  flex-direction: column;
  min-width: 0;
}

.bus-card__stop strong {
  font-family: var(--font-display);
  font-size: 18px;
  line-height: 1.25;
}

.bus-card__eyebrow {
  font-size: 11px;
  font-weight: var(--fw-bold);
  letter-spacing: 0.06em;
  text-transform: uppercase;
  color: var(--text-secondary);
}

.bus-card__eta {
  font-family: var(--font-display);
  font-size: 24px;
  font-weight: var(--fw-heavy);
  line-height: 1.1;
  white-space: nowrap;
  color: var(--accent-primary);
}

.bus-card__then,
.bus-card__details {
  font-size: 12px;
  color: var(--text-secondary);
}

.bus-card__foot {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}

.bus-card__updated {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  font-size: 12px;
  color: var(--text-secondary);
}

.bus-card__dot {
  width: 7px;
  height: 7px;
  flex-shrink: 0;
  border-radius: 50%;
  background: var(--live);
}

.bus-card__updated--delayed .bus-card__dot {
  background: var(--text-tertiary);
}

.bus-card__follow {
  gap: 8px;
  padding: 0 14px;
  background: var(--bg-tertiary);
  color: var(--text-primary);
  font-size: 13px;
  font-weight: var(--fw-bold);
}

.bus-card__follow[aria-pressed='true'] {
  background: var(--bg-inverse);
  color: var(--text-inverse);
}

@media (prefers-reduced-motion: reduce) {
  .bus-card {
    animation: none;
  }
}
</style>
