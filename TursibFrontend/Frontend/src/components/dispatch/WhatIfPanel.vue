<template>
  <div class="whatif">
    <p class="muted">{{ t('whatIfIntro') }}</p>
    <p v-if="line?.state === 'missing'" class="muted no-service" role="status">{{ t('whatIfNoService') }}</p>

    <form v-else class="form" @submit.prevent="run">
      <label class="field">{{ t('whatIfFrom') }}<input v-model="from" type="time" name="from" required /></label>
      <label class="field">{{ t('whatIfTo') }}<input v-model="to" type="time" name="to" required /></label>
      <label class="field">{{ t('whatIfHeadway') }}<input v-model="headwayMin" type="number" name="headway" min="2" max="120" /></label>
      <label class="field">{{ t('whatIfExtra') }}<input v-model="extraTrips" type="number" name="extra" min="1" max="30" /></label>
      <label class="field wide">
        {{ t('whatIfCloseFrom') }}
        <select v-model="closedFrom" name="close-from">
          <option :value="-1">{{ t('whatIfOpen') }}</option>
          <option v-for="s in closable" :key="s.index" :value="s.index">{{ s.name }}</option>
        </select>
      </label>
      <template v-if="closedFrom >= 0">
        <label class="field wide">
          {{ t('whatIfCloseTo') }}
          <select v-model="closedTo" name="close-to">
            <option v-for="s in closable.filter((c) => c.index >= closedFrom)" :key="s.index" :value="s.index">{{ s.name }}</option>
          </select>
        </label>
        <label class="field">{{ t('whatIfDetour') }}<input v-model="detourMin" type="number" name="detour" min="0" max="60" required /></label>
      </template>
      <button type="submit" class="run" :disabled="running">{{ running ? t('whatIfRunning') : t('whatIfRun') }}</button>
    </form>

    <p v-if="problem" class="problem" role="alert">{{ problem }}</p>

    <div v-if="result" class="result" aria-live="polite">
      <div class="table-wrap">
        <table>
          <thead>
            <tr>
              <th scope="col">{{ t('whatIfMetric') }}</th>
              <th scope="col">{{ t('whatIfToday') }}</th>
              <th scope="col">{{ t('whatIfChanged') }}</th>
              <th scope="col">{{ t('whatIfDelta') }}</th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="r in rows" :key="r.label">
              <th scope="row">{{ r.label }}</th>
              <td>{{ r.today }}</td>
              <td>{{ r.changed }}</td>
              <td class="delta">{{ r.delta }}</td>
            </tr>
          </tbody>
        </table>
      </div>
      <ul v-if="result.closedStops.length" class="closed">
        <li v-for="s in result.closedStops" :key="s.id">
          {{ t('whatIfClosedStop', undefined, { name: s.name, pax: Math.round(s.passengersPerHour), walk: s.walkM }) }}
        </li>
      </ul>
      <p class="muted">{{ t('whatIfNote', undefined, { n: result.seeds }) }}</p>
    </div>
  </div>
</template>

<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useLanguage } from '@/composables/useLanguage'
import { dispatchService } from '@/services/dispatchService'
import type { Mean95, Resource, WhatIfLine, WhatIfRequest, WhatIfResult } from '@/types/dispatch'

const props = defineProps<{ routeId: number; directionId: number }>()
const { t } = useLanguage()

const line = ref<Resource<WhatIfLine> | null>(null)
const from = ref('07:00')
const to = ref('10:00')
/** un câmp numeric golit de utilizator devine șir gol */
const headwayMin = ref<number | ''>('')
const extraTrips = ref<number | ''>('')
const detourMin = ref<number | ''>(3)
/** indexuri în lista de stații: aceeași stație poate apărea de două ori pe o linie circulară */
const closedFrom = ref(-1)
const closedTo = ref(-1)
const running = ref(false)
const problem = ref('')
const result = ref<WhatIfResult | null>(null)
let request = 0

const stops = computed(() => (line.value?.state === 'ok' ? line.value.data.stops : []))
/** capetele liniei nu se pot închide */
const closable = computed(() => stops.value.map((s, index) => ({ ...s, index })).slice(1, -1))

watch(
  () => [props.routeId, props.directionId] as const,
  async ([routeId, directionId]) => {
    const own = ++request
    line.value = null
    result.value = null
    problem.value = ''
    running.value = false
    closedFrom.value = -1
    const answer = await dispatchService.getWhatIfLine(routeId, directionId)
    if (own === request) line.value = answer
  },
  { immediate: true },
)

watch(closedFrom, (index) => {
  if (closedTo.value < index || index < 0) closedTo.value = index
})

async function run() {
  const body: WhatIfRequest = { routeId: props.routeId, directionId: props.directionId, from: from.value, to: to.value }
  if (headwayMin.value !== '') body.headwaySec = Math.round(headwayMin.value * 60)
  if (extraTrips.value !== '') body.extraTrips = extraTrips.value
  const first = stops.value[closedFrom.value]
  const last = stops.value[closedTo.value]
  if (first && last) {
    body.closedFromStopId = first.id
    body.closedToStopId = last.id
    body.detourSec = Math.round((detourMin.value || 0) * 60)
  }
  result.value = null
  problem.value = ''
  if (body.headwaySec === undefined && body.extraTrips === undefined && body.closedFromStopId === undefined) {
    problem.value = t('whatIfNoChange')
    return
  }
  const own = ++request
  running.value = true
  const answer = await dispatchService.runWhatIf(body)
  if (own !== request) return // între timp s-a ales altă linie
  running.value = false
  if (answer.state === 'ok') result.value = answer.data
  else problem.value = answer.state === 'missing' ? t('whatIfNoService') : `${t('whatIfFailed')}: ${answer.message}`
}

const signed = (v: number, digits: number) => {
  const text = Math.abs(v).toFixed(digits)
  return Number(text) === 0 ? text : `${v < 0 ? '−' : '+'}${text}`
}

const rows = computed(() => {
  const r = result.value
  if (!r) return []
  const count = (label: string, a: number, b: number, digits = 0) => ({
    label: t(label), today: a.toFixed(digits), changed: b.toFixed(digits), delta: signed(b - a, digits),
  })
  const mean = (label: string, a: Mean95, b: Mean95, d: Mean95, digits: number, unit = 1) => ({
    label: t(label),
    today: a.mean === null ? '–' : (a.mean / unit).toFixed(digits),
    changed: b.mean === null ? '–' : (b.mean / unit).toFixed(digits),
    delta: d.mean === null || d.ci95 === null ? '–' : `${signed(d.mean / unit, digits)} ± ${(d.ci95 / unit).toFixed(digits)}`,
  })
  const { today: a, changed: b } = r
  return [
    mean('whatIfWait', a.waitSec, b.waitSec, r.deltaWaitSec, 1, 60),
    mean('whatIfTripTime', a.tripTimeSec, b.tripTimeSec, r.deltaTripTimeSec, 1, 60),
    mean('whatIfCv', a.headwayCv, b.headwayCv, r.deltaHeadwayCv, 2),
    mean('whatIfEpisodes', a.bunchingEpisodes, b.bunchingEpisodes, r.deltaBunchingEpisodes, 1),
    count('whatIfTrips', a.trips, b.trips),
    count('whatIfBuses', a.peakBuses, b.peakBuses),
    count('whatIfKm', a.vehicleKm, b.vehicleKm, 1),
  ]
})
</script>

<style scoped>
.muted {
  margin: 0 0 12px;
  color: var(--text-secondary);
  font-size: var(--text-sm);
}
.form {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(9rem, 1fr));
  align-items: end;
  gap: 12px;
}
.field {
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
  color: var(--text-secondary);
  font-size: var(--text-xs);
  font-weight: var(--fw-semibold);
}
.wide {
  grid-column: span 2;
}
.field input,
.field select {
  width: 100%;
  min-height: 44px;
  padding: 0 10px;
  border: 1px solid var(--border-color);
  border-radius: var(--radius-md);
  background: var(--bg-elevated);
  color: var(--text-primary);
  font: inherit;
  font-size: var(--text-sm);
}
.run {
  min-height: 44px;
  padding: 0 18px;
  border: 0;
  border-radius: var(--radius-md);
  background: var(--accent-primary);
  color: var(--text-on-accent, #fff);
  font: inherit;
  font-weight: var(--fw-semibold);
  cursor: pointer;
}
.run:disabled {
  opacity: 0.6;
  cursor: progress;
}
.problem {
  margin: 12px 0 0;
  color: var(--color-danger, #b3261e);
  font-size: var(--text-sm);
}
.result {
  margin-top: 16px;
}
.table-wrap {
  overflow-x: auto;
}
table {
  width: 100%;
  border-collapse: collapse;
  font-size: var(--text-sm);
  font-variant-numeric: tabular-nums;
}
th,
td {
  padding: 8px 10px;
  border-bottom: 1px solid var(--border-color);
  text-align: right;
  white-space: nowrap;
}
th:first-child {
  text-align: left;
  white-space: normal;
}
thead th {
  color: var(--text-secondary);
  font-size: var(--text-xs);
}
tbody th {
  font-weight: var(--fw-regular, 400);
}
.delta {
  font-weight: var(--fw-semibold);
}
.closed {
  margin: 12px 0;
  padding-left: 18px;
  font-size: var(--text-sm);
}
.result > .muted {
  margin: 12px 0 0;
}
</style>
