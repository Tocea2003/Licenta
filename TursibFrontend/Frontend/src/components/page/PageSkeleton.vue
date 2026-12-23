<script setup lang="ts">
import { useLanguage } from '@/composables/useLanguage'
import { useSlowHint } from '@/composables/useSlowHint'

/** Înălțimile blocurilor de schelet, în pixeli. */
defineProps<{ rows: number[] }>()

const { t } = useLanguage()
const slow = useSlowHint(() => true)
</script>

<template>
  <div class="pg-skeleton" role="status" aria-busy="true">
    <span class="pg-sr-only">{{ t('loading') }}</span>
    <div v-for="(height, index) in rows" :key="index" class="skeleton" :style="{ height: `${height}px` }" aria-hidden="true"></div>
    <p v-if="slow" class="pg-slow">{{ t('pageSlowServer') }}</p>
  </div>
</template>

<style scoped>
.pg-skeleton {
  display: flex;
  flex-direction: column;
  gap: 10px;
}

.pg-skeleton .skeleton {
  border-radius: var(--radius-lg);
}

.pg-slow {
  margin: 0;
  text-align: center;
  font-size: 13px;
  color: var(--text-secondary);
}

.pg-sr-only {
  position: absolute;
  width: 1px;
  height: 1px;
  overflow: hidden;
  clip-path: inset(50%);
  white-space: nowrap;
}
</style>
