<template>
  <div class="pg-body">
    <PageHeader :title="t('tickets')" />

    <PageSkeleton v-if="loading" :rows="[220, 160]" />

    <template v-else>
      <PageState
        v-if="error"
        variant="error"
        :icon="errorIsConnection ? WifiOff : AlertTriangle"
        :title="t('pageTicketsErrorTitle')"
        :message="error"
        retry
        @retry="loadTickets"
      />

      <!-- Biletul activ: QR + timp rămas -->
      <ActiveTicketCard
        v-if="shownTicket"
        :key="shownTicket.id"
        :ticket="shownTicket"
        @full="open => fullTicket = open ? shownTicket : null"
      />

      <!-- Cumpără -->
      <section class="pg-section" :aria-label="t('buySection')">
        <h2 class="pg-section-label">{{ t('buySection') }}</h2>
        <TicketTypePicker v-model="selectedType" :label="t('chooseTicketType')" />
        <p class="pg-field-hint buy-desc">{{ t(selectedOption.descKey) }}</p>
        <RouterLink :to="{ path: '/tickets/checkout', query: { type: selectedType } }" class="btn btn-lg pg-btn-ink buy-button">
          {{ t('payAmount', '', { price: formatPrice(selectedOption.price) }) }}
        </RouterLink>
      </section>

      <PageState
        v-if="!error && tickets.length === 0"
        :icon="TicketIcon"
        :title="t('pageNoTickets')"
        :message="t('firstTicketHint')"
      />

      <!-- Istoric -->
      <section v-if="pastTickets.length > 0" class="pg-section" :aria-label="t('historySection')">
        <h2 class="pg-section-label">{{ t('historySection') }}</h2>
        <ul class="history">
          <li v-for="(ticket, index) in pastTickets" :key="ticket.id" class="ux-rise" :style="{ '--ux-i': index }">
            <details class="history-item">
              <summary>
                <span class="history-name">{{ t(ticketOption(ticket.ticketType).nameKey) }} · {{ formatDate(ticket.purchasedAt) }}</span>
                <span class="history-status" :class="`is-${effectiveTicketStatus(ticket)}`">{{ statusLabel(ticket) }}</span>
                <ChevronDown :size="16" class="history-chevron" aria-hidden="true" />
              </summary>
              <dl class="history-details">
                <div><dt>{{ t('price') }}</dt><dd>{{ formatPrice(ticket.priceRon) }}</dd></div>
                <div><dt>{{ t('purchased') }}</dt><dd>{{ formatDateTime(ticket.purchasedAt) }}</dd></div>
                <div><dt>{{ t('validUntil') }}</dt><dd>{{ formatDateTime(ticket.validUntil) }}</dd></div>
                <div v-if="ticket.payment"><dt>{{ t('card') }}</dt><dd>{{ cardLabel(ticket) }}</dd></div>
                <div><dt>{{ t('validationCode') }}</dt><dd><code>{{ shortCode(ticket.qrToken) }}</code></dd></div>
              </dl>
            </details>
          </li>
        </ul>
      </section>
    </template>
  </div>
</template>

<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, shallowRef } from 'vue'
import { RouterLink } from 'vue-router'
import { AlertTriangle, ChevronDown, Ticket as TicketIcon, WifiOff } from 'lucide-vue-next'
import PageHeader from '@/components/page/PageHeader.vue'
import PageSkeleton from '@/components/page/PageSkeleton.vue'
import PageState from '@/components/page/PageState.vue'
import ActiveTicketCard from '@/components/tickets/ActiveTicketCard.vue'
import TicketTypePicker from '@/components/tickets/TicketTypePicker.vue'
import { apiErrorMessageKey } from '@/utils/apiErrors'
import '@/assets/motion.css'
import { localeFor } from '@/utils/locale'
import ticketsService, { type Ticket, type TicketType } from '@/services/ticketsService'
import { useLanguage } from '@/composables/useLanguage'
import { ticketOption, formatPrice, effectiveTicketStatus } from '@/constants/ticketCatalog'

const { t, currentLanguage } = useLanguage()

const tickets = ref<Ticket[]>([])
const loading = ref(true)
const error = ref<string | null>(null)
const errorIsConnection = ref(false)
const now = ref(Date.now())
const selectedType = ref<TicketType>('single')
const selectedOption = computed(() => ticketOption(selectedType.value))

let clock: number | null = null

async function loadTickets() {
  loading.value = true
  error.value = null
  try {
    tickets.value = await ticketsService.getMyTickets()
  } catch (err: any) {
    const key = apiErrorMessageKey(err)
    errorIsConnection.value = key !== null
    error.value = key ? t(key) : err?.response?.data?.message || t('ticketsLoadError')
  } finally {
    loading.value = false
  }
}

// Biletul valabil care expiră ultimul (dacă sunt mai multe)
const activeTicket = computed(() =>
  tickets.value
    .filter(ticket => effectiveTicketStatus(ticket, new Date(now.value)) === 'active')
    .sort((a, b) => new Date(b.validUntil).getTime() - new Date(a.validUntil).getTime())[0] ?? null
)

// Un bilet arătat la control rămâne pe ecran ca „expirat”, nu dispare
const fullTicket = shallowRef<Ticket | null>(null)
const shownTicket = computed(() => fullTicket.value ?? activeTicket.value)

const pastTickets = computed(() => tickets.value.filter(ticket => ticket.id !== activeTicket.value?.id))

function formatDate(iso: string) {
  return new Date(iso).toLocaleDateString(localeFor(currentLanguage.value), { day: 'numeric', month: 'short' })
}

function formatDateTime(iso: string) {
  return new Date(iso).toLocaleString(localeFor(currentLanguage.value), { day: '2-digit', month: '2-digit', year: 'numeric', hour: '2-digit', minute: '2-digit' })
}

function shortCode(token: string) {
  return `${token.slice(0, 8)}…${token.slice(-4)}`
}

function statusLabel(ticket: Ticket) {
  const status = effectiveTicketStatus(ticket, new Date(now.value))
  return status === 'active' ? t('statusActive') : status === 'used' ? t('statusUsed') : t('statusExpired')
}

function cardLabel(ticket: Ticket) {
  const brand = ticket.payment?.cardBrand === 'visa' ? 'Visa' : ticket.payment?.cardBrand === 'mastercard' ? 'Mastercard' : 'Card'
  return `${brand} •••• ${ticket.payment?.cardLast4 ?? ''}`
}

onMounted(() => {
  loadTickets()
  clock = window.setInterval(() => { now.value = Date.now() }, 1000)
})

onUnmounted(() => {
  if (clock) clearInterval(clock)
})
</script>

<style scoped>
.buy-desc {
  margin: 0;
}

.buy-button {
  width: 100%;
}

/* Istoric */
.history {
  list-style: none;
  margin: 0;
  padding: 0;
  display: flex;
  flex-direction: column;
  gap: 6px;
}

.history-item {
  border: 1px solid var(--border-primary);
  border-radius: 12px;
  background: var(--bg-primary);
}

.history-item summary {
  display: flex;
  align-items: center;
  gap: 10px;
  min-height: 48px;
  padding: 0 14px;
  list-style: none;
  cursor: pointer;
  font-size: 14px;
}

.history-item summary::-webkit-details-marker {
  display: none;
}

.history-item summary:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
  border-radius: var(--radius-md);
}

.history-name {
  font-weight: var(--fw-semibold);
}

.history-status {
  margin-left: auto;
  font-size: 13px;
  color: var(--text-secondary);
  text-transform: lowercase;
}

.history-status.is-active {
  color: var(--color-success);
  font-weight: var(--fw-bold);
}

.history-chevron {
  color: var(--text-tertiary);
  transition: transform 0.15s ease;
}

.history-item[open] .history-chevron {
  transform: rotate(180deg);
}

.history-details {
  margin: 0;
  padding: 4px 14px 14px;
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 10px 16px;
}

.history-details dt {
  font-size: 12px;
  color: var(--text-secondary);
}

.history-details dd {
  margin: 2px 0 0;
  font-size: 14px;
  font-weight: var(--fw-semibold);
  word-break: break-all;
}
</style>
