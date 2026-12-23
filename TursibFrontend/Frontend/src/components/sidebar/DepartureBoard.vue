<script setup lang="ts">
// Tabela de plecări a unei stații (din orar), cu filtru pe linie.
import { computed, ref, watch } from 'vue'
import { CalendarX2, MapPinned, ServerOff } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'
import PanelSkeleton from '@/components/sidebar/PanelSkeleton.vue'
import PanelState from '@/components/sidebar/PanelState.vue'
import RefreshBar from '@/components/page/RefreshBar.vue'
import { formatClock } from '@/utils/marey'
import { bucharestClock } from '@/utils/timetablePositions'
import '@/assets/motion.css'

export interface Departure {
  key: string
  routeNumber: string
  routeName: string
  direction: string
  arrivalTime: number
  countdown: number
  color: string
}

/** De la câte secunde în jos o plecare e „imediată”. */
const SOON_SECONDS = 5 * 60

const props = defineProps<{
  stationName: string
  departures: Departure[]
  loading: boolean
  error: boolean
  /** Ultimul orar primit (ms); lipsește până la primul răspuns. */
  updatedAt?: number | null
  refreshing?: boolean
  refreshFailed?: boolean
}>()

defineEmits<{
  retry: []
  refresh: []
  showMap: []
}>()

const { t } = useLanguage()

const MAX_ROWS = 10
const line = ref<string | null>(null)

watch(() => props.stationName, () => { line.value = null })

const lines = computed(() => {
  const byNumber = new Map(props.departures.map(d => [d.routeNumber, d.color]))
  return [...byNumber.keys()].sort((a, b) => a.localeCompare(b, undefined, { numeric: true }))
})

// Linia filtrată poate să nu mai aibă plecări: atunci le arătăm pe toate
const activeLine = computed(() => line.value && lines.value.includes(line.value) ? line.value : null)

const rows = computed(() =>
  props.departures.filter(d => !activeLine.value || d.routeNumber === activeLine.value).slice(0, MAX_ROWS))

const waiting = (seconds: number) => {
  const n = Math.floor(seconds / 60)
  if (seconds < 60) return t('tripUnderMinute')
  return seconds <= SOON_SECONDS ? t('tripLeaveIn', 'tripLeaveIn', { n }) : t('tripInMinutes', 'tripInMinutes', { n })
}

/** Ora plecării în Sibiu, nu în fusul dispozitivului. */
const clock = (timestamp: number) => formatClock(bucharestClock(timestamp).sec)
</script>

<template>
  <div class="board">
    <div class="board-header">
      <div class="board-top">
        <div class="board-heading">
          <span class="board-eyebrow">{{ t('stationLabel') }}</span>
          <h2 class="board-title">{{ stationName }}</h2>
        </div>
        <button type="button" class="board-map" :aria-label="t('planShowOnMap')" @click="$emit('showMap')">
          <MapPinned :size="20" aria-hidden="true" />
        </button>
      </div>

      <div v-if="!loading && !error && lines.length > 1" class="board-filter" role="group" :aria-label="t('tripFilterLines')">
        <button type="button" :class="{ active: !activeLine }" :aria-pressed="!activeLine" @click="line = null">
          {{ t('tripAllLines') }}
        </button>
        <button
          v-for="number in lines"
          :key="number"
          type="button"
          :class="{ active: activeLine === number }"
          :aria-pressed="activeLine === number"
          @click="line = number"
        >
          {{ number }}
        </button>
      </div>
    </div>

    <PanelSkeleton v-if="loading" :label="t('loadingSchedule')" :count="4" />

    <PanelState
      v-else-if="error"
      tone="error"
      retryable
      :icon="ServerOff"
      :title="t('planOfflineTitle')"
      :text="t('planScheduleError')"
      @retry="$emit('retry')"
    />

    <RefreshBar
      v-if="!loading && !error && updatedAt"
      :updated-at="updatedAt"
      :refreshing="refreshing ?? false"
      :failed="refreshFailed"
      @refresh="$emit('refresh')"
    />

    <PanelState
      v-if="!loading && !error && departures.length === 0"
      :retryable="!updatedAt"
      :icon="CalendarX2"
      :title="t('noServicesNextHour')"
      @retry="$emit('retry')"
    />

    <template v-if="!loading && !error && departures.length > 0">
      <div class="board-columns">
        <span>{{ t('tripLineDirection') }}</span><span>{{ t('tripDeparts') }}</span>
      </div>
      <ul class="departures" :aria-label="t('planNextHour')">
        <li v-for="(departure, index) in rows" :key="departure.key" class="departure ux-rise" :style="{ '--ux-i': index }">
          <span class="line-pill line-pill--lg" :style="{ background: departure.color }">{{ departure.routeNumber }}</span>
          <span class="departure-info">
            <span class="departure-dest">{{ departure.direction || departure.routeName }}</span>
            <span class="departure-sub">{{ t('tripFromTimetable') }} · {{ departure.routeName }}</span>
          </span>
          <span class="departure-when">
            <span class="departure-time">{{ clock(departure.arrivalTime) }}</span>
            <span class="departure-wait" :class="{ soon: departure.countdown <= SOON_SECONDS }">{{ waiting(departure.countdown) }}</span>
          </span>
        </li>
      </ul>
    </template>
  </div>
</template>

<style scoped>
.board {
  display: flex;
  flex-direction: column;
  gap: 10px;
}

/* Antet închis în ambele teme, ca un panou de stație */
.board-header {
  display: flex;
  flex-direction: column;
  gap: 14px;
  padding: 16px;
  border-radius: 16px;
  background: #16181d;
  color: #fff;
}

:global(.dark .sidebar .board-header) {
  background: var(--bg-tertiary);
}

.board-top {
  display: flex;
  align-items: flex-start;
  gap: 8px;
}

.board-heading {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: 4px;
}

.board-eyebrow {
  font-size: 12px;
  font-weight: var(--fw-semibold);
  letter-spacing: 0.06em;
  text-transform: uppercase;
  color: #b9bcc4;
}

.board-title {
  margin: 0;
  font-size: 28px;
  font-weight: var(--fw-heavy);
  line-height: 1.15;
  letter-spacing: -0.02em;
  overflow-wrap: anywhere;
}

.board-map {
  width: 44px;
  height: 44px;
  flex-shrink: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  border: 1px solid #3a3e48;
  border-radius: 12px;
  background: transparent;
  color: #fff;
  cursor: pointer;
}

.board-map:hover {
  background: rgba(255, 255, 255, 0.12);
}

.board-filter {
  display: flex;
  flex-wrap: wrap;
  gap: 8px;
}

.board-filter button {
  min-width: 44px;
  min-height: 44px;
  padding: 0 12px;
  border: 1px solid #3a3e48;
  border-radius: 22px;
  background: transparent;
  color: #fff;
  font: inherit;
  font-size: 14px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.board-filter button.active {
  border-color: #fff;
  background: #fff;
  color: #16181d;
}

.board-map:focus-visible,
.board-filter button:focus-visible {
  outline: none;
  box-shadow: 0 0 0 3px #8aa2f5;
}

.board-columns {
  display: flex;
  justify-content: space-between;
  padding: 4px 8px 0;
  font-size: 12px;
  font-weight: var(--fw-bold);
  letter-spacing: 0.06em;
  text-transform: uppercase;
  color: var(--text-secondary);
}

.departures {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.departure {
  display: flex;
  align-items: center;
  gap: 12px;
  padding: 12px;
  border-radius: 14px;
  background: var(--bg-primary);
}

.departure-info {
  flex: 1;
  min-width: 0;
  display: flex;
  flex-direction: column;
}

.departure-dest {
  font-size: 16px;
  font-weight: var(--fw-bold);
  line-height: 1.3;
}

.departure-sub {
  font-size: 13px;
  color: var(--text-secondary);
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}

.departure-when {
  display: flex;
  flex-direction: column;
  align-items: flex-end;
  flex-shrink: 0;
  font-variant-numeric: tabular-nums;
}

.departure-time {
  font-family: var(--font-display);
  font-size: 22px;
  font-weight: var(--fw-heavy);
  line-height: 1.15;
}

.departure-wait {
  font-size: 12px;
  color: var(--text-secondary);
}

.departure-wait.soon {
  margin-top: 2px;
  padding: 2px 8px;
  border-radius: var(--radius-full);
  background: var(--accent-primary);
  color: var(--text-on-accent);
  font-weight: var(--fw-bold);
}
</style>
