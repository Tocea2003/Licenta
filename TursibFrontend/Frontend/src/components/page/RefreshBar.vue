<script setup lang="ts">
// „Actualizat la HH:MM” cu buton de reîmprospătare.
import { computed } from 'vue'
import { RotateCw } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'
import { localeFor } from '@/utils/locale'
import '@/assets/motion.css'

const props = defineProps<{
  /** Momentul ultimului răspuns reușit (ms). */
  updatedAt: number
  refreshing: boolean
  failed?: boolean
}>()

defineEmits<{ refresh: [] }>()

const { t, currentLanguage } = useLanguage()

const time = computed(() =>
  new Date(props.updatedAt).toLocaleTimeString(localeFor(currentLanguage.value), { hour: '2-digit', minute: '2-digit' }))
</script>

<template>
  <div class="refresh-bar">
    <span class="refresh-bar__text" :class="{ 'is-failed': failed }" role="status">
      {{ failed ? t('uxRefreshFailed', 'uxRefreshFailed', { time }) : t('uxUpdatedAt', 'uxUpdatedAt', { time }) }}
    </span>
    <button type="button" class="refresh-bar__btn" :disabled="refreshing" @click="$emit('refresh')">
      <RotateCw :size="16" aria-hidden="true" :class="{ 'ux-spin': refreshing }" />
      {{ t('uxRefresh') }}
    </button>
  </div>
</template>

<style scoped>
.refresh-bar {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
  padding: 0 4px;
}

.refresh-bar__text {
  min-width: 0;
  font-size: 13px;
  color: var(--text-secondary);
  font-variant-numeric: tabular-nums;
}

.refresh-bar__text.is-failed {
  color: var(--color-danger);
  font-weight: var(--fw-semibold);
}

.refresh-bar__btn {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  min-height: 44px;
  flex-shrink: 0;
  padding: 0 10px;
  border: none;
  border-radius: var(--radius-md);
  background: none;
  color: var(--accent-primary);
  font: inherit;
  font-size: 13px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.refresh-bar__btn:hover:not(:disabled) {
  background: var(--accent-primary-soft);
}

.refresh-bar__btn:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}
</style>
