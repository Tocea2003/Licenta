<template>
  <Teleport to="body">
    <Transition name="fade">
      <div v-if="show" class="onboarding-overlay" @click="handleSkip">
        <div
          ref="cardEl"
          class="onboarding-card"
          role="dialog"
          aria-modal="true"
          :aria-label="t(currentStepData.titleKey)"
          @click.stop
          @keydown="handleKeydown"
        >
          <div class="hero">
            <div class="progress" aria-hidden="true">
              <span v-for="(_, index) in steps" :key="index" class="progress-bar" :class="{ active: index <= currentStep }"></span>
            </div>
            <button type="button" class="close-btn" :aria-label="t('close')" @click="handleSkip">
              <X :size="20" aria-hidden="true" />
            </button>
            <Transition name="slide-fade" mode="out-in">
              <span :key="currentStep" class="step-icon" aria-hidden="true">
                <component :is="currentStepData.icon" :size="44" />
              </span>
            </Transition>
          </div>

          <span class="step-count">{{ t('onboardStepOf', '', { n: currentStep + 1, total: steps.length }) }}</span>

          <Transition name="slide-fade" mode="out-in">
            <div :key="currentStep" class="step">
              <h2 class="step-title">{{ t(currentStepData.titleKey) }}</h2>
              <p class="step-text">{{ t(currentStepData.textKey) }}</p>
            </div>
          </Transition>

          <div class="navigation">
            <button v-if="currentStep > 0" type="button" class="btn btn-secondary" @click="previousStep">{{ t('back') }}</button>
            <button v-else type="button" class="btn btn-ghost" @click="handleSkip">{{ t('onboardSkip') }}</button>
            <button ref="primaryEl" type="button" class="btn btn-primary" @click="nextStep">
              {{ currentStep === steps.length - 1 ? t('onboardStart') : t('onboardNext') }}
            </button>
          </div>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<script setup lang="ts">
import { ref, computed, nextTick, watch } from 'vue'
import { Bell, BusFront, Map as MapIcon, Route, Ticket, X } from 'lucide-vue-next'
import { useOnboarding } from '@/composables/useOnboarding'
import { useLanguage } from '@/composables/useLanguage'

const props = defineProps<{
  show: boolean
}>()

const emit = defineEmits<{
  close: []
}>()

const { completeOnboarding } = useOnboarding()
const { t } = useLanguage()
const currentStep = ref(0)

const steps = [
  { icon: BusFront, titleKey: 'onboardWelcomeTitle', textKey: 'onboardWelcomeText' },
  { icon: MapIcon, titleKey: 'onboardMapTitle', textKey: 'onboardMapText' },
  { icon: Route, titleKey: 'onboardPlanTitle', textKey: 'onboardPlanText' },
  { icon: Bell, titleKey: 'onboardAlertsTitle', textKey: 'onboardAlertsText' },
  { icon: Ticket, titleKey: 'onboardTicketsTitle', textKey: 'onboardTicketsText' }
]

const currentStepData = computed(() => steps[currentStep.value] ?? steps[0]!)

const cardEl = ref<HTMLElement | null>(null)
const primaryEl = ref<HTMLButtonElement | null>(null)

// Redeschis manual, turul pornește de la început, cu focus pe butonul principal
watch(() => props.show, async (show) => {
  if (!show) return
  currentStep.value = 0
  await nextTick()
  primaryEl.value?.focus()
}, { immediate: true })

const handleKeydown = (event: KeyboardEvent) => {
  if (event.key === 'Escape') {
    handleSkip()
    return
  }
  if (event.key !== 'Tab' || !cardEl.value) return
  const buttons = cardEl.value.querySelectorAll<HTMLButtonElement>('button')
  const first = buttons[0]
  const last = buttons[buttons.length - 1]
  if (event.shiftKey && document.activeElement === first) {
    event.preventDefault()
    last?.focus()
  } else if (!event.shiftKey && document.activeElement === last) {
    event.preventDefault()
    first?.focus()
  }
}

const nextStep = () => {
  if (currentStep.value < steps.length - 1) {
    currentStep.value++
  } else {
    finishOnboarding()
  }
}

const previousStep = () => {
  if (currentStep.value > 0) {
    currentStep.value--
  }
}

const handleSkip = () => {
  finishOnboarding()
}

const finishOnboarding = () => {
  completeOnboarding()
  emit('close')
}
</script>

<style scoped>
.onboarding-overlay {
  position: fixed;
  inset: 0;
  z-index: 3000;
  display: flex;
  align-items: center;
  justify-content: center;
  padding: 16px;
  background: var(--bg-overlay);
}

.onboarding-card {
  width: 100%;
  max-width: 420px;
  max-height: calc(100dvh - 32px);
  overflow-y: auto;
  display: flex;
  flex-direction: column;
  gap: 12px;
  padding: 0 24px 24px;
  border-radius: var(--radius-xl);
  background: var(--bg-primary);
  color: var(--text-primary);
  box-shadow: var(--shadow-xl);
  font-family: var(--font-sans);
}

.hero {
  position: relative;
  display: flex;
  align-items: center;
  justify-content: center;
  flex-shrink: 0;
  margin: 0 -24px 4px;
  padding: 64px 24px 28px;
  background: var(--accent-primary-soft);
}

.progress {
  position: absolute;
  top: 28px;
  left: 24px;
  right: 80px;
  display: grid;
  grid-auto-flow: column;
  grid-auto-columns: 1fr;
  gap: 4px;
}

.progress-bar {
  height: 4px;
  border-radius: 2px;
  background: var(--border-primary);
}

.progress-bar.active {
  background: var(--accent-primary);
}

.close-btn {
  position: absolute;
  top: 8px;
  right: 12px;
  width: 44px;
  height: 44px;
  border: none;
  border-radius: var(--radius-md);
  background: transparent;
  color: var(--text-secondary);
  display: flex;
  align-items: center;
  justify-content: center;
  cursor: pointer;
}

.close-btn:hover {
  background: var(--bg-primary);
  color: var(--text-primary);
}

.close-btn:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.step-icon {
  width: 96px;
  height: 96px;
  border-radius: 28px;
  background: var(--accent-primary);
  color: var(--text-on-accent);
  display: flex;
  align-items: center;
  justify-content: center;
  box-shadow: var(--shadow-lg);
}

.step-count {
  font-size: 12px;
  font-weight: var(--fw-bold);
  letter-spacing: 0.06em;
  text-transform: uppercase;
  color: var(--text-secondary);
}

.step {
  display: flex;
  flex-direction: column;
  gap: 8px;
  min-height: 124px;
}

.step-title {
  margin: 0;
  font-size: 26px;
  font-weight: var(--fw-heavy);
  line-height: 1.2;
  letter-spacing: -0.02em;
}

.step-text {
  margin: 0;
  font-size: 16px;
  line-height: 1.55;
  color: var(--text-secondary);
}

.navigation {
  display: flex;
  gap: 8px;
}

.navigation .btn {
  flex: 1;
  min-height: 48px;
}

/* Pe telefon: foaie de jos, butoanele la îndemâna degetului */
@media (max-width: 767px) {
  .onboarding-overlay {
    align-items: flex-end;
    padding: 0;
  }

  .onboarding-card {
    max-width: none;
    border-radius: var(--radius-xl) var(--radius-xl) 0 0;
    padding-bottom: calc(20px + var(--safe-bottom));
  }
}

.fade-enter-active,
.fade-leave-active {
  transition: opacity 0.2s ease;
}

.fade-enter-from,
.fade-leave-to {
  opacity: 0;
}

.slide-fade-enter-active,
.slide-fade-leave-active {
  transition: opacity 0.15s ease, transform 0.15s ease;
}

.slide-fade-enter-from {
  opacity: 0;
  transform: translateX(12px);
}

.slide-fade-leave-to {
  opacity: 0;
  transform: translateX(-12px);
}
</style>
