<script setup lang="ts">
import { computed, onMounted, onUnmounted } from 'vue'
import { BusFront } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'
import { useLiveBusesStore } from '@/stores/liveBuses'
import { countForm } from '@/utils/tripPlan'

const { t } = useLanguage()
const store = useLiveBusesStore()

onMounted(() => store.subscribe())
onUnmounted(() => store.unsubscribe())

const count = computed(() => store.buses.length)
const label = computed(() => count.value
  ? t(`shellLive${countForm(count.value)}`, undefined, { n: count.value })
  : t('shellLiveNone'))
</script>

<template>
  <!-- Fără sursă încă nu știm nimic, deci nu afișăm un „0” inventat -->
  <span
    v-if="count || store.source"
    class="live-pill"
    :class="{ 'live-pill--on': count }"
    :title="label"
  >
    <span v-if="count" class="live-pill__dot" aria-hidden="true"></span>
    <BusFront :size="15" class="live-pill__icon" aria-hidden="true" />
    <Transition name="shell-count" mode="out-in">
      <span :key="count" class="live-pill__text">
        <span class="live-pill__full">{{ label }}</span>
        <span class="live-pill__short" aria-hidden="true">{{ count }}</span>
      </span>
    </Transition>
  </span>
</template>

<style scoped>
.live-pill {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  flex-shrink: 0;
  min-height: 28px;
  padding: 4px 10px;
  border-radius: var(--radius-full);
  background: var(--bg-tertiary);
  color: var(--text-secondary);
  font-size: 13px;
  font-weight: var(--fw-semibold);
  font-variant-numeric: tabular-nums;
  white-space: nowrap;
  transition: var(--transition-colors);
}

.live-pill--on {
  background: var(--live-soft);
  color: var(--live-ink);
}

.live-pill__dot {
  position: relative;
  width: 8px;
  height: 8px;
  border-radius: 50%;
  background: var(--live);
}

.live-pill__dot::after {
  content: '';
  position: absolute;
  inset: 0;
  border-radius: 50%;
  background: var(--live);
  animation: shell-ping 2.4s cubic-bezier(0, 0, 0.2, 1) infinite;
}

@keyframes shell-ping {
  0% { transform: scale(1); opacity: 0.7; }
  60%, 100% { transform: scale(2.6); opacity: 0; }
}

.live-pill__icon,
.live-pill__short {
  display: none;
}

.shell-count-enter-active,
.shell-count-leave-active { transition: opacity 0.14s ease, transform 0.14s ease; }
.shell-count-enter-from { opacity: 0; transform: translateY(6px); }
.shell-count-leave-to { opacity: 0; transform: translateY(-6px); }

/* Bară îngustă: rămân iconița și numărul; textul întreg e pentru cititoarele de ecran */
@media (max-width: 1179px) {
  .live-pill__icon,
  .live-pill__short { display: inline; }

  .live-pill__full {
    position: absolute;
    width: 1px;
    height: 1px;
    overflow: hidden;
    clip-path: inset(50%);
    white-space: nowrap;
  }
}

@media (prefers-reduced-motion: reduce) {
  .live-pill__dot::after { display: none; }
}
</style>
