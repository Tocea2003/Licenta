<script setup lang="ts">
import { computed, ref } from 'vue'
import { CalendarClock, CircleHelp, CloudOff, LoaderCircle, RefreshCw, WifiOff, X } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'
import type { ApiState } from '@/composables/useApiHealth'
import type { LiveStatus } from '@/utils/mapStatus'

const props = defineProps<{
  status: LiveStatus
  title: string
  detail: string
  apiState: ApiState
  /** API-ul răspunde din nou, dar pagina trebuie reîncărcată ca să aducă datele lipsă */
  needsReload: boolean
  /** traseul afișat pe hartă, dacă există */
  route: { label: string; color: string } | null
  /** un panou de călătorie ocupă colțul: ascundem starea live și legenda */
  compact: boolean
  /** stratul de poziții estimate din orar: nimic, oferit, se încarcă, pornit sau indisponibil */
  timetable: 'none' | 'offer' | 'loading' | 'on' | 'failed'
  /** câte curse sunt acum în desfășurare după orar */
  timetableRunning: number | null
}>()

defineEmits<{
  closeRoute: []
  retry: []
  reload: []
  toggleTimetable: []
}>()

const { t } = useLanguage()

const legendOpen = ref(false)
const tone = computed(() => {
  if (props.status === 'live') return 'live'
  if (props.status === 'offline' || props.status === 'disconnected') return 'error'
  return 'idle'
})
</script>

<template>
  <div class="map-dock">
    <div v-if="apiState === 'down' || apiState === 'slow' || needsReload" class="api-banner" :class="`api-banner--${apiState}`" role="alert">
      <LoaderCircle v-if="apiState === 'slow'" :size="20" class="spin" aria-hidden="true" />
      <CloudOff v-else :size="20" aria-hidden="true" />
      <p>{{ apiState === 'slow' ? t('mapApiSlow') : apiState === 'down' ? t('mapApiDown') : t('mapApiRecovered') }}</p>
      <button v-if="apiState === 'down'" type="button" class="api-banner__btn" @click="$emit('retry')">{{ t('retry') }}</button>
      <button v-else-if="needsReload" type="button" class="api-banner__btn" @click="$emit('reload')">{{ t('mapReload') }}</button>
    </div>

    <div v-if="route" class="route-bar">
      <span class="route-bar__label">{{ t('homeSelectedLine') }}</span>
      <span class="line-pill line-pill--lg" :style="{ background: route.color }">{{ route.label }}</span>
      <button type="button" class="route-bar__close" @click="$emit('closeRoute')">
        {{ t('closeRoute') }}
        <X :size="18" aria-hidden="true" />
      </button>
    </div>

    <!-- cardul autobuzului ales -->
    <slot />

    <div v-if="timetable === 'on'" class="timetable-on" role="status">
      <CalendarClock :size="18" aria-hidden="true" />
      <span class="timetable-on__text">
        <strong>{{ t('liveTimetableBadge') }}</strong>
        <span v-if="timetableRunning === 0">{{ t('liveTimetableNone') }}</span>
        <span v-else>{{ t('liveTimetableNotLive') }}</span>
      </span>
      <button type="button" class="timetable-btn" @click="$emit('toggleTimetable')">{{ t('liveTimetableHide') }}</button>
    </div>
    <button
      v-else-if="timetable === 'offer' || timetable === 'loading'"
      type="button"
      class="timetable-btn timetable-btn--offer"
      :aria-busy="timetable === 'loading'"
      @click="$emit('toggleTimetable')"
    >
      <LoaderCircle v-if="timetable === 'loading'" :size="18" class="spin" aria-hidden="true" />
      <CalendarClock v-else :size="18" aria-hidden="true" />
      {{ timetable === 'loading' ? t('liveTimetableLoading') : t('liveTimetableShow') }}
    </button>
    <p v-else-if="timetable === 'failed'" class="timetable-failed" role="status">{{ t('liveTimetableUnavailable') }}</p>

    <template v-if="!compact">
      <div v-if="legendOpen" id="map-legend" class="legend">
        <h2 class="legend__title">{{ t('mapLegend') }}</h2>
        <ul>
          <li><span class="legend__icon"><span class="legend__bus">5</span></span>{{ t('mapLegendBus') }}</li>
          <li><span class="legend__icon"><span class="legend__bus legend__bus--delayed">5</span></span>{{ t('mapLegendDelayed') }}</li>
          <li v-if="timetable === 'on'"><span class="legend__icon"><span class="legend__bus legend__bus--ghost">5</span></span>{{ t('liveLegendEstimate') }}</li>
          <li><span class="legend__icon"><span class="legend__stop"></span></span>{{ t('mapLegendStop') }}</li>
          <li><span class="legend__icon"><span class="legend__user"></span></span>{{ t('yourLocation') }}</li>
          <li><span class="legend__icon"><span class="legend__walk"></span></span>{{ t('mapLegendWalk') }}</li>
        </ul>
      </div>

      <button
        type="button"
        class="status-chip"
        :class="`status-chip--${tone}`"
        :aria-expanded="legendOpen"
        aria-controls="map-legend"
        :title="t('mapLegend')"
        @click="legendOpen = !legendOpen"
      >
        <WifiOff v-if="status === 'offline' || status === 'disconnected'" :size="18" aria-hidden="true" />
        <LoaderCircle v-else-if="status === 'connecting'" :size="18" class="spin" aria-hidden="true" />
        <RefreshCw v-else-if="status === 'delayed'" :size="18" aria-hidden="true" />
        <span v-else class="status-dot" aria-hidden="true"></span>
        <span class="status-chip__text">
          <span class="status-chip__title" aria-live="polite">{{ title }}</span>
          <span v-if="detail" class="status-chip__detail">{{ detail }}</span>
        </span>
        <span v-if="route" class="status-chip__line">{{ t('homeSelectedLine') }} <strong>{{ route.label }}</strong></span>
        <CircleHelp :size="18" class="status-chip__help" aria-hidden="true" />
      </button>
    </template>
  </div>
</template>

<style scoped>
.map-dock {
  position: absolute;
  left: 16px;
  bottom: 16px;
  z-index: 950;
  display: flex;
  flex-direction: column;
  align-items: flex-start;
  gap: 8px;
  max-width: min(360px, calc(100% - 32px));
  pointer-events: none;
  font-family: var(--font-sans);
  font-variant-numeric: tabular-nums;
}

.map-dock > * {
  pointer-events: auto;
}

.status-chip,
.route-bar,
.legend,
.api-banner,
.timetable-on,
.timetable-btn--offer,
.timetable-failed {
  border: 1px solid var(--border-subtle);
  border-radius: var(--radius-lg);
  background: var(--bg-primary);
  color: var(--text-primary);
  box-shadow: var(--shadow-lg);
}

.status-chip {
  display: flex;
  align-items: center;
  gap: 12px;
  max-width: 100%;
  min-height: 44px;
  padding: 8px 14px;
  border: none;
  border-radius: 12px;
  box-shadow: 0 2px 8px rgba(22, 24, 29, 0.12);
  font: inherit;
  font-size: 13px;
  text-align: left;
  cursor: pointer;
}

.status-chip:focus-visible,
.timetable-btn:focus-visible,
.route-bar__close:focus-visible,
.api-banner__btn:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.status-chip > svg {
  flex-shrink: 0;
}

.status-chip--error {
  box-shadow: inset 0 0 0 1px var(--color-danger), 0 2px 8px rgba(22, 24, 29, 0.12);
  color: var(--color-danger);
}

.status-chip__text {
  display: flex;
  flex-wrap: wrap;
  align-items: baseline;
  column-gap: 6px;
  min-width: 0;
}

.status-chip__title {
  font-weight: var(--fw-bold);
}

.status-chip__detail {
  color: var(--text-secondary);
}

.status-chip__line {
  padding-left: 12px;
  border-left: 1px solid var(--border-primary);
  color: var(--text-secondary);
  white-space: nowrap;
}
.status-chip__line strong {
  color: var(--text-primary);
}

.status-chip__help {
  flex-shrink: 0;
  color: var(--text-tertiary);
}

.status-dot {
  width: 8px;
  height: 8px;
  flex-shrink: 0;
  border-radius: 50%;
  background: var(--text-tertiary);
}

.status-chip--live .status-dot {
  background: var(--color-success);
}

.spin {
  animation: spin 0.9s linear infinite;
}

@keyframes spin {
  to { transform: rotate(360deg); }
}

.timetable-on {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 6px 6px 6px 14px;
  /* linie întreruptă: aceeași convenție ca insignele estimate */
  border: 2px dashed var(--border-secondary);
  font-size: 12px;
}

.timetable-on > svg {
  flex-shrink: 0;
}

.timetable-on__text {
  display: flex;
  flex-direction: column;
  min-width: 0;
  color: var(--text-secondary);
}

.timetable-on__text strong {
  color: var(--text-primary);
  font-size: 13px;
}

.timetable-btn {
  display: inline-flex;
  flex-shrink: 0;
  align-items: center;
  justify-content: center;
  gap: 8px;
  min-height: 44px;
  padding: 0 14px;
  border: none;
  border-radius: var(--radius-md);
  background: var(--bg-tertiary);
  color: var(--text-primary);
  font: inherit;
  font-size: 13px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.timetable-btn--offer {
  border: 1px solid var(--border-subtle);
  border-radius: var(--radius-full);
  background: var(--bg-primary);
}

.timetable-failed {
  margin: 0;
  padding: 10px 14px;
  font-size: 13px;
}

.route-bar {
  display: flex;
  align-items: center;
  gap: 8px;
  padding: 4px 4px 4px 6px;
  border-radius: var(--radius-full);
}

.route-bar .line-pill {
  border-radius: var(--radius-full);
}

/* pe desktop eticheta e deja în starea de jos */
.route-bar__label {
  display: none;
  padding-left: 8px;
  font-size: 13px;
  color: var(--text-secondary);
  white-space: nowrap;
}

.route-bar__close {
  display: flex;
  align-items: center;
  gap: 8px;
  min-height: 44px;
  padding: 0 14px;
  border: none;
  border-radius: var(--radius-full);
  background: var(--bg-inverse);
  color: var(--text-inverse);
  font: inherit;
  font-size: 14px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.api-banner {
  display: flex;
  align-items: center;
  gap: 10px;
  padding: 10px 12px;
  border-color: var(--color-warning);
}

.api-banner--down {
  border-color: var(--color-danger);
}

.api-banner > svg {
  flex-shrink: 0;
}

.api-banner p {
  margin: 0;
  font-size: 13px;
  line-height: 1.4;
}

.api-banner__btn {
  flex-shrink: 0;
  min-height: 44px;
  padding: 0 14px;
  border: none;
  border-radius: var(--radius-md);
  background: var(--accent-primary);
  color: var(--text-on-accent);
  font: inherit;
  font-size: 13px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.legend {
  width: 280px;
  max-width: 100%;
  padding: 12px 14px;
}

.legend__title {
  margin: 0 0 8px;
  font-size: 12px;
  font-weight: var(--fw-bold);
  letter-spacing: 0.06em;
  text-transform: uppercase;
  color: var(--text-secondary);
}

.legend ul {
  margin: 0;
  padding: 0;
  list-style: none;
}

.legend li {
  display: flex;
  align-items: center;
  gap: 12px;
  min-height: 32px;
  font-size: 13px;
}

.legend__icon {
  display: flex;
  justify-content: center;
  width: 32px;
  flex-shrink: 0;
}

.legend__bus {
  padding: 3px 7px;
  border-radius: 6px;
  background: var(--accent-primary);
  color: var(--text-on-accent);
  font-family: var(--font-display);
  font-size: 12px;
  font-weight: var(--fw-heavy);
  line-height: 1;
}

.legend__bus--ghost {
  background: var(--bg-primary);
  border: 2px dashed var(--accent-primary);
  color: var(--accent-primary);
}

.legend__bus--delayed {
  opacity: 0.55;
  filter: grayscale(0.8);
}

.legend__stop {
  width: 14px;
  height: 14px;
  border: 3px solid var(--accent-primary);
  border-radius: 50%;
  background: #fff;
}

.legend__user {
  width: 14px;
  height: 14px;
  border: 3px solid #fff;
  border-radius: 50%;
  background: #1e3fae;
  box-shadow: 0 0 0 4px rgba(30, 63, 174, 0.25);
}

.legend__walk {
  width: 26px;
  border-top: 4px dotted var(--text-primary);
}

/* Pe telefon starea live stă în panoul de jos; aici rămân doar avertismentele și linia aleasă,
   sub căutare și filtre */
@media (max-width: 767px) {
  .map-dock {
    left: 16px;
    right: 16px;
    top: calc(max(16px, env(safe-area-inset-top, 0px)) + 112px);
    bottom: auto;
    align-items: center;
    max-width: none;
  }

  .status-chip,
  .legend {
    display: none;
  }

  .route-bar__label {
    display: inline;
  }
}

@media (prefers-reduced-motion: reduce) {
  .spin {
    animation: none;
  }
}
</style>
