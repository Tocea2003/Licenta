<script setup lang="ts">
import type { TicketType } from '@/services/ticketsService'
import { TICKET_CATALOG, formatPrice } from '@/constants/ticketCatalog'
import { useLanguage } from '@/composables/useLanguage'

defineProps<{ label: string }>()

const selected = defineModel<TicketType>({ required: true })
const { t } = useLanguage()
</script>

<template>
  <div class="buy-grid" role="radiogroup" :aria-label="label">
    <label v-for="option in TICKET_CATALOG" :key="option.id" class="buy-option" :class="{ selected: selected === option.id }">
      <input v-model="selected" type="radio" name="ticket-type" class="buy-radio" :value="option.id" />
      <span class="buy-name">{{ t(option.nameKey) }}</span>
      <span class="buy-price">{{ formatPrice(option.price) }}</span>
    </label>
  </div>
</template>

<style scoped>
.buy-grid {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 10px;
}

.buy-option {
  position: relative;
  display: flex;
  flex-direction: column;
  justify-content: space-between;
  gap: 6px;
  padding: 14px;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-lg);
  background: var(--bg-primary);
  color: var(--text-primary);
  cursor: pointer;
}

.buy-option:last-child:nth-child(odd) {
  grid-column: 1 / -1;
}

.buy-option:hover {
  border-color: var(--border-secondary);
}

.buy-option:active {
  scale: 0.97;
}

.buy-option.selected {
  border: 2px solid var(--text-primary);
  padding: 13px;
}

.buy-option:focus-within {
  box-shadow: var(--ring-focus);
}

/* Radioul rămâne focusabil (săgeți), dar invizibil: cardul arată selecția */
.buy-radio {
  position: absolute;
  opacity: 0;
  pointer-events: none;
}

.buy-name {
  font-size: 15px;
  font-weight: var(--fw-bold);
}

.buy-price {
  font-family: var(--font-display);
  font-size: 22px;
  font-weight: var(--fw-heavy);
  font-variant-numeric: tabular-nums;
}
</style>
