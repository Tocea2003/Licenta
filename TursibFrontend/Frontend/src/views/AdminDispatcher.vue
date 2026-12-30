<template>
  <div class="dispatcher">
    <header class="page-header">
      <div>
        <h2>{{ t('dispatchTitle') }}</h2>
        <p class="subtitle">{{ t('dispatchSubtitle') }}</p>
      </div>
      <div class="header-status">
        <span class="conn-status" role="status">
          <template v-if="twinReady">
            <span v-if="twinStatus === 'live'" class="live-badge">{{ t('dispatchLive') }}</span>
            <span v-else-if="twinStatus === 'reconnecting'" class="poll-badge">{{ t('dispatchReconnecting') }}</span>
            <span v-else class="poll-badge">{{ t('dispatchPolling', undefined, { n: POLL_MS / 1000 }) }}</span>
          </template>
        </span>
        <span v-if="lastUpdated" class="updated">{{ t('dispatchUpdated') }} {{ formatUnixTime(lastUpdated) }}</span>
        <button type="button" class="icon-btn" :aria-label="t('dispatchRefresh')" :disabled="loading" @click="refresh()">
          <RefreshCw :size="18" aria-hidden="true" :class="{ spin: loading }" />
        </button>
      </div>
    </header>

    <div class="controls">
      <label class="field">
        <span class="field-label">{{ t('dispatchRoute') }}</span>
        <span class="select-wrap">
          <span v-if="selectedRoute" class="line-pill" :style="{ background: selectedRoute.color || 'var(--accent-primary)' }">{{ selectedRoute.routeNumber }}</span>
          <select v-model.number="routeId" class="select" :aria-label="t('dispatchRoute')">
            <option v-for="r in routes" :key="r.id" :value="r.id">{{ r.routeNumber }} · {{ r.name }}</option>
          </select>
        </span>
      </label>

      <div class="field">
        <span class="field-label" id="dir-label">{{ t('dispatchDirection') }}</span>
        <div class="segmented" role="group" aria-labelledby="dir-label">
          <button
            v-for="d in [0, 1]"
            :key="d"
            type="button"
            class="seg-btn"
            :class="{ active: directionId === d }"
            :aria-pressed="directionId === d"
            @click="directionId = d"
          >
            {{ d === 0 ? t('dispatchOutbound') : t('dispatchInbound') }}
          </button>
        </div>
      </div>

      <p v-if="terminals" class="terminals">{{ terminals.first }} <ArrowRight :size="14" aria-hidden="true" /> {{ terminals.last }}</p>
    </div>

    <div v-if="routesError" class="notice notice-error" role="alert">{{ t('dispatchRoutesError') }}</div>

    <div v-else-if="initialLoading" class="notice">{{ t('loading') }}</div>

    <div v-else-if="twinOffline" class="empty-state" role="status">
      <ServerOff :size="28" aria-hidden="true" />
      <h3>{{ t('dispatchTwinOffTitle') }}</h3>
      <p>{{ t('dispatchTwinOffBody') }}</p>
      <button type="button" class="btn-secondary" @click="refresh()">{{ t('dispatchRetry') }}</button>
    </div>

    <template v-else>
      <p v-if="noVehicles" class="notice" role="status">{{ t('dispatchNoVehicles') }}</p>

      <section class="card" :aria-label="t('dispatchMarey')">
        <div class="card-head">
          <h3 class="card-title">{{ t('dispatchMarey') }}</h3>
          <div class="window-ctl">
            <span class="field-label" id="win-label">{{ t('dispatchWindow') }}</span>
            <div class="segmented" role="group" aria-labelledby="win-label">
              <button
                v-for="w in WINDOW_OPTIONS_MIN"
                :key="w"
                type="button"
                class="seg-btn seg-btn-sm"
                :class="{ active: windowMin === w }"
                :aria-pressed="windowMin === w"
                :data-window="w"
                @click="windowMin = w"
              >
                {{ w }} min
              </button>
            </div>
          </div>
        </div>
        <MareyChart :data="trajectories" :samples="headways?.samples ?? []" :events="events" :window-min="windowMin" :clock-offset-min="clockOffsetMin" />
      </section>

      <div class="grid">
        <section class="card">
          <h3 class="card-title">{{ t('dispatchHeadways') }}</h3>
          <p v-if="headwaysMissing" class="muted">{{ t('dispatchHeadwaysMissing') }}</p>
          <HeadwayTable v-else :samples="headways?.samples ?? []" :stats="headways?.stats ?? null" />
        </section>
        <section class="card">
          <h3 class="card-title">{{ t('dispatchEvents') }}</h3>
          <p v-if="eventsMissing" class="muted">{{ t('dispatchEventsMissing') }}</p>
          <BunchingEventsList v-else :events="events" :now-unix="lastUpdated ?? undefined" />
        </section>
      </div>

      <section v-if="control" class="card control-card">
        <h3 class="card-title">{{ t('ctrlTitle') }}</h3>
        <ControlAdviceList :enabled="control.enabled" :policy="control.policy" :advice="advice" />
      </section>
    </template>

    <section v-if="routeId !== null && !routesError" class="card control-card">
      <h3 class="card-title">{{ t('whatIfTitle') }}</h3>
      <WhatIfPanel :route-id="routeId" :direction-id="directionId" />
    </section>
  </div>
</template>

<script setup lang="ts">
import { computed, onMounted, ref, shallowRef, watch } from 'vue'
import { useRoute } from 'vue-router'
import { ArrowRight, RefreshCw, ServerOff } from 'lucide-vue-next'
import MareyChart from '@/components/dispatch/MareyChart.vue'
import HeadwayTable from '@/components/dispatch/HeadwayTable.vue'
import BunchingEventsList from '@/components/dispatch/BunchingEventsList.vue'
import ControlAdviceList from '@/components/dispatch/ControlAdviceList.vue'
import WhatIfPanel from '@/components/dispatch/WhatIfPanel.vue'
import { useLanguage } from '@/composables/useLanguage'
import { usePolling } from '@/composables/usePolling'
import { useRouteTwin } from '@/composables/useRouteTwin'
import { dispatchService } from '@/services/dispatchService'
import { formatUnixTime } from '@/utils/dispatchFormat'
import { addAdvice, addEpisode, addVehicles, mergeAdvice, mergeEpisodes, mergeTrajectories, type LiveMap } from '@/utils/dispatchLive'
import { DEFAULT_WINDOW_MIN, WINDOW_OPTIONS_MIN } from '@/utils/marey'
import type { BunchingEvent, ControlStatus, HoldAdvice, Resource, RouteHeadways, RouteOption, RouteTrajectories, TwinVehicle } from '@/types/dispatch'

/** REST la 5 s; cât timp hub-ul trimite mesaje, REST doar reconfirmă starea completă. */
const POLL_MS = 5_000
const POLL_LIVE_MS = 15_000

const { t } = useLanguage()
const route = useRoute()

const routes = ref<RouteOption[]>([])
const routesError = ref(false)
const routesLoaded = ref(false)
const routeId = ref<number | null>(null)
const directionId = ref(0)
const windowMin = ref<number>(DEFAULT_WINDOW_MIN)

const trajRes = ref<Resource<RouteTrajectories> | null>(null)
const headwaysRes = ref<Resource<RouteHeadways> | null>(null)
const eventsRes = ref<Resource<BunchingEvent[]> | null>(null)
const controlRes = ref<Resource<ControlStatus> | null>(null)
const loading = ref(false)
const lastUpdated = ref<number | null>(null)

/** numărul ultimei cereri REST pornite, respectiv al celei care a dat starea afișată */
let fetchSeq = 0
const baseSeq = ref(0)
/** mesajele SignalR ale rutei selectate, suprapuse peste starea din REST */
const liveVehicles = shallowRef<LiveMap<TwinVehicle>>(new Map())
const liveEpisodes = shallowRef<LiveMap<BunchingEvent>>(new Map())
const liveAdvice = shallowRef<LiveMap<HoldAdvice>>(new Map())
/** hub-ul se încearcă abia după ce REST a arătat că twin-ul rulează (în producție nu rulează) */
const twinSeen = ref(false)

const clockOffsetMin = computed(() => {
  const n = Number(route.query.clockOffsetMin)
  return Number.isFinite(n) ? n : 0
})

const selectedRoute = computed(() => routes.value.find((r) => r.id === routeId.value) ?? null)
const trajectories = computed(() =>
  trajRes.value?.state === 'ok' ? mergeTrajectories(trajRes.value.data, liveVehicles.value, baseSeq.value) : null,
)
const headways = computed(() => (headwaysRes.value?.state === 'ok' ? headwaysRes.value.data : null))
const events = computed(() => {
  if (eventsRes.value?.state !== 'ok') return []
  // doar episoadele direcției selectate, cele mai noi primele
  return mergeEpisodes(eventsRes.value.data, liveEpisodes.value, baseSeq.value).filter((e) => e.directionId === directionId.value)
})
/** null cât timp endpoint-ul nu a răspuns (sau lipsește): cardul de control nu se afișează */
const control = computed(() => (controlRes.value?.state === 'ok' ? controlRes.value.data : null))
const advice = computed(() => {
  if (control.value === null) return []
  return mergeAdvice(control.value.advice, liveAdvice.value, baseSeq.value).filter((a) => a.directionId === directionId.value)
})
const headwaysMissing = computed(() => headwaysRes.value?.state !== 'ok')
const eventsMissing = computed(() => eventsRes.value?.state !== 'ok')

const initialLoading = computed(() => !routesError.value && (!routesLoaded.value || (trajRes.value === null && routeId.value !== null)))

/** Twin oprit: 404 / eroare, sau răspuns gol (fără stații, curse sau vehicule). */
const twinOffline = computed(() => {
  const r = trajRes.value
  if (r === null) return routesLoaded.value && routeId.value === null
  if (r.state !== 'ok') return true
  const d = r.data
  return d.stops.length === 0 && d.scheduled.length === 0 && d.vehicles.length === 0
})
const twinReady = computed(() => trajectories.value !== null && !twinOffline.value && trajectories.value.vehicles.length > 0)
const noVehicles = computed(() => trajectories.value !== null && trajectories.value.vehicles.length === 0)

const terminals = computed(() => {
  const stops = trajectories.value?.stops ?? []
  const first = stops[0]
  const last = stops[stops.length - 1]
  return first && last && stops.length >= 2 ? { first: first.name, last: last.name } : null
})

/** Numerotare naturală: 2, 10, 12, 12B … */
const sortRoutes = (list: RouteOption[]) =>
  [...list].sort((a, b) => String(a.routeNumber).localeCompare(String(b.routeNumber), 'ro', { numeric: true }))

const nowSec = () => Math.floor(Date.now() / 1000)

const load = async () => {
  const id = routeId.value
  if (id === null) return
  const dir = directionId.value
  const seq = ++fetchSeq
  loading.value = true
  try {
    const [traj, hw, ev, ctrl] = await Promise.all([
      dispatchService.getTrajectories(id, dir),
      dispatchService.getHeadways(id, dir),
      dispatchService.getBunchingEvents(id),
      dispatchService.getControlAdvice(id),
    ])
    // răspuns depășit (s-a schimbat ruta/direcția între timp)
    if (seq !== fetchSeq || id !== routeId.value || dir !== directionId.value) return
    baseSeq.value = seq
    trajRes.value = traj
    headwaysRes.value = hw
    eventsRes.value = ev
    controlRes.value = ctrl
    lastUpdated.value = nowSec()
    if (!twinOffline.value) twinSeen.value = true
  } finally {
    if (seq === fetchSeq) loading.value = false
  }
}

const { status: twinStatus } = useRouteTwin({
  routeId,
  enabled: twinSeen,
  onVehicles: (vehicles) => {
    liveVehicles.value = addVehicles(liveVehicles.value, vehicles, fetchSeq)
    lastUpdated.value = nowSec()
  },
  onEpisode: (episode) => {
    liveEpisodes.value = addEpisode(liveEpisodes.value, episode, fetchSeq)
    lastUpdated.value = nowSec()
  },
  onAdvice: (a) => {
    liveAdvice.value = addAdvice(liveAdvice.value, a, fetchSeq)
    lastUpdated.value = nowSec()
  },
  // ce s-a schimbat înainte de abonare (sau cât a lipsit conexiunea) nu se retrimite
  onWatching: () => void refresh(),
})

const { refresh } = usePolling(load, () => (twinStatus.value === 'live' ? POLL_LIVE_MS : POLL_MS))

watch(
  routeId,
  () => {
    liveVehicles.value = new Map()
    liveEpisodes.value = new Map()
    liveAdvice.value = new Map()
  },
  { flush: 'sync' },
)

watch([routeId, directionId], () => {
  trajRes.value = null
  headwaysRes.value = null
  eventsRes.value = null
  controlRes.value = null
  void refresh()
})

onMounted(async () => {
  try {
    routes.value = sortRoutes(await dispatchService.getRoutes())
  } catch {
    routesError.value = true
    return
  } finally {
    routesLoaded.value = true
  }
  const fromQuery = Number(route.query.routeId)
  const initial = routes.value.find((r) => r.id === fromQuery) ?? routes.value[0]
  routeId.value = initial?.id ?? null
})
</script>

<style scoped>
.dispatcher {
  background: var(--bg-primary);
  border-radius: var(--radius-lg);
  padding: 24px;
  box-shadow: var(--shadow-sm);
  color: var(--text-primary);
}
.page-header {
  display: flex;
  justify-content: space-between;
  align-items: flex-start;
  flex-wrap: wrap;
  gap: 12px;
  margin-bottom: 20px;
}
.page-header h2 {
  margin: 0;
  font-family: var(--font-display);
  font-size: var(--text-2xl);
  font-weight: var(--fw-heavy);
}
.subtitle {
  margin: 4px 0 0;
  font-size: var(--text-sm);
  color: var(--text-secondary);
}
.header-status {
  display: flex;
  align-items: center;
  gap: 10px;
}
.conn-status {
  display: inline-flex;
}
/* fără ambră: culoarea live e rezervată conexiunii în timp real */
.poll-badge {
  padding: 3px 9px;
  border-radius: var(--radius-full);
  background: var(--bg-tertiary);
  color: var(--text-secondary);
  font-size: var(--text-xs);
  font-weight: var(--fw-semibold);
  font-variant-numeric: tabular-nums;
}
.updated {
  font-size: var(--text-xs);
  color: var(--text-secondary);
  font-variant-numeric: tabular-nums;
}
.icon-btn {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  min-width: 44px;
  min-height: 44px;
  border: 1px solid var(--border-color);
  border-radius: var(--radius-md);
  background: var(--bg-elevated);
  color: var(--text-secondary);
  cursor: pointer;
}
.icon-btn:hover:not(:disabled) {
  border-color: var(--accent-primary);
  background: var(--accent-primary-soft);
  color: var(--accent-primary);
}
.icon-btn:focus-visible,
.seg-btn:focus-visible,
.select:focus-visible,
.btn-secondary:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}
.spin {
  animation: spin 1s linear infinite;
}
@keyframes spin {
  to {
    transform: rotate(360deg);
  }
}
@media (prefers-reduced-motion: reduce) {
  .spin {
    animation: none;
  }
}

.controls {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  gap: 16px;
  margin-bottom: 20px;
}
.field {
  display: flex;
  flex-direction: column;
  gap: 6px;
  min-width: 0;
  max-width: 100%;
}
.field-label {
  font-size: var(--text-xs);
  font-weight: var(--fw-semibold);
  color: var(--text-secondary);
}
.select-wrap {
  display: flex;
  align-items: center;
  gap: 8px;
  min-width: 0;
}
.select {
  min-height: 44px;
  flex: 1 1 240px;
  min-width: 0;
  padding: 0 12px;
  border: 1px solid var(--border-color);
  border-radius: var(--radius-md);
  background: var(--bg-elevated);
  color: var(--text-primary);
  font: inherit;
}
.segmented {
  display: inline-flex;
  padding: 3px;
  background: var(--bg-tertiary);
  border-radius: var(--radius-md);
}
.seg-btn {
  min-height: 44px;
  padding: 0 18px;
  border: none;
  border-radius: 8px;
  background: transparent;
  color: var(--text-secondary);
  font: inherit;
  font-weight: var(--fw-semibold);
  cursor: pointer;
}
.seg-btn.active {
  background: var(--bg-primary);
  color: var(--text-primary);
  box-shadow: var(--shadow-xs);
}
.terminals {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  margin: 0 0 12px;
  font-size: var(--text-sm);
  color: var(--text-secondary);
}

.notice {
  margin: 0 0 16px;
  padding: 12px 14px;
  border-radius: var(--radius-md);
  background: var(--bg-secondary);
  color: var(--text-secondary);
  font-size: var(--text-sm);
}
.notice-error {
  background: var(--color-danger-soft);
  color: var(--color-danger);
}
.empty-state {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 8px;
  padding: 40px 20px;
  text-align: center;
  border: 1px dashed var(--border-secondary);
  border-radius: var(--radius-lg);
  color: var(--text-secondary);
}
.empty-state h3 {
  margin: 0;
  color: var(--text-primary);
  font-family: var(--font-display);
}
.empty-state p {
  margin: 0;
  max-width: 460px;
  font-size: var(--text-sm);
}
.btn-secondary {
  min-height: 44px;
  margin-top: 8px;
  padding: 0 18px;
  border: 1px solid var(--border-color);
  border-radius: var(--radius-md);
  background: var(--bg-elevated);
  color: var(--text-primary);
  font: inherit;
  font-weight: var(--fw-semibold);
  cursor: pointer;
}
.card {
  padding: 16px;
  margin-bottom: 16px;
  border: 1px solid var(--border-color);
  border-radius: var(--radius-lg);
  background: var(--bg-elevated);
}
.card-head {
  display: flex;
  flex-wrap: wrap;
  align-items: flex-end;
  justify-content: space-between;
  gap: 8px 16px;
  margin-bottom: 12px;
}
.card-head .card-title {
  margin: 0;
}
.window-ctl {
  display: flex;
  flex-direction: column;
  gap: 4px;
}
.seg-btn-sm {
  padding: 0 12px;
}
.card-title {
  margin: 0 0 12px;
  font-family: var(--font-display);
  font-size: var(--text-md);
  font-weight: var(--fw-heavy);
}
.grid {
  display: grid;
  grid-template-columns: minmax(0, 3fr) minmax(0, 2fr);
  gap: 16px;
}
.grid .card {
  margin-bottom: 0;
}
.control-card {
  margin: 16px 0 0;
}
.muted {
  margin: 0;
  font-size: var(--text-sm);
  color: var(--text-secondary);
}
@media (max-width: 980px) {
  .grid {
    grid-template-columns: 1fr;
  }
  .dispatcher {
    padding: 16px;
  }
}
</style>
