<script setup lang="ts">
import type { Component } from 'vue'
import { RouterLink } from 'vue-router'
import { ArrowLeft } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'

defineProps<{
  title: string
  subtitle?: string
  icon?: Component
  /** Dacă e setat, în locul iconiței apare un buton de întoarcere. */
  backTo?: string
}>()

const { t } = useLanguage()
</script>

<template>
  <header class="pg-header">
    <RouterLink v-if="backTo" :to="backTo" class="pg-back" :aria-label="t('back')">
      <ArrowLeft :size="20" aria-hidden="true" />
    </RouterLink>
    <span v-else-if="icon" class="pg-header-icon" aria-hidden="true">
      <component :is="icon" :size="22" />
    </span>
    <div class="pg-header-text">
      <h1 class="pg-title">{{ title }}</h1>
      <p v-if="subtitle" class="pg-subtitle">{{ subtitle }}</p>
    </div>
  </header>
</template>

<style scoped>
.pg-header {
  display: flex;
  align-items: center;
  gap: 14px;
}

.pg-header-icon,
.pg-back {
  width: 46px;
  height: 46px;
  flex-shrink: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  border-radius: var(--radius-lg);
}

.pg-header-icon {
  background: var(--bg-inverse);
  color: var(--text-inverse);
}

.pg-back {
  border: 1px solid var(--border-primary);
  background: var(--bg-primary);
  color: var(--text-primary);
}

.pg-back:hover {
  background: var(--bg-tertiary);
  color: var(--text-primary);
}

.pg-back:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.pg-header-text {
  min-width: 0;
}

.pg-title {
  margin: 0;
  font-family: var(--font-display);
  font-size: 28px;
  font-weight: var(--fw-heavy);
  letter-spacing: -0.02em;
  line-height: 1.15;
  color: var(--text-primary);
}

.pg-subtitle {
  margin: 2px 0 0;
  font-size: 14px;
  line-height: 1.4;
  color: var(--text-secondary);
}
</style>
