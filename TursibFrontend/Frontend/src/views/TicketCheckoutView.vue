<template>
  <div class="pg-body">
    <PageHeader :title="t('buyTicket')" :subtitle="t('payWithCardSubtitle')" back-to="/tickets" />

    <ol class="steps" :aria-label="t('buyTicket')">
      <li :class="{ active: step === 1, done: step > 1 }" :aria-current="step === 1 ? 'step' : undefined">
        <span class="step-num"><Check v-if="step > 1" :size="14" aria-hidden="true" /><template v-else>1</template></span>{{ t('ticket') }}
      </li>
      <li :class="{ active: step === 2, done: step > 2 }" :aria-current="step === 2 ? 'step' : undefined">
        <span class="step-num"><Check v-if="step > 2" :size="14" aria-hidden="true" /><template v-else>2</template></span>{{ t('payment') }}
      </li>
      <li :class="{ active: step === 3 }" :aria-current="step === 3 ? 'step' : undefined">
        <span class="step-num">3</span>{{ t('confirmation') }}
      </li>
    </ol>

    <!-- 1. Tipul biletului -->
    <section v-if="step === 1" class="checkout-section">
      <h2 class="pg-section-label">{{ t('chooseTicketType') }}</h2>
      <TicketTypePicker v-model="selectedType" :label="t('chooseTicketType')" />
      <p class="pg-field-hint step-hint">{{ t(selectedOption.descKey) }}</p>
      <button type="button" class="btn btn-primary btn-lg" @click="goToStep2">
        {{ t('continueToPayment', '', { price: formatPrice(selectedOption.price) }) }}
      </button>
    </section>

    <!-- 2. Datele cardului -->
    <section v-if="step === 2" class="checkout-section">
      <!-- Talonul comenzii -->
      <div class="stub">
        <div class="stub-main">
          <span class="stub-name">{{ t(selectedOption.nameKey) }}</span>
          <span class="stub-desc">{{ t(selectedOption.descKey) }}</span>
        </div>
        <div class="stub-foot">
          <span class="stub-price">{{ formatPrice(selectedOption.price) }}</span>
          <button type="button" class="link-btn" :disabled="submitting" :aria-label="t('stnChangeTicket')" @click="goToStep1">{{ t('stnChange') }}</button>
        </div>
      </div>

      <h2 class="pg-section-label">{{ t('cardDetails') }}</h2>
      <CardInputForm @update="onCardUpdate" />

      <div v-if="serverError" class="pg-notice pg-notice--error" role="alert">
        <AlertTriangle :size="18" aria-hidden="true" />
        <span>
          {{ serverError }}
          <RouterLink v-if="outcomeUnknown" to="/tickets">{{ t('viewMyTickets') }}</RouterLink>
        </span>
      </div>

      <button
        type="button"
        class="btn btn-primary btn-lg"
        :disabled="!cardValid || submitting"
        @click="submitPayment"
      >
        <Lock :size="18" aria-hidden="true" />
        {{ submitting ? t('processing') : t('payAmount', '', { price: formatPrice(selectedOption.price) }) }}
      </button>
      <p v-if="!cardValid" class="pg-field-hint pay-hint">{{ t('pageCardIncomplete') }}</p>
    </section>

    <!-- 3. Confirmare -->
    <section v-if="step === 3 && purchased" class="checkout-section success" role="status">
      <span class="success-icon" aria-hidden="true"><Check :size="28" /></span>
      <h2 class="success-title">{{ t('paymentApproved') }}</h2>
      <p class="success-sub">{{ t('ticketIssued') }}</p>

      <ActiveTicketCard v-if="purchased.status === 'active'" :ticket="purchased" />

      <dl class="summary">
        <div><dt>{{ t('ticket') }}</dt><dd>{{ t(selectedOption.nameKey) }}</dd></div>
        <div><dt>{{ t('pricePaid') }}</dt><dd>{{ formatPrice(purchased.priceRon) }}</dd></div>
        <div v-if="purchased.ridesTotal"><dt>{{ t('ridesIncluded') }}</dt><dd>{{ purchased.ridesTotal }} {{ t('rides') }}</dd></div>
        <div><dt>{{ t('validUntil') }}</dt><dd>{{ formatDateTime(purchased.validUntil) }}</dd></div>
        <div v-if="purchased.payment">
          <dt>{{ t('card') }}</dt>
          <dd>{{ purchased.payment.cardBrand === 'visa' ? 'Visa' : purchased.payment.cardBrand === 'mastercard' ? 'Mastercard' : 'Card' }} •••• {{ purchased.payment.cardLast4 }}</dd>
        </div>
      </dl>

      <div class="success-actions">
        <button type="button" class="btn btn-primary btn-lg" @click="router.push('/tickets')">{{ t('viewMyTickets') }}</button>
        <button type="button" class="btn btn-secondary btn-lg" @click="router.push('/')">{{ t('backToMap') }}</button>
      </div>
    </section>
  </div>
</template>

<script setup lang="ts">
import { ref, computed } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import CardInputForm, { type CardData } from '@/components/CardInputForm.vue'
import ticketsService, { type Ticket, type TicketType } from '@/services/ticketsService'
import { useLanguage } from '@/composables/useLanguage'
import { AlertTriangle, Check, Lock } from 'lucide-vue-next'
import PageHeader from '@/components/page/PageHeader.vue'
import ActiveTicketCard from '@/components/tickets/ActiveTicketCard.vue'
import TicketTypePicker from '@/components/tickets/TicketTypePicker.vue'
import { apiErrorKind, apiErrorMessageKey } from '@/utils/apiErrors'
import { localeFor } from '@/utils/locale'
import { TICKET_CATALOG, ticketOption, formatPrice } from '@/constants/ticketCatalog'

const { t, currentLanguage } = useLanguage()
const router = useRouter()
const route = useRoute()

type Step = 1 | 2 | 3
const step = ref<Step>(TICKET_CATALOG.some(o => o.id === route.query.type) ? 2 : 1)
const submitting = ref(false)
const serverError = ref<string | null>(null)
/** Cererea de plată a plecat, dar nu știm dacă a reușit. */
const outcomeUnknown = ref(false)
const purchased = ref<Ticket | null>(null)

// Tipul ales pe pagina de bilete (?type=...) sare direct la plată
const typeFromQuery = TICKET_CATALOG.find(o => o.id === route.query.type)?.id
const selectedType = ref<TicketType>(typeFromQuery ?? 'single')
const cardData = ref<CardData>({
  cardholderName: '',
  cardNumber: '',
  expiryMonth: '',
  expiryYear: '',
  cvv: ''
})
const cardValid = ref(false)

const selectedOption = computed(() => ticketOption(selectedType.value))

function goToStep2() {
  step.value = 2
}

// Formularul de card se demontează, deci și validarea lui trebuie uitată
function goToStep1() {
  cardValid.value = false
  serverError.value = null
  outcomeUnknown.value = false
  step.value = 1
}

async function submitPayment() {
  if (!cardValid.value) return
  submitting.value = true
  serverError.value = null
  outcomeUnknown.value = false
  try {
    const ticket = await ticketsService.purchase({
      ticketType: selectedType.value,
      cardNumber: cardData.value.cardNumber,
      expiryMonth: cardData.value.expiryMonth,
      expiryYear: cardData.value.expiryYear,
      cvv: cardData.value.cvv,
      cardholderName: cardData.value.cardholderName
    })
    purchased.value = ticket
    step.value = 3
  } catch (err: any) {
    const status = err?.response?.status
    const msg = err?.response?.data?.message
    const kind = apiErrorKind(err)
    if (status === 402) {
      serverError.value = msg || t('paymentDeclined')
    } else if (status === 401) {
      serverError.value = t('sessionExpiredLogin')
      setTimeout(() => router.push('/login'), 1500)
    } else if (kind === 'unreachable' || kind === 'server') {
      // Plata poate să fi ajuns la server: nu o declarăm eșuată
      outcomeUnknown.value = true
      serverError.value = t('pagePaymentUnknown')
    } else {
      const key = apiErrorMessageKey(err)
      serverError.value = key ? t(key) : msg || t('paymentGenericError')
    }
  } finally {
    submitting.value = false
  }
}

function formatDateTime(iso: string): string {
  return new Date(iso).toLocaleString(localeFor(currentLanguage.value), {
    day: '2-digit', month: '2-digit', year: 'numeric',
    hour: '2-digit', minute: '2-digit'
  })
}

function onCardUpdate(payload: { data: CardData; valid: boolean }) {
  cardData.value = payload.data
  cardValid.value = payload.valid
}
</script>

<style scoped>
.steps {
  list-style: none;
  margin: 0;
  padding: 0;
  display: grid;
  grid-template-columns: repeat(3, minmax(0, 1fr));
  gap: 6px;
}

.steps li {
  display: flex;
  align-items: center;
  gap: 8px;
  padding-top: 10px;
  border-top: 3px solid var(--border-primary);
  font-size: 13px;
  font-weight: var(--fw-bold);
  color: var(--text-secondary);
}

.steps li.active {
  border-top-color: var(--text-primary);
  color: var(--text-primary);
}

.steps li.done {
  border-top-color: var(--color-success);
  color: var(--color-success);
}

.step-num {
  width: 22px;
  height: 22px;
  border-radius: 50%;
  display: inline-flex;
  align-items: center;
  justify-content: center;
  background: var(--bg-tertiary);
  font-size: 12px;
}

.steps li.active .step-num {
  background: var(--bg-inverse);
  color: var(--text-inverse);
}

.steps li.done .step-num {
  background: var(--color-success);
  color: #fff;
}

.checkout-section {
  display: flex;
  flex-direction: column;
  gap: 14px;
}

.step-hint {
  margin: -6px 0 0;
}

.stub {
  border-radius: var(--radius-xl);
  background: var(--bg-inverse);
  color: var(--text-inverse);
  font-variant-numeric: tabular-nums;
}

.stub-main {
  display: flex;
  flex-direction: column;
  gap: 4px;
  padding: 16px 20px;
  border-bottom: 2px dashed var(--border-secondary);
}

.stub-name {
  font-family: var(--font-display);
  font-size: 20px;
  font-weight: var(--fw-heavy);
}

.stub-desc {
  font-size: 13px;
  opacity: 0.8;
}

.stub-foot {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
  padding: 10px 12px 10px 20px;
}

.stub-price {
  font-family: var(--font-display);
  font-size: 30px;
  font-weight: var(--fw-heavy);
}

.link-btn {
  min-height: 44px;
  padding: 0 8px;
  border: none;
  border-radius: var(--radius-md);
  background: none;
  color: inherit;
  text-decoration: underline;
  font: inherit;
  font-size: 14px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}

.link-btn:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.pay-hint {
  margin: 0;
  text-align: center;
}

.success {
  align-items: stretch;
  text-align: center;
}

.success-icon {
  align-self: center;
  width: 56px;
  height: 56px;
  border-radius: 50%;
  background: var(--color-success-soft);
  color: var(--color-success);
  display: flex;
  align-items: center;
  justify-content: center;
}

.success-title {
  margin: 0;
  font-size: 24px;
  font-weight: var(--fw-heavy);
}

.success-sub {
  margin: 0;
  color: var(--text-secondary);
}

.summary {
  margin: 0;
  padding: 16px;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-lg);
  background: var(--bg-primary);
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 12px 16px;
  text-align: left;
}

.summary dt {
  font-size: 12px;
  color: var(--text-secondary);
}

.summary dd {
  margin: 2px 0 0;
  font-weight: var(--fw-semibold);
}

.success-actions {
  display: flex;
  flex-direction: column;
  gap: 8px;
}
</style>
