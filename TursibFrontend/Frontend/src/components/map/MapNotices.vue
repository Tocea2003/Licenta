<script setup lang="ts">
// Toast-ul și confirmarea alertelor de sosire.
import type { Notice } from '@/composables/useMapNotices'

defineProps<{
  toast: Notice
  feedback: Notice | null
}>()
</script>

<template>
  <transition name="toast">
    <div v-if="toast.message" class="toast-notification" :class="'toast--' + toast.type">
      {{ toast.message }}
    </div>
  </transition>

  <div
    v-if="feedback"
    class="notification-feedback"
    :class="feedback.type"
    role="status"
    aria-live="polite"
  >
    {{ feedback.message }}
  </div>
</template>

<style scoped>
/* Toast Notifications */
.toast-notification {
  position: fixed;
  top: 80px;
  left: 50%;
  transform: translateX(-50%);
  width: max-content;
  max-width: calc(100vw - 32px);
  padding: 12px 20px;
  border-radius: var(--radius-md);
  font-size: 15px;
  font-weight: var(--fw-semibold);
  z-index: 9999;
  box-shadow: var(--shadow-lg);
  pointer-events: none;
  background: var(--bg-inverse);
  color: var(--text-inverse);
}

.toast--success { background: var(--color-success); color: #fff; }
.toast--error { background: var(--color-danger); color: #fff; }
.toast--info { background: var(--bg-inverse); color: var(--text-inverse); }

.toast-enter-active, .toast-leave-active {
  transition: opacity 0.3s, transform 0.3s;
}
.toast-enter-from, .toast-leave-to {
  opacity: 0;
  transform: translate(-50%, -20px);
}

/* Confirmarea alertelor de sosire */
.notification-feedback {
  position: fixed;
  top: 80px;
  left: 50%;
  transform: translateX(-50%);
  z-index: 1400;
  width: max-content;
  max-width: calc(100vw - 32px);
  padding: 10px 16px;
  border-radius: var(--radius-md);
  font-size: 13px;
  font-weight: var(--fw-semibold);
  box-shadow: var(--shadow-lg);
  border: 1px solid currentColor;
}

.notification-feedback.success {
  background: var(--color-success-soft);
  color: var(--color-success);
}

.notification-feedback.error {
  background: var(--color-danger-soft);
  color: var(--color-danger);
}

.notification-feedback.info {
  background: var(--color-info-soft);
  color: var(--color-info);
}
</style>
