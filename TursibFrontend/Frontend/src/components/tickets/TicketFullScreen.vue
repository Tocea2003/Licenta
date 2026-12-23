<script setup lang="ts">
// Biletul pe tot ecranul, de arătat la control: QR mare, ceas care merge și ecran ținut aprins.
import { computed, nextTick, onMounted, onUnmounted, ref, watch } from 'vue'
import QRCode from 'qrcode'
import { Sun, X } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'
import { useWakeLock } from '@/composables/useWakeLock'
import { localeFor } from '@/utils/locale'
import '@/assets/motion.css'

const props = defineProps<{
  qrToken: string
  typeName: string
  shortCode: string
  /** Numărătoarea și ora de expirare, deja formatate de card. */
  countdown: string
  until: string
  expired: boolean
  now: number
}>()

const emit = defineEmits<{ close: [] }>()

const { t, currentLanguage } = useLanguage()
const { held } = useWakeLock(() => !props.expired)

const qr = ref<string | null>(null)
const closeButton = ref<HTMLButtonElement | null>(null)

// Ora cu secunde: arată că nu e o captură de ecran
const clock = computed(() => new Date(props.now).toLocaleTimeString(localeFor(currentLanguage.value), {
  hour: '2-digit', minute: '2-digit', second: '2-digit'
}))

watch(() => props.qrToken, async token => {
  try {
    qr.value = await QRCode.toDataURL(token, { margin: 2, width: 640, color: { dark: '#16181d', light: '#ffffff' } })
  } catch (error) {
    console.error('QR generation failed:', error)
    qr.value = null
  }
}, { immediate: true })

// În faza de captură, ca Escape să închidă doar biletul, nu și panoul de dedesubt
const onKeydown = (event: KeyboardEvent) => {
  if (event.key === 'Escape') {
    event.preventDefault()
    event.stopPropagation()
    emit('close')
  } else if (event.key === 'Tab') {
    // un singur control în fereastră
    event.preventDefault()
    closeButton.value?.focus()
  }
}

let returnFocusTo: HTMLElement | null = null

onMounted(async () => {
  returnFocusTo = document.activeElement as HTMLElement | null
  window.addEventListener('keydown', onKeydown, true)
  await nextTick()
  closeButton.value?.focus()
})

onUnmounted(() => {
  window.removeEventListener('keydown', onKeydown, true)
  returnFocusTo?.focus?.({ preventScroll: true })
})
</script>

<template>
  <Teleport to="body">
    <div class="ux-overlay full-ticket" role="dialog" aria-modal="true" :aria-label="t('uxControlTitle')">
      <div class="full-ticket__top">
        <span class="full-ticket__type">{{ typeName }}</span>
        <button ref="closeButton" type="button" class="full-ticket__close" :aria-label="t('close')" @click="emit('close')">
          <X :size="24" aria-hidden="true" />
        </button>
      </div>

      <div class="full-ticket__body">
        <span class="full-ticket__status" :class="{ 'is-expired': expired }" role="status">
          <span class="full-ticket__dot" :class="{ 'ux-pulse': !expired }" aria-hidden="true"></span>
          {{ expired ? t('uxTicketExpired') : t('statusActive') }}
        </span>

        <div class="full-ticket__qr ux-rise" :class="{ 'is-expired': expired }">
          <img v-if="qr" :src="qr" :alt="t('ticketQrLabel')" />
        </div>
        <code class="full-ticket__code">{{ shortCode }}</code>

        <div v-if="!expired" class="full-ticket__time">
          <span class="full-ticket__label">{{ t('validFor') }}</span>
          <span class="full-ticket__countdown">{{ countdown }}</span>
          <span class="full-ticket__label">{{ t('validUntilTime', '', { time: until }) }}</span>
        </div>
      </div>

      <div class="full-ticket__foot">
        <span class="full-ticket__clock">{{ t('uxTimeNow') }} <strong>{{ clock }}</strong></span>
        <span v-if="held" class="full-ticket__awake"><Sun :size="14" aria-hidden="true" />{{ t('uxScreenAwake') }}</span>
      </div>
    </div>
  </Teleport>
</template>

<style scoped>
/* Alb în ambele teme: scanerul are nevoie de contrast */
.full-ticket {
  position: fixed;
  inset: 0;
  z-index: 4000;
  display: flex;
  flex-direction: column;
  overflow-y: auto;
  padding: calc(12px + env(safe-area-inset-top, 0px)) 16px calc(16px + env(safe-area-inset-bottom, 0px));
  background: #fff;
  color: #16181d;
  font-family: var(--font-sans);
  font-variant-numeric: tabular-nums;
}

.full-ticket__top,
.full-ticket__foot {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  flex-shrink: 0;
}

.full-ticket__type {
  font-family: var(--font-display);
  font-size: 20px;
  font-weight: var(--fw-heavy);
}

.full-ticket__close {
  width: 48px;
  height: 48px;
  flex-shrink: 0;
  display: flex;
  align-items: center;
  justify-content: center;
  border: 1px solid #dad6ce;
  border-radius: 50%;
  background: #fff;
  color: #16181d;
  cursor: pointer;
}

.full-ticket__body {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 12px;
  margin: auto 0;
  padding: 16px 0;
  text-align: center;
}

.full-ticket__status {
  display: inline-flex;
  align-items: center;
  gap: 8px;
  padding: 6px 16px;
  border-radius: var(--radius-full);
  background: #1f7a4d;
  color: #fff;
  font-size: 15px;
  font-weight: var(--fw-heavy);
  letter-spacing: 0.04em;
  text-transform: uppercase;
}

.full-ticket__status.is-expired {
  background: #b42318;
}

.full-ticket__dot {
  width: 9px;
  height: 9px;
  border-radius: 50%;
  background: #fff;
}

.full-ticket__qr {
  width: min(86vw, 52vh, 420px);
  aspect-ratio: 1;
}

.full-ticket__qr img {
  display: block;
  width: 100%;
  height: 100%;
}

.full-ticket__qr.is-expired {
  opacity: 0.15;
}

.full-ticket__code {
  font-size: 14px;
  color: #5b606b;
}

.full-ticket__time {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 2px;
}

.full-ticket__label {
  font-size: 14px;
  color: #5b606b;
}

.full-ticket__countdown {
  font-family: var(--font-display);
  font-size: 56px;
  font-weight: var(--fw-heavy);
  line-height: 1;
  letter-spacing: -0.02em;
}

.full-ticket__foot {
  flex-wrap: wrap;
  font-size: 14px;
  color: #5b606b;
}

.full-ticket__clock strong {
  color: #16181d;
  font-size: 18px;
}

.full-ticket__awake {
  display: inline-flex;
  align-items: center;
  gap: 6px;
}
</style>
