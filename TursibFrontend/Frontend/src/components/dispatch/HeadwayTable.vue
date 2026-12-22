<template>
  <section class="hw" :aria-label="t('dispatchHeadways')">
    <template v-if="samples.length > 0">
      <dl v-if="timeBased" class="hw-stats" data-stats="time">
        <div class="stat">
          <dt>{{ t('dispatchMeanHeadway') }}</dt>
          <dd>{{ fmtMin(stats?.meanHeadwaySec) }}</dd>
        </div>
        <div class="stat">
          <dt>{{ t('dispatchCv') }}</dt>
          <dd>{{ stats?.cv == null ? '—' : stats.cv.toFixed(2) }}</dd>
        </div>
        <div class="stat">
          <dt>{{ t('dispatchMeanWait') }}</dt>
          <dd>{{ fmtMin(stats?.meanWaitSec) }}</dd>
        </div>
      </dl>
      <template v-else>
        <dl v-if="distance" class="hw-stats" data-stats="distance">
          <div class="stat">
            <dt>{{ t('dispatchMeanHeadway') }} · {{ t('dispatchByDistance') }}</dt>
            <dd>{{ Math.round(distance.meanM) }} m</dd>
          </div>
          <div v-if="distance.cv !== null" class="stat">
            <dt>{{ t('dispatchCv') }} · {{ t('dispatchByDistance') }}</dt>
            <dd>{{ distance.cv.toFixed(2) }}</dd>
          </div>
        </dl>
        <p class="hw-hint" data-testid="hw-hint">{{ t('dispatchHeadwayPending') }}</p>
      </template>
    </template>

    <p v-if="samples.length === 0" class="hw-empty">{{ t('dispatchNoHeadways') }}</p>
    <div v-else class="hw-scroll">
      <table class="hw-table">
        <thead>
          <tr>
            <th scope="col">{{ t('dispatchLeader') }}</th>
            <th scope="col">{{ t('dispatchFollower') }}</th>
            <th scope="col" class="num">{{ t('dispatchGapM') }}</th>
            <th scope="col" class="num">{{ t('dispatchGapTime') }}</th>
            <th scope="col" class="num">{{ t('dispatchScheduledGap') }}</th>
            <th scope="col" class="num">{{ t('dispatchRatio') }}</th>
            <th scope="col">{{ t('dispatchSeverity') }}</th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="s in samples" :key="`${s.leaderVehicleId}|${s.followerVehicleId}`" :class="`sev-${s.severity}`">
            <td class="id">{{ s.leaderVehicleId }}</td>
            <td class="id">{{ s.followerVehicleId }}</td>
            <td class="num">{{ Math.round(s.distanceHeadwayM) }}</td>
            <td class="num">{{ fmtMin(s.timeHeadwaySec) }}</td>
            <td class="num">{{ fmtMin(s.scheduledHeadwaySec) }}</td>
            <td class="num">{{ s.ratio == null ? '—' : s.ratio.toFixed(2) }}</td>
            <td><span class="sev-pill" :class="`pill-${s.severity}`">{{ severityLabel(s.severity) }}</span></td>
          </tr>
        </tbody>
      </table>
    </div>
  </section>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { useLanguage } from '@/composables/useLanguage'
import { distanceHeadwayStats, formatMinutes } from '@/utils/dispatchFormat'
import type { BunchingSeverity, HeadwaySample, HeadwayStats } from '@/types/dispatch'

const props = withDefaults(defineProps<{ samples: HeadwaySample[]; stats?: HeadwayStats | null }>(), { stats: null })

/** Există măcar o statistică în timp (altfel cădem pe distanță și explicăm de ce). */
const timeBased = computed(
  () => props.stats != null && (props.stats.meanHeadwaySec != null || props.stats.cv != null || props.stats.meanWaitSec != null),
)
const distance = computed(() => distanceHeadwayStats(props.samples))

const { t } = useLanguage()
const fmtMin = formatMinutes
const severityLabel = (s: BunchingSeverity) =>
  s === 'bunched' ? t('dispatchBunched') : s === 'warning' ? t('dispatchWarning') : t('dispatchOk')
</script>

<style scoped>
.hw-stats {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(9rem, 1fr));
  gap: 10px;
  margin: 0 0 14px;
}
.hw-hint {
  margin: 0 0 14px;
  font-size: var(--text-xs);
  color: var(--text-secondary);
}
.stat {
  padding: 10px 12px;
  background: var(--bg-secondary);
  border-radius: var(--radius-md);
}
.stat dt {
  font-size: var(--text-xs);
  color: var(--text-secondary);
}
.stat dd {
  margin: 2px 0 0;
  font-family: var(--font-display);
  font-weight: var(--fw-heavy);
  font-size: var(--text-xl);
  font-variant-numeric: tabular-nums;
  color: var(--text-primary);
}
.hw-empty {
  margin: 0;
  color: var(--text-secondary);
  font-size: var(--text-sm);
}
.hw-scroll {
  overflow-x: auto;
}
.hw-table {
  width: 100%;
  border-collapse: collapse;
  font-size: var(--text-sm);
}
.hw-table th {
  text-align: left;
  padding: 8px 10px;
  font-size: var(--text-xs);
  font-weight: var(--fw-semibold);
  color: var(--text-secondary);
  border-bottom: 1px solid var(--border-color);
  white-space: nowrap;
}
.hw-table td {
  padding: 10px;
  border-bottom: 1px solid var(--border-subtle);
  color: var(--text-primary);
}
.num {
  text-align: right;
  font-variant-numeric: tabular-nums;
}
.id {
  font-family: var(--font-display);
  font-size: var(--text-xs);
}
.sev-pill {
  display: inline-flex;
  align-items: center;
  min-height: 24px;
  padding: 0 10px;
  border-radius: var(--radius-full);
  font-size: var(--text-xs);
  font-weight: var(--fw-semibold);
}
.pill-none {
  background: var(--color-success-soft);
  color: var(--color-success);
}
.pill-warning {
  background: var(--live-soft);
  color: var(--live-ink);
}
.pill-bunched {
  background: var(--live);
  color: #16181d;
}
</style>
