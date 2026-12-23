<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import QRCode from 'qrcode'
import { Maximize2 } from 'lucide-vue-next'
import TicketFullScreen from '@/components/tickets/TicketFullScreen.vue'
import type { Ticket } from '@/services/ticketsService'
import { ticketOption } from '@/constants/ticketCatalog'
import { useLanguage } from '@/composables/useLanguage'
import { useNow } from '@/composables/useNow'
import { localeFor } from '@/utils/locale'

const props = defineProps<{ ticket: Ticket }>()

const { t, currentLanguage } = useLanguage()

const { now } = useNow(1000)
const qrDataUrl = ref<string | null>(null)
const showFull = ref(false)
// Pagina păstrează cardul cât e biletul pe tot ecranul, chiar dacă expiră între timp
const emit = defineEmits<{ full: [open: boolean] }>()
watch(showFull, open => emit('full', open))

const shortCode = computed(() => `${props.ticket.qrToken.slice(0, 8)}…${props.ticket.qrToken.slice(-4)}`)

const remainingMs = computed(() => Math.max(0, new Date(props.ticket.validUntil).getTime() - now.value))

const remainingPercent = computed(() => {
  const total = new Date(props.ticket.validUntil).getTime() - new Date(props.ticket.validFrom).getTime()
  return total > 0 ? Math.min(100, Math.round((remainingMs.value / total) * 100)) : 0
})

// mm:ss sub o oră, altfel „Xh MMmin” sau „Xz Yh” pentru abonamente
const countdown = computed(() => {
  const totalSeconds = Math.floor(remainingMs.value / 1000)
  const days = Math.floor(totalSeconds / 86400)
  const hours = Math.floor((totalSeconds % 86400) / 3600)
  const minutes = Math.floor((totalSeconds % 3600) / 60)
  const seconds = totalSeconds % 60
  const pad = (n: number) => String(n).padStart(2, '0')
  if (days > 0) return `${days}${t('pageDaysShort')} ${hours}h`
  if (hours > 0) return `${hours}h ${pad(minutes)}min`
  return `${pad(minutes)}:${pad(seconds)}`
})

// Doar ora dacă expiră azi, altfel și data
const until = computed(() => {
  const end = new Date(props.ticket.validUntil)
  const locale = localeFor(currentLanguage.value)
  const time = end.toLocaleTimeString(locale, { hour: '2-digit', minute: '2-digit' })
  if (end.toDateString() === new Date(now.value).toDateString()) return time
  return `${end.toLocaleDateString(locale, { day: 'numeric', month: 'short' })}, ${time}`
})

watch(() => props.ticket.qrToken, async token => {
  try {
    qrDataUrl.value = await QRCode.toDataURL(token, { margin: 1, width: 256, color: { dark: '#16181d', light: '#ffffff' } })
  } catch (error) {
    // Rămâne codul text de sub QR
    console.error('QR generation failed:', error)
    qrDataUrl.value = null
  }
}, { immediate: true })

</script>

<template>
  <article class="active-ticket" :aria-label="t('stnActiveTicket')">
    <div class="active-top">
      <span class="active-badge">{{ t('activeTicket') }}</span>
      <span class="active-type">{{ t(ticketOption(ticket.ticketType).nameKey) }}</span>
    </div>

    <div class="active-main">
      <button v-if="qrDataUrl" type="button" class="active-qr-btn" :aria-label="t('uxShowAtControl')" @click="showFull = true">
        <img :src="qrDataUrl" :alt="t('ticketQrLabel')" class="active-qr" width="128" height="128" />
      </button>
      <div v-else class="active-qr" aria-hidden="true"></div>

      <div class="active-time">
        <span class="active-label">{{ t('validFor') }}</span>
        <span class="active-countdown" role="timer" aria-live="off">{{ countdown }}</span>
        <span class="active-label">{{ t('validUntilTime', '', { time: until }) }}</span>
      </div>
    </div>

    <div class="active-progress" aria-hidden="true">
      <div class="active-progress-fill" :style="{ width: `${remainingPercent}%` }"></div>
    </div>

    <code class="active-code">{{ shortCode }}</code>

    <button type="button" class="active-show" @click="showFull = true">
      <Maximize2 :size="18" aria-hidden="true" />{{ t('uxShowAtControl') }}
    </button>

    <TicketFullScreen
      v-if="showFull"
      :qr-token="ticket.qrToken"
      :type-name="t(ticketOption(ticket.ticketType).nameKey)"
      :short-code="shortCode"
      :countdown="countdown"
      :until="until"
      :expired="remainingMs === 0"
      :now="now"
      @close="showFull = false"
    />
  </article>
</template>

<style scoped>
.active-ticket {
  display: flex;
  flex-direction: column;
  gap: 16px;
  padding: 20px;
  border-radius: var(--radius-xl);
  background: #1e3fae;
  color: #fff;
  font-variant-numeric: tabular-nums;
  text-align: left;
}

.active-top {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 8px;
}

.active-badge {
  display: inline-flex;
  align-items: center;
  gap: 6px;
  padding: 4px 10px;
  border-radius: var(--radius-full);
  background: #fff;
  color: #1e3fae;
  font-size: 12px;
  font-weight: var(--fw-heavy);
  letter-spacing: 0.04em;
  text-transform: uppercase;
}

.active-badge::before {
  content: '';
  width: 6px;
  height: 6px;
  border-radius: 50%;
  background: #1f7a4d;
}

.active-type {
  font-size: 14px;
  color: #d6ddf5;
}

.active-main {
  display: flex;
  align-items: center;
  gap: 16px;
}

.active-qr {
  width: 128px;
  height: 128px;
  flex-shrink: 0;
  border-radius: 12px;
  background: #fff;
  padding: 6px;
}

.active-qr-btn {
  flex-shrink: 0;
  display: flex;
  padding: 0;
  border: none;
  border-radius: 12px;
  background: none;
  cursor: zoom-in;
}

.active-show {
  display: flex;
  align-items: center;
  justify-content: center;
  gap: 8px;
  min-height: 48px;
  border: none;
  border-radius: var(--radius-md);
  background: #fff;
  color: #1e3fae;
  font: inherit;
  font-size: 15px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.active-show:active,
.active-qr-btn:active {
  scale: 0.97;
}

.active-show:focus-visible,
.active-qr-btn:focus-visible {
  outline: 3px solid #fff;
  outline-offset: 3px;
}

.active-time {
  display: flex;
  flex-direction: column;
  gap: 4px;
  min-width: 0;
  /* cronometrul se măsoară după coloana lui, ca să nu iasă din card pe ecrane înguste */
  flex: 1;
  container-type: inline-size;
}

.active-label {
  font-size: 13px;
  color: #d6ddf5;
}

.active-countdown {
  font-family: var(--font-display);
  font-size: 40px;
  font-size: min(40px, 18cqi);
  font-weight: var(--fw-heavy);
  letter-spacing: -0.02em;
  line-height: 1;
  white-space: nowrap;
}

.active-progress {
  height: 6px;
  border-radius: 3px;
  background: rgba(255, 255, 255, 0.25);
  overflow: hidden;
}

.active-progress-fill {
  height: 100%;
  border-radius: 3px;
  background: #fff;
  transition: width 1s linear;
}

.active-code {
  align-self: flex-start;
  font-size: 12px;
  color: #d6ddf5;
}
</style>
