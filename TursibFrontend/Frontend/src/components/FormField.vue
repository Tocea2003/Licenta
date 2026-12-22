<script setup lang="ts">
defineProps<{
  label?: string
  hint?: string
  error?: string
  required?: boolean
  /** id-ul controlului din slot; leagă eticheta și mesajul de eroare de el. */
  for?: string
}>()
</script>

<template>
  <div class="form-field">
    <label v-if="label" :for="$props.for">
      {{ label }}
      <span v-if="required" aria-hidden="true" style="color: var(--color-danger)">*</span>
    </label>
    <slot :hasError="!!error" />
    <div v-if="hint && !error" class="form-hint">{{ hint }}</div>
    <div v-if="error" :id="$props.for ? `${$props.for}-error` : undefined" class="form-error" role="alert">{{ error }}</div>
  </div>
</template>
