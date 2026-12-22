<script setup lang="ts">
// Stare goală / de eroare a panoului. `compact` = bandă pe un rând, deasupra conținutului.
import type { Component } from 'vue'
import { RotateCw } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'

withDefaults(
  defineProps<{
    icon: Component
    title: string
    text?: string
    tone?: 'neutral' | 'error' | 'warning'
    retryable?: boolean
    compact?: boolean
  }>(),
  { text: undefined, tone: 'neutral', retryable: false, compact: false }
)

defineEmits<{ retry: [] }>()

const { t } = useLanguage()
</script>

<template>
  <div
    class="panel-state"
    :class="[`panel-state--${tone}`, { 'panel-state--compact': compact }]"
    :role="tone === 'neutral' ? undefined : 'alert'"
  >
    <span class="panel-state__icon" aria-hidden="true">
      <component :is="icon" :size="compact ? 20 : 26" />
    </span>
    <div class="panel-state__body">
      <h3 class="panel-state__title">{{ title }}</h3>
      <p v-if="text" class="panel-state__text">{{ text }}</p>
    </div>
    <button v-if="retryable" type="button" class="panel-state__retry" @click="$emit('retry')">
      <RotateCw :size="16" aria-hidden="true" />
      {{ t('retry') }}
    </button>
  </div>
</template>

<style scoped>
.panel-state {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 12px;
  padding: 28px 20px;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-lg);
  background: var(--bg-primary);
  text-align: center;
}

.panel-state__icon {
  width: 56px;
  height: 56px;
  flex-shrink: 0;
  border-radius: 50%;
  display: flex;
  align-items: center;
  justify-content: center;
  background: var(--accent-primary-soft);
  color: var(--accent-primary);
}

.panel-state--error .panel-state__icon {
  background: var(--color-danger-soft);
  color: var(--color-danger);
}

.panel-state--warning .panel-state__icon {
  background: var(--color-warning-soft);
  color: var(--color-warning);
}

.panel-state__body {
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
}

.panel-state__title {
  margin: 0;
  font-size: 17px;
  font-weight: var(--fw-bold);
  line-height: 1.3;
  color: var(--text-primary);
}

.panel-state__text {
  margin: 0;
  font-size: 14px;
  line-height: 1.5;
  color: var(--text-secondary);
}

.panel-state__retry {
  display: inline-flex;
  align-items: center;
  justify-content: center;
  gap: 8px;
  min-height: 44px;
  padding: 0 18px;
  border: 1px solid var(--border-secondary);
  border-radius: var(--radius-md);
  background: var(--bg-primary);
  color: var(--text-primary);
  font: inherit;
  font-size: 14px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.panel-state__retry:hover {
  background: var(--bg-tertiary);
}

.panel-state__retry:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.panel-state--compact {
  flex-direction: row;
  flex-wrap: wrap;
  padding: 12px;
  gap: 10px;
  text-align: left;
}

.panel-state--compact .panel-state__icon {
  width: 36px;
  height: 36px;
}

.panel-state--compact .panel-state__body {
  flex: 1 1 160px;
  gap: 2px;
}

.panel-state--compact .panel-state__title {
  font-size: 14px;
}

.panel-state--compact .panel-state__text {
  font-size: 13px;
}

.panel-state--compact .panel-state__retry {
  margin-left: auto;
}
</style>
