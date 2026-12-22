<template>
  <div ref="host" class="marey">
    <svg
      class="marey-svg"
      :viewBox="`0 0 ${model.width} ${model.height}`"
      :width="model.width"
      :height="model.height"
      role="img"
      :aria-label="t('dispatchMareyAria')"
    >
      <!-- linii orizontale: o stație = o distanță pe traseul canonic -->
      <g class="marey-grid">
        <g v-for="g in model.yGrid" :key="g.stopId">
          <line class="marey-stop-line" :x1="model.plot.left" :x2="model.plot.right" :y1="g.y" :y2="g.y" />
          <text v-if="g.visible" class="marey-stop-label" :x="model.plot.left - 8" :y="g.y" text-anchor="end" dominant-baseline="middle">
            {{ shorten(g.label) }}
          </text>
        </g>
      </g>

      <!-- axa timpului -->
      <g class="marey-axis">
        <g v-for="tk in model.xTicks" :key="tk.label">
          <line class="marey-tick-line" :x1="tk.x" :x2="tk.x" :y1="model.plot.top" :y2="model.plot.bottom" />
          <text class="marey-tick-label" :x="tk.x" :y="model.plot.bottom + 18" text-anchor="middle">{{ tk.label }}</text>
        </g>
      </g>

      <defs>
        <clipPath :id="clipId">
          <rect :x="model.plot.left" :y="model.plot.top" :width="model.plot.right - model.plot.left" :height="model.plot.bottom - model.plot.top" />
        </clipPath>
      </defs>

      <g :clip-path="`url(#${clipId})`">
        <path v-for="s in model.scheduled" :key="s.tripId" class="marey-scheduled" :d="s.path" fill="none">
          <title>{{ t('dispatchScheduledTrip') }} {{ s.tripId }}</title>
        </path>

        <g v-for="v in model.vehicles" :key="v.vehicleId" class="marey-vehicle" :data-vehicle="v.vehicleId">
          <path v-for="(d, i) in v.paths" :key="`a${i}`" class="marey-actual" :d="d" fill="none">
            <title>{{ v.vehicleId }}</title>
          </path>
          <path v-for="(d, i) in v.highlights" :key="`b${i}`" class="marey-bunched" :d="d" fill="none">
            <title>{{ v.vehicleId }} · {{ t('dispatchBunched') }}</title>
          </path>
          <circle
            v-for="(dot, i) in v.dots"
            :key="`c${i}`"
            class="marey-dot"
            :class="`marey-dot-${dot.kind}`"
            :cx="dot.x"
            :cy="dot.y"
            :r="dot.kind === 'single' ? 6 : 4.5"
          >
            <title>{{ v.vehicleId }}</title>
          </circle>
        </g>

        <line v-if="model.nowX !== null" class="marey-now" :x1="model.nowX" :x2="model.nowX" :y1="model.plot.top" :y2="model.plot.bottom" />
      </g>

      <rect class="marey-frame" :x="model.plot.left" :y="model.plot.top" :width="model.plot.right - model.plot.left" :height="model.plot.bottom - model.plot.top" fill="none" />
    </svg>

    <ul class="marey-legend" aria-hidden="true">
      <li><span class="swatch swatch-scheduled"></span>{{ t('dispatchLegendScheduled') }}</li>
      <li><span class="swatch swatch-actual"></span>{{ t('dispatchLegendActual') }}</li>
      <li><span class="swatch swatch-dot"></span>{{ t('dispatchLegendCurrent') }}</li>
      <li><span class="swatch swatch-bunched"></span>{{ t('dispatchLegendBunched') }}</li>
    </ul>
  </div>
</template>

<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref } from 'vue'
import { useLanguage } from '@/composables/useLanguage'
import { buildMareyModel, DEFAULT_WINDOW_MIN } from '@/utils/marey'
import type { BunchingEvent, HeadwaySample, RouteTrajectories } from '@/types/dispatch'

const props = withDefaults(
  defineProps<{
    data: RouteTrajectories | null
    samples?: HeadwaySample[]
    events?: BunchingEvent[]
    /** secunde unix „acum”; implicit ceasul local, injectabil pentru teste */
    nowUnix?: number
    /** fereastra de timp vizibilă (minute), centrată pe „acum” */
    windowMin?: number
    clockOffsetMin?: number
    width?: number
  }>(),
  { samples: () => [], events: () => [], nowUnix: undefined, windowMin: DEFAULT_WINDOW_MIN, clockOffsetMin: 0, width: undefined },
)

const { t } = useLanguage()

const host = ref<HTMLElement | null>(null)
const measured = ref(900)
let observer: ResizeObserver | null = null

onMounted(() => {
  if (!host.value || typeof ResizeObserver === 'undefined') return
  observer = new ResizeObserver((entries) => {
    const w = entries[0]?.contentRect.width
    if (w && w > 320) measured.value = Math.floor(w)
  })
  observer.observe(host.value)
})
onBeforeUnmount(() => observer?.disconnect())

let uid = 0
const clipId = `marey-clip-${++uid}-${Math.random().toString(36).slice(2, 7)}`

const model = computed(() =>
  buildMareyModel(props.data, {
    width: props.width ?? measured.value,
    nowUnix: props.nowUnix ?? Math.floor(Date.now() / 1000),
    windowMin: props.windowMin,
    clockOffsetMin: props.clockOffsetMin,
    samples: props.samples,
    events: props.events,
  }),
)

const shorten = (s: string) => (s.length > 22 ? `${s.slice(0, 21)}…` : s)
</script>

<style scoped>
.marey {
  width: 100%;
  overflow-x: auto;
}
.marey-svg {
  display: block;
  max-width: 100%;
  height: auto;
  font-family: var(--font-sans);
}
.marey-stop-line {
  stroke: var(--border-subtle);
  stroke-width: 1;
}
.marey-stop-label {
  fill: var(--text-secondary);
  font-size: 11px;
}
.marey-tick-line {
  stroke: var(--border-subtle);
  stroke-width: 1;
  stroke-dasharray: 2 4;
}
.marey-tick-label {
  fill: var(--text-secondary);
  font-family: var(--font-display);
  font-size: 11px;
  font-variant-numeric: tabular-nums;
}
.marey-frame {
  stroke: var(--border-color);
  stroke-width: 1;
}
.marey-scheduled {
  stroke: var(--text-tertiary);
  stroke-width: 1.25;
  stroke-dasharray: 5 4;
  opacity: 0.8;
}
.marey-actual {
  stroke: var(--accent-primary);
  stroke-width: 2;
  stroke-linejoin: round;
  stroke-linecap: round;
}
.marey-bunched {
  stroke: var(--live);
  stroke-width: 4;
  stroke-linejoin: round;
  stroke-linecap: round;
}
.marey-dot {
  stroke: var(--bg-elevated);
  stroke-width: 2;
}
.marey-dot-current {
  fill: var(--accent-primary);
}
.marey-dot-single {
  fill: var(--accent-primary);
  stroke: var(--text-primary);
  stroke-width: 2;
}
.marey-now {
  stroke: var(--live);
  stroke-width: 1;
  opacity: 0.7;
}

.marey-legend {
  display: flex;
  flex-wrap: wrap;
  gap: 16px;
  margin: 8px 0 0;
  padding: 0;
  list-style: none;
  font-size: var(--text-xs);
  color: var(--text-secondary);
}
.marey-legend li {
  display: inline-flex;
  align-items: center;
  gap: 6px;
}
.swatch {
  display: inline-block;
  width: 22px;
  height: 0;
  border-top: 2px solid;
}
.swatch-scheduled {
  border-top: 2px dashed var(--text-tertiary);
}
.swatch-actual {
  border-top-color: var(--accent-primary);
}
.swatch-dot {
  width: 10px;
  height: 10px;
  border: 2px solid var(--bg-elevated);
  border-radius: 50%;
  background: var(--accent-primary);
  box-shadow: 0 0 0 1px var(--border-color);
}
.swatch-bunched {
  border-top: 4px solid var(--live);
}
</style>
