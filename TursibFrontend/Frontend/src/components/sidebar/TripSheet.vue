<script setup lang="ts">
// Călătoria pas cu pas: antet cu linia și sosirea, apoi șina cu stații.
import { computed, ref, watch } from 'vue'
import { Flag, Footprints, X } from 'lucide-vue-next'
import apiService from '@/services/apiService'
import { useLanguage } from '@/composables/useLanguage'
import { expectList, withTimeout } from '@/components/sidebar/requests'
import { countForm, formatClock, stopsRidden } from '@/utils/tripPlan'
import type { TripView, ViewLeg } from '@/components/sidebar/tripView'
import '@/assets/trip-panel.css'

const props = defineProps<{
  label: string
  view: TripView
}>()

defineEmits<{ close: [] }>()

const { t } = useLanguage()

const busLegs = computed(() => props.view.legs.filter(leg => leg.type === 'bus'))

const headline = computed(() => {
  const changes = busLegs.value.length - 1
  if (changes < 0) return t('walkOnFoot')
  if (changes === 0) return t('tripDirect')
  return changes === 1 ? t('tripChangesOne') : t('tripChangesMany', 'tripChangesMany', { n: changes })
})

const duration = computed(() => {
  const minutes = props.view.minutes
  if (minutes === null) return ''
  return minutes < 60 ? `${Math.round(minutes)} min` : `${Math.floor(minutes / 60)} h ${Math.round(minutes % 60)} min`
})

const formatDistance = (meters: number) =>
  meters < 1000 ? `${Math.round(meters)} m` : `${(meters / 1000).toFixed(1)} km`

const clock = (value?: number) => value === undefined ? '' : formatClock(value)

interface Row {
  kind: 'walk' | 'board' | 'ride' | 'alight' | 'change' | 'arrive'
  leg?: ViewLeg
  legIndex: number
  time?: string
}

const rows = computed<Row[]>(() => {
  const list: Row[] = []
  let buses = 0
  props.view.legs.forEach((leg, legIndex) => {
    if (leg.type === 'walk') {
      list.push({ kind: 'walk', leg, legIndex, time: clock(leg.start) })
      return
    }
    if (buses++ > 0) list.push({ kind: 'change', legIndex })
    list.push(
      { kind: 'board', leg, legIndex, time: clock(leg.start) },
      { kind: 'ride', leg, legIndex },
      { kind: 'alight', leg, legIndex, time: clock(leg.end) }
    )
  })
  list.push({ kind: 'arrive', legIndex: -1, time: props.view.arrival })
  return list
})

const stopsText = (leg: ViewLeg) => {
  if (!leg.stationCount) return ''
  const count = stopsRidden(leg.stationCount)
  return t(`tripStops${countForm(count)}`, 'tripStops', { n: count })
}

// Stațiile intermediare, cerute doar când utilizatorul le deschide
const openStops = ref<Record<number, string[] | 'loading' | 'unavailable'>>({})
watch(() => props.view, () => { openStops.value = {} })

const canList = (leg: ViewLeg) =>
  (leg.stationNames?.length ?? 0) > 2 || Boolean(leg.routeId && (leg.stationCount ?? 0) > 2)

const toggleStops = async (leg: ViewLeg, index: number) => {
  if (openStops.value[index] !== undefined) {
    delete openStops.value[index]
    return
  }
  if ((leg.stationNames?.length ?? 0) > 2) {
    openStops.value[index] = leg.stationNames!.slice(1, -1)
    return
  }
  openStops.value[index] = 'loading'
  const view = props.view
  let result: string[] | 'unavailable' = 'unavailable'
  try {
    const names = expectList(await withTimeout(apiService.getRouteStations(leg.routeId!))).map(s => s.name)
    const from = names.indexOf(leg.fromName)
    const to = names.indexOf(leg.toName, from + 1)
    // Lista liniei e a unei curse reprezentative: o folosim doar dacă se potrivește cu a noastră
    if (from >= 0 && to >= 0 && to - from + 1 === leg.stationCount) result = names.slice(from + 1, to)
  } catch {
    // rămâne „indisponibilă”
  }
  if (view === props.view && openStops.value[index] === 'loading') openStops.value[index] = result
}
</script>

<template>
  <section class="trip-panel" :aria-label="label">
    <header class="trip-panel__header trip-head">
      <span v-if="busLegs.length" class="trip-head__lines">
        <span v-for="(leg, index) in busLegs" :key="index" class="line-pill line-pill--lg" :style="{ background: leg.color }">
          {{ leg.routeNumber }}
        </span>
      </span>
      <div class="trip-head__text">
        <span class="trip-head__to">{{ t('tripTowards') }} {{ view.destination }}</span>
        <h3 class="trip-panel__title">{{ headline }}</h3>
      </div>
      <div v-if="duration || view.arrival" class="trip-head__when">
        <span class="trip-head__duration">{{ duration }}</span>
        <span v-if="view.arrival" class="trip-head__arrival">{{ t('tripArrivalAt', 'tripArrivalAt', { time: view.arrival }) }}</span>
      </div>
      <button type="button" class="trip-panel__close" :aria-label="t('close')" @click="$emit('close')">
        <X :size="20" aria-hidden="true" />
      </button>
    </header>

    <div class="trip-panel__body">
      <p v-if="view.estimated" class="trip-note">{{ t('tripEstimatedNote') }}</p>

      <ol class="stop-list">
        <li
          v-for="(row, index) in rows"
          :key="index"
          class="stop-row"
          :class="`stop-row--${row.kind}`"
          :style="{ '--line': row.leg?.color }"
        >
          <span class="stop-rail" aria-hidden="true">
            <Footprints v-if="row.kind === 'walk'" :size="14" />
            <Flag v-else-if="row.kind === 'arrive'" :size="14" />
            <span v-else class="stop-dot"></span>
          </span>

          <div class="stop-content">
            <template v-if="row.kind === 'walk' && row.leg">
              <span>
                {{ row.leg.minutes ? t('tripWalkTo', 'tripWalkTo', { n: Math.round(row.leg.minutes) }) : t('tripWalkToPlace') }}
                <strong>{{ row.leg.toName }}</strong>
              </span>
              <span v-if="row.leg.distanceM" class="stop-sub">{{ formatDistance(row.leg.distanceM) }}</span>
            </template>

            <template v-else-if="row.kind === 'board' && row.leg">
              <strong>{{ row.leg.fromName }}</strong>
              <span class="stop-sub">{{ t('tripBoardLine', 'tripBoardLine', { line: row.leg.routeNumber ?? '' }) }}</span>
            </template>

            <template v-else-if="row.kind === 'ride' && row.leg">
              <span class="stop-sub">
                {{ [stopsText(row.leg), row.leg.minutes ? `${Math.round(row.leg.minutes)} min` : ''].filter(Boolean).join(' · ') }}
              </span>
              <button
                v-if="canList(row.leg)"
                type="button"
                class="trip-panel__toggle"
                :aria-expanded="openStops[row.legIndex] !== undefined"
                @click="toggleStops(row.leg, row.legIndex)"
              >
                {{ openStops[row.legIndex] !== undefined ? t('hideStations') : t('tripShowStops') }}
              </button>
              <span v-if="openStops[row.legIndex] === 'loading'" class="stop-sub" role="status">{{ t('planLoadingStops') }}</span>
              <span v-else-if="openStops[row.legIndex] === 'unavailable'" class="stop-sub" role="status">{{ t('tripStopsUnavailable') }}</span>
              <ol v-else-if="openStops[row.legIndex]" class="trip-panel__stations">
                <li v-for="(name, i) in openStops[row.legIndex]" :key="i">{{ name }}</li>
              </ol>
            </template>

            <template v-else-if="row.kind === 'alight' && row.leg">
              <strong>{{ row.leg.toName }}</strong>
              <span class="stop-sub">{{ t('tripGetOff') }}</span>
            </template>

            <span v-else-if="row.kind === 'change'" class="trip-change">{{ t('changeBus') }}</span>

            <template v-else>
              <strong>{{ view.destination }}</strong>
              <span v-if="view.departure" class="stop-sub">{{ view.departure }} → {{ view.arrival }}</span>
            </template>
          </div>

          <span class="stop-time">{{ row.time }}</span>
        </li>
      </ol>
    </div>
  </section>
</template>
