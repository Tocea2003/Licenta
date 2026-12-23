<script setup lang="ts">
// O variantă de călătorie: ore mari și durată, banda cu porțiunile, pașii când e deschisă.
import { computed, onUnmounted, ref } from 'vue'
import { ArrowRight, ChevronRight, Footprints, MapPinned, Share2, Star } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'
import {
  countForm, formatClock, formatDay, isSameDay, minutesBetween, stopsRidden, type TripLeg
} from '@/utils/tripPlan'
import { shareText, type ShareOutcome } from '@/utils/share'
import { tripShareText } from '@/utils/shareTrip'
import type { PlanResult } from '@/components/Sidebar.vue'
import '@/assets/motion.css'

const props = defineProps<{
  result: PlanResult
  selected: boolean
  expanded: boolean
  fastest: boolean
  /** Ora de pe ceas, ca „pleacă în N min” să nu îmbătrânească. */
  now: number
  canSave: boolean
  saved: boolean
}>()

defineEmits<{
  select: []
  showMap: []
  save: []
}>()

const { t } = useLanguage()

const duration = computed(() => minutesBetween(props.result.departureAt, props.result.arrivalAt))

/** Numărătoarea există doar pentru curse din orar care pleacă în ora următoare. */
const countdown = computed(() => {
  if (props.result.estimated) return ''
  const minutes = minutesBetween(props.now, props.result.departureAt)
  if (minutes < 0) return t('tripDeparted')
  if (minutes === 0) return t('tripLeaveNow')
  return minutes <= 60 ? t('tripLeaveIn', 'tripLeaveIn', { n: minutes }) : ''
})

const day = computed(() => isSameDay(props.now, props.result.departureAt) ? '' : formatDay(props.result.departureAt))

/** Se grăbește: cursă din orar care pleacă în cel mult 5 minute. */
const soon = computed(() => {
  const minutes = minutesBetween(props.now, props.result.departureAt)
  return !props.result.estimated && minutes >= 0 && minutes <= 5
})

// Distribuire, cu confirmare scurtă când textul ajunge doar în clipboard
const shareOutcome = ref<ShareOutcome | null>(null)
let shareTimer: number | undefined
const share = async () => {
  window.clearTimeout(shareTimer)
  shareOutcome.value = null
  const text = tripShareText(props.result, { line: t('tripLine'), estimated: t('tripEstimated'), day: day.value })
  shareOutcome.value = await shareText({ title: t('uxShareTitle'), text })
  shareTimer = window.setTimeout(() => { shareOutcome.value = null }, 4000)
}
onUnmounted(() => window.clearTimeout(shareTimer))

/** Banda: mers (punctat), autobuz (culoarea liniei), așteptare (plin, neutru). */
const strip = computed(() => {
  const parts: { kind: 'walk' | 'bus' | 'wait'; minutes: number; color?: string }[] = []
  let previousEnd: number | undefined
  for (const leg of props.result.legs) {
    if (previousEnd !== undefined && leg.start !== undefined && leg.start > previousEnd) {
      parts.push({ kind: 'wait', minutes: minutesBetween(previousEnd, leg.start) })
    }
    parts.push({ kind: leg.type, minutes: Math.max(1, leg.minutes ?? 1), color: leg.color })
    previousEnd = leg.end
  }
  return parts
})

const busLegs = computed(() => props.result.legs.filter(leg => leg.type === 'bus'))

const boarding = computed(() => busLegs.value[0])

const summary = computed(() => {
  if (busLegs.value.length > 1) {
    return `${t('tripChangeAt')} ${busLegs.value.slice(0, -1).map(leg => leg.toName).join(', ')}`
  }
  const start = boarding.value?.start
  const from = `${t('tripFrom')} ${props.result.boardingStation.name}`
  return start === undefined ? from : `${t('tripBusAt')} ${formatClock(start)} ${from}`
})

const stopsText = (leg: TripLeg) => {
  const count = stopsRidden(leg.stationCount ?? 0)
  return t(`tripStops${countForm(count)}`, 'tripStops', { n: count })
}

/** Rândurile pașilor: ora (sau durata, când nu există orar) și ce faci. */
const steps = computed(() => {
  const rows: { time: string; text: string; place: string; extra?: string; strong?: boolean }[] = []
  const when = (value: number | undefined, leg?: TripLeg) =>
    value !== undefined ? formatClock(value) : leg?.minutes ? `${leg.minutes} min` : ''

  props.result.legs.forEach(leg => {
    if (leg.type === 'walk') {
      rows.push({
        time: when(leg.start, leg),
        text: t('tripWalkTo', 'tripWalkTo', { n: leg.minutes ?? 0 }),
        place: leg.toName
      })
      return
    }
    rows.push({
      time: when(leg.start, leg),
      text: `${t('tripLine')} ${leg.routeNumber} ${t('tripFrom')}`,
      place: leg.fromName,
      extra: stopsText(leg),
      strong: true
    })
    rows.push({ time: when(leg.end), text: t('tripGetOffAt'), place: leg.toName, strong: true })
  })
  rows.push({
    time: formatClock(props.result.arrivalAt),
    text: t('tripArriveAt'),
    place: props.result.destName
  })
  return rows
})
</script>

<template>
  <article class="result-card" :class="{ selected: expanded }">
    <button type="button" class="result-main" :aria-pressed="selected" @click="$emit('select')">
      <span v-if="countdown || day || result.estimated || fastest" class="result-top">
        <span v-if="countdown" class="chip" :class="{ 'chip--soon': soon }">
          <span v-if="soon" class="chip-dot ux-pulse" aria-hidden="true"></span>{{ countdown }}
        </span>
        <span v-else-if="day" class="chip">{{ day }}</span>
        <span v-if="result.estimated" class="chip chip--estimate">{{ t('tripEstimated') }}</span>
        <span v-if="fastest" class="result-tag">{{ t('fastest') }}</span>
      </span>

      <span class="result-times">
        <span class="time">{{ result.departureTime }}</span>
        <ArrowRight :size="18" class="time-arrow" aria-hidden="true" />
        <span class="time">{{ result.arrivalTime }}</span>
        <span class="duration">{{ duration }} min</span>
      </span>

      <span class="result-strip" aria-hidden="true">
        <span
          v-for="(part, index) in strip"
          :key="index"
          class="strip-part"
          :class="`strip-part--${part.kind}`"
          :style="{ flexGrow: part.minutes, background: part.kind === 'bus' ? part.color : undefined }"
        ></span>
      </span>

      <span class="result-legs">
        <template v-for="(leg, index) in result.legs" :key="index">
          <ChevronRight v-if="index > 0" :size="14" class="leg-sep" aria-hidden="true" />
          <span v-if="leg.type === 'walk'" class="leg-walk">
            <Footprints :size="15" aria-hidden="true" />{{ leg.minutes }}
            <span class="sr-only">{{ t('tripMinutesOnFoot') }}</span>
          </span>
          <span v-else class="line-pill" :style="{ background: leg.color }">{{ leg.routeNumber }}</span>
        </template>
        <span class="result-meta">{{ summary }}</span>
      </span>
    </button>

    <Transition name="ux-expand">
    <div v-if="expanded" class="ux-expand">
    <div>
    <div class="result-details">
      <ol class="result-steps">
        <li v-for="(step, index) in steps" :key="index">
          <span class="step-time" :class="{ 'step-time--strong': step.strong }">{{ step.time }}</span>
          <span>
            {{ step.text }} <strong>{{ step.place }}</strong>
            <span v-if="step.extra" class="step-extra"> · {{ step.extra }}</span>
          </span>
        </li>
      </ol>

      <div class="result-actions">
        <button type="button" class="map-btn" @click="$emit('showMap')">
          <MapPinned :size="18" aria-hidden="true" />
          {{ t('planShowOnMap') }}
        </button>
        <button
          v-if="canSave"
          type="button"
          class="save-btn"
          :disabled="saved"
          :aria-label="saved ? t('tripDestinationSaved') : t('tripSaveDestination')"
          :title="saved ? t('tripDestinationSaved') : t('tripSaveDestination')"
          @click="$emit('save')"
        >
          <Star :size="18" :fill="saved ? 'currentColor' : 'none'" aria-hidden="true" />
        </button>
        <button type="button" class="save-btn share-btn" :aria-label="t('uxShareTrip')" :title="t('uxShareTrip')" @click="share">
          <Share2 :size="18" aria-hidden="true" />
        </button>
      </div>
      <p class="share-status" role="status">
        {{ shareOutcome === 'copied' ? t('uxCopied') : shareOutcome === 'failed' ? t('uxShareFailed') : '' }}
      </p>
    </div>
    </div>
    </div>
    </Transition>
  </article>
</template>

<style scoped>
.result-card {
  border: 1px solid var(--border-primary);
  border-radius: 16px;
  background: var(--bg-primary);
  transition: border-color 0.2s ease, box-shadow 0.2s ease;
}

.result-card:hover {
  border-color: var(--border-secondary);
}

.result-card.selected {
  border-color: var(--text-primary);
  box-shadow: 0 0 0 1px var(--text-primary), var(--shadow-sm);
}

.result-main {
  display: flex;
  flex-direction: column;
  gap: 12px;
  width: 100%;
  padding: 16px;
  border: none;
  border-radius: 16px;
  background: transparent;
  color: var(--text-primary);
  font: inherit;
  text-align: left;
  cursor: pointer;
}

.result-main:focus-visible,
.map-btn:focus-visible,
.save-btn:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.result-top {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  gap: 8px;
}

/* Din orar, nu live: fără galbenul rezervat datelor live */
.chip {
  padding: 3px 8px;
  border-radius: var(--radius-sm);
  background: var(--accent-primary-soft);
  color: var(--accent-primary);
  font-size: 12px;
  font-weight: var(--fw-bold);
}

.chip--soon {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  background: var(--accent-primary);
  color: var(--text-on-accent);
}

.chip-dot {
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: currentColor;
}

.share-status {
  margin: 0;
  font-size: 13px;
  font-weight: var(--fw-semibold);
  color: var(--text-secondary);
}

.share-status:empty {
  margin-top: -12px; /* anulează spațiul dintre elemente cât nu e mesaj */
}

.chip--estimate {
  border: 1px dashed var(--border-secondary);
  background: transparent;
  color: var(--text-secondary);
}

.result-tag {
  margin-left: auto;
  color: var(--color-success);
  font-size: 13px;
  font-weight: var(--fw-bold);
}

.result-times {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
}

.time {
  font-family: var(--font-display);
  font-size: 28px;
  font-weight: var(--fw-bold);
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
  font-size: 15px;
  font-weight: var(--fw-bold);
  white-space: nowrap;
}

.result-strip {
  display: flex;
  gap: 3px;
  height: 8px;
}

.strip-part {
  flex-basis: 0;
  min-width: 8px;
  border-radius: 4px;
}

.strip-part--walk {
  background: repeating-linear-gradient(90deg, var(--text-tertiary) 0 4px, transparent 4px 7px);
}

.strip-part--wait {
  background: var(--border-primary);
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
  margin-left: auto;
  min-width: 0;
  font-size: 13px;
  color: var(--text-secondary);
  text-align: right;
}

.result-details {
  display: flex;
  flex-direction: column;
  gap: 12px;
  margin: 0 16px;
  padding: 12px 0 16px;
  border-top: 1px solid var(--border-subtle);
}

.result-steps {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 10px;
  font-size: 14px;
  line-height: 1.4;
}

.result-steps li {
  display: grid;
  grid-template-columns: 48px minmax(0, 1fr);
  gap: 12px;
  overflow-wrap: anywhere;
}

.step-time {
  color: var(--text-secondary);
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
}

.step-time--strong {
  color: var(--text-primary);
  font-weight: var(--fw-bold);
}

.step-extra {
  color: var(--text-secondary);
}

.result-actions {
  display: flex;
  gap: 8px;
}

.map-btn {
  flex: 1;
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 8px;
  min-height: 44px;
  border: none;
  border-radius: var(--radius-md);
  background: var(--accent-primary);
  color: var(--text-on-accent);
  font: inherit;
  font-size: 15px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.map-btn:hover {
  background: var(--accent-primary-hover);
}

.save-btn {
  width: 44px;
  height: 44px;
  flex-shrink: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-md);
  background: var(--bg-primary);
  color: var(--text-primary);
  cursor: pointer;
}

.save-btn:disabled {
  color: var(--accent-primary);
  cursor: default;
}

.sr-only {
  position: absolute;
  width: 1px;
  height: 1px;
  overflow: hidden;
  clip: rect(0 0 0 0);
  white-space: nowrap;
}
</style>
