<template>
  <section class="advice" :aria-label="t('ctrlTitle')">
    <p v-if="!enabled" class="advice-empty advice-off">{{ t('ctrlOff') }}</p>
    <p v-else-if="policy" class="advice-policy">{{ t('ctrlPolicy') }}: <code>{{ policy }}</code></p>
    <p v-if="enabled && advice.length === 0" class="advice-empty">{{ t('ctrlNoAdvice') }}</p>
    <ul v-if="advice.length > 0" class="advice-list">
      <li v-for="a in advice" :key="a.id" class="advice-item" :class="a.state">
        <div class="advice-head">
          <span class="advice-vehicle">{{ a.vehicleId }}</span>
          <span class="state-pill">
            <component :is="ICONS[a.state]" :size="14" aria-hidden="true" />
            {{ t(STATE_KEYS[a.state]) }}
          </span>
        </div>
        <p class="advice-action">{{ t('ctrlHold', undefined, { n: a.holdSec, stop: a.stopName || a.stopId }) }}</p>
        <dl class="advice-meta">
          <div><dt>{{ t('ctrlIssued') }}</dt><dd>{{ formatUnixTime(a.issuedAt) }}</dd></div>
          <div><dt>{{ t('ctrlHeadway') }}</dt><dd>{{ formatMinutes(a.forwardHeadwaySec) }}</dd></div>
          <div><dt>{{ t('ctrlTarget') }}</dt><dd>{{ formatMinutes(a.scheduledHeadwaySec) }}</dd></div>
          <div v-if="a.reason"><dt>{{ t('ctrlReason') }}</dt><dd>{{ reasonText(a.reason) }}</dd></div>
        </dl>
      </li>
    </ul>
  </section>
</template>

<script setup lang="ts">
import { CircleCheck, CircleSlash, Send } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'
import { formatMinutes, formatUnixTime } from '@/utils/dispatchFormat'
import type { AdviceState, HoldAdvice } from '@/types/dispatch'

defineProps<{ enabled: boolean; policy: string | null; advice: HoldAdvice[] }>()

const { t } = useLanguage()

const ICONS = { sent: Send, applied: CircleCheck, expired: CircleSlash }
const STATE_KEYS: Record<AdviceState, string> = { sent: 'ctrlSent', applied: 'ctrlApplied', expired: 'ctrlExpired' }
const REASON_KEYS: Record<string, string> = {
  expired: 'ctrlReasonExpired',
  stop_passed: 'ctrlReasonStopPassed',
  trip_mismatch: 'ctrlReasonTripMismatch',
  unknown_vehicle: 'ctrlReasonUnknownVehicle',
  invalid_hold: 'ctrlReasonInvalidHold',
  superseded: 'ctrlReasonSuperseded',
  timeout: 'ctrlReasonTimeout',
  publish_failed: 'ctrlReasonPublishFailed',
}

/** Un motiv pe care consola nu-l cunoaște se arată ca atare. */
const reasonText = (reason: string) => {
  const key = REASON_KEYS[reason]
  return key ? t(key) : reason
}
</script>

<style scoped>
.advice-empty,
.advice-policy {
  margin: 0 0 8px;
  color: var(--text-secondary);
  font-size: var(--text-sm);
}
.advice-policy code {
  overflow-wrap: anywhere;
}
.advice-list {
  list-style: none;
  margin: 0;
  padding: 0;
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(min(18rem, 100%), 1fr));
  gap: 8px;
  max-height: 420px;
  overflow-y: auto;
}
.advice-item {
  min-width: 0;
  padding: 10px 12px;
  border: 1px solid var(--border-color);
  border-radius: var(--radius-md);
  background: var(--bg-elevated);
}
.advice-item.sent {
  border-color: var(--accent-primary);
  background: var(--accent-primary-soft);
}
.advice-head {
  display: flex;
  flex-wrap: wrap;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}
.advice-vehicle {
  font-family: var(--font-display);
  font-weight: var(--fw-semibold);
  font-size: var(--text-sm);
  overflow-wrap: anywhere;
}
.state-pill {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  min-height: 22px;
  padding: 0 9px;
  border-radius: var(--radius-full);
  background: var(--bg-tertiary);
  color: var(--text-secondary);
  font-size: var(--text-xs);
  font-weight: var(--fw-semibold);
}
.sent .state-pill {
  color: var(--accent-primary);
  background: var(--bg-elevated);
}
.applied .state-pill {
  color: var(--color-success);
  background: var(--color-success-soft);
}
.advice-action {
  margin: 6px 0 0;
  font-size: var(--text-sm);
  color: var(--text-primary);
  overflow-wrap: anywhere;
}
.advice-meta {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(7.5rem, 1fr));
  gap: 8px 12px;
  margin: 8px 0 0;
}
.advice-meta > div {
  min-width: 0;
}
.advice-meta dt {
  font-size: 11px;
  color: var(--text-secondary);
  overflow-wrap: anywhere;
}
.advice-meta dd {
  margin: 0;
  overflow-wrap: anywhere;
  font-size: var(--text-sm);
  font-variant-numeric: tabular-nums;
  color: var(--text-primary);
}
</style>
