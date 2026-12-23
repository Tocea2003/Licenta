<script setup lang="ts">
import type { Component } from 'vue'
import { RotateCw } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'

withDefaults(defineProps<{
  icon: Component
  title: string
  message?: string
  variant?: 'empty' | 'error'
  /** Afișează butonul „Reîncearcă”. */
  retry?: boolean
}>(), {
  message: undefined,
  variant: 'empty',
  retry: false
})

defineEmits<{ (e: 'retry'): void }>()

const { t } = useLanguage()
</script>

<template>
  <div class="pg-state" :class="`pg-state--${variant}`" :role="variant === 'error' ? 'alert' : undefined">
    <span class="pg-state-icon" aria-hidden="true">
      <component :is="icon" :size="28" />
    </span>
    <h2 class="pg-state-title">{{ title }}</h2>
    <p v-if="message" class="pg-state-message">{{ message }}</p>
    <div v-if="retry || $slots.default" class="pg-state-actions">
      <button v-if="retry" type="button" class="btn btn-primary" data-test="retry" @click="$emit('retry')">
        <RotateCw :size="16" aria-hidden="true" />{{ t('retry') }}
      </button>
      <slot />
    </div>
  </div>
</template>

<style scoped>
.pg-state {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 8px;
  padding: 32px 20px;
  border: 1px dashed var(--border-secondary);
  border-radius: var(--radius-lg);
  text-align: center;
}

.pg-state--error {
  border-style: solid;
  border-color: var(--border-primary);
  background: var(--bg-primary);
}

.pg-state-icon {
  width: 56px;
  height: 56px;
  margin-bottom: 4px;
  display: flex;
  align-items: center;
  justify-content: center;
  border-radius: 50%;
  background: var(--bg-tertiary);
  color: var(--text-secondary);
}

.pg-state--error .pg-state-icon {
  background: var(--color-danger-soft);
  color: var(--color-danger);
}

.pg-state-title {
  margin: 0;
  font-size: 18px;
  font-weight: var(--fw-bold);
  color: var(--text-primary);
}

.pg-state-message {
  margin: 0;
  max-width: 340px;
  font-size: 14px;
  line-height: 1.5;
  color: var(--text-secondary);
}

.pg-state-actions {
  display: flex;
  flex-wrap: wrap;
  justify-content: center;
  gap: 8px;
  margin-top: 8px;
}
</style>
