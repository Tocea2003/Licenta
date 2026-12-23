<script setup lang="ts">
// Schelet de încărcare; după câteva secunde explică de ce durează (serverul pornește).
import { onMounted, onUnmounted, ref } from 'vue'
import { useLanguage } from '@/composables/useLanguage'

withDefaults(
  defineProps<{
    label: string
    variant?: 'results' | 'rows'
    count?: number
  }>(),
  { variant: 'rows', count: 5 }
)

const SLOW_AFTER_MS = 6000
const slow = ref(false)
let timer: number | null = null

const { t } = useLanguage()

onMounted(() => { timer = window.setTimeout(() => { slow.value = true }, SLOW_AFTER_MS) })
onUnmounted(() => { if (timer) window.clearTimeout(timer) })
</script>

<template>
  <div class="panel-skeleton" role="status" aria-live="polite">
    <p class="panel-skeleton__label">{{ label }}</p>
    <p v-if="slow" class="panel-skeleton__slow">{{ t('planSlowHint') }}</p>

    <template v-if="variant === 'results'">
      <div v-for="n in count" :key="n" class="ghost ghost--card" aria-hidden="true">
        <span class="skeleton bar bar--time"></span>
        <span class="ghost__legs">
          <span class="skeleton bar bar--pill"></span>
          <span class="skeleton bar bar--pill"></span>
        </span>
        <span class="skeleton bar bar--meta"></span>
      </div>
    </template>

    <div v-else class="ghost ghost--list" aria-hidden="true">
      <div v-for="n in count" :key="n" class="ghost__row">
        <span class="skeleton bar bar--badge"></span>
        <span class="skeleton bar bar--text" :style="{ maxWidth: `${85 - (n % 3) * 18}%` }"></span>
      </div>
    </div>
  </div>
</template>

<style scoped>
.panel-skeleton {
  display: flex;
  flex-direction: column;
  gap: 10px;
}

.panel-skeleton__label,
.panel-skeleton__slow {
  margin: 0;
  font-size: 13px;
  font-weight: var(--fw-semibold);
  color: var(--text-secondary);
}

.panel-skeleton__slow {
  padding: 8px 12px;
  border-radius: var(--radius-md);
  background: var(--color-warning-soft);
  color: var(--text-primary);
  font-weight: var(--fw-normal);
}

.ghost {
  border: 1px solid var(--border-subtle);
  border-radius: var(--radius-lg);
  background: var(--bg-primary);
}

.ghost--card {
  display: flex;
  flex-direction: column;
  gap: 12px;
  padding: 16px;
}

.ghost__legs {
  display: flex;
  gap: 8px;
}

.ghost__row {
  display: flex;
  align-items: center;
  gap: 12px;
  min-height: 56px;
  padding: 0 14px;
}

.ghost__row + .ghost__row {
  border-top: 1px solid var(--border-subtle);
}

.bar {
  display: block;
}

.bar--time { width: 70%; height: 24px; }
.bar--pill { width: 42px; height: 24px; }
.bar--meta { width: 50%; height: 12px; }
.bar--badge { width: 42px; height: 30px; flex-shrink: 0; }
.bar--text { flex: 1; height: 14px; }
</style>
