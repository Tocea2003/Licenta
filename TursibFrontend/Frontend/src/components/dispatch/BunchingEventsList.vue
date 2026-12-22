<template>
  <section class="ev" :aria-label="t('dispatchEvents')">
    <p v-if="events.length === 0" class="ev-empty">{{ t('dispatchNoEvents') }}</p>
    <ul v-else class="ev-list">
      <li v-for="e in events" :key="e.id" class="ev-item" :class="{ open: e.endedAt === null }">
        <div class="ev-head">
          <span v-if="e.endedAt === null" class="live-badge">{{ t('dispatchOpenEpisode') }}</span>
          <span v-else class="ev-closed">{{ t('dispatchClosedEpisode') }}</span>
          <span class="sev-pill" :class="`pill-${e.maxSeverity}`">
            {{ e.maxSeverity === 'bunched' ? t('dispatchBunched') : t('dispatchWarning') }}
          </span>
        </div>
        <div class="ev-pair">{{ e.leaderVehicleId }} → {{ e.followerVehicleId }}</div>
        <dl class="ev-meta">
          <div><dt>{{ t('dispatchStarted') }}</dt><dd>{{ formatUnixTime(e.startedAt) }}</dd></div>
          <div><dt>{{ t('dispatchDuration') }}</dt><dd>{{ formatMinutes(eventDurationSec(e.startedAt, e.endedAt, nowUnix)) }}</dd></div>
          <div><dt>{{ t('dispatchMinGap') }}</dt><dd>{{ Math.round(e.minDistanceM) }} m</dd></div>
          <div><dt>{{ t('dispatchMinRatio') }}</dt><dd>{{ e.minRatio.toFixed(2) }}</dd></div>
        </dl>
      </li>
    </ul>
  </section>
</template>

<script setup lang="ts">
import { useLanguage } from '@/composables/useLanguage'
import { eventDurationSec, formatMinutes, formatUnixTime } from '@/utils/dispatchFormat'
import type { BunchingEvent } from '@/types/dispatch'

withDefaults(defineProps<{ events: BunchingEvent[]; nowUnix?: number }>(), {
  nowUnix: () => Math.floor(Date.now() / 1000),
})

const { t } = useLanguage()
</script>

<style scoped>
.ev-empty {
  margin: 0;
  color: var(--text-secondary);
  font-size: var(--text-sm);
}
.ev-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 8px;
  max-height: 420px;
  overflow-y: auto;
}
.ev-item {
  min-width: 0;
  padding: 10px 12px;
  border: 1px solid var(--border-color);
  border-radius: var(--radius-md);
  background: var(--bg-elevated);
}
.ev-item.open {
  border-color: var(--live);
  background: var(--live-soft);
}
.ev-head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}
.ev-closed {
  font-size: var(--text-xs);
  color: var(--text-secondary);
}
.ev-pair {
  margin-top: 6px;
  font-family: var(--font-display);
  font-weight: var(--fw-semibold);
  font-size: var(--text-sm);
  color: var(--text-primary);
  overflow-wrap: anywhere;
}
.ev-meta {
  /* coloane care se refac singure: 4 pe card lat, 2 sau 1 pe card îngust; nicio lățime fixă */
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(7.5rem, 1fr));
  gap: 8px 12px;
  margin: 8px 0 0;
}
.ev-meta > div {
  min-width: 0;
}
.ev-meta dt {
  font-size: 11px;
  color: var(--text-secondary);
  overflow-wrap: anywhere;
}
.ev-meta dd {
  margin: 0;
  overflow-wrap: anywhere;
  font-size: var(--text-sm);
  font-variant-numeric: tabular-nums;
  color: var(--text-primary);
}
.sev-pill {
  display: inline-flex;
  align-items: center;
  min-height: 22px;
  padding: 0 9px;
  border-radius: var(--radius-full);
  font-size: var(--text-xs);
  font-weight: var(--fw-semibold);
}
.pill-warning {
  background: var(--live-soft);
  color: var(--live-ink);
  border: 1px solid var(--live);
}
.pill-bunched {
  background: var(--live);
  color: #16181d;
}
</style>
