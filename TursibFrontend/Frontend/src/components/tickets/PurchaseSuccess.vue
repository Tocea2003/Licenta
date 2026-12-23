<script setup lang="ts">
// Momentul plății reușite: bifa se desenează, apoi textul.
import { onMounted } from 'vue'

defineProps<{ title: string; subtitle: string }>()

onMounted(() => {
  try {
    navigator.vibrate?.(35)
  } catch {
    // vibrația e doar un bonus
  }
})
</script>

<template>
  <header class="purchase">
    <span class="purchase__badge" aria-hidden="true">
      <span class="purchase__ring"></span>
      <span class="purchase__ring purchase__ring--late"></span>
      <svg viewBox="0 0 52 52" width="72" height="72">
        <circle class="purchase__disc" cx="26" cy="26" r="24" />
        <path class="purchase__tick" d="M15 27.5 22.5 35 37.5 19" pathLength="1" />
      </svg>
    </span>
    <h2 class="purchase__title">{{ title }}</h2>
    <p class="purchase__sub">{{ subtitle }}</p>
  </header>
</template>

<style scoped>
.purchase {
  display: flex;
  flex-direction: column;
  align-items: center;
  gap: 8px;
  padding-top: 12px;
}

.purchase__badge {
  position: relative;
  width: 72px;
  height: 72px;
  margin-bottom: 8px;
}

.purchase__badge svg {
  position: relative;
  display: block;
}

.purchase__disc {
  fill: var(--color-success);
}

.purchase__tick {
  fill: none;
  stroke: #fff;
  stroke-width: 5;
  stroke-linecap: round;
  stroke-linejoin: round;
  stroke-dasharray: 1;
}

.purchase__ring {
  position: absolute;
  inset: 0;
  border: 3px solid var(--color-success);
  border-radius: 50%;
  opacity: 0;
}

.purchase__title {
  margin: 0;
  font-size: 26px;
  font-weight: var(--fw-heavy);
  letter-spacing: -0.02em;
}

.purchase__sub {
  margin: 0;
  color: var(--text-secondary);
}

@media (prefers-reduced-motion: no-preference) {
  .purchase__badge svg {
    animation: purchase-pop 0.45s var(--ease-out-back) backwards;
  }

  .purchase__tick {
    animation: purchase-draw 0.4s ease 0.3s backwards;
  }

  .purchase__ring {
    animation: purchase-ring 0.9s ease-out 0.45s;
  }

  .purchase__ring--late {
    animation-delay: 0.65s;
  }
}

@keyframes purchase-pop {
  from { transform: scale(0.3); opacity: 0; }
}

@keyframes purchase-draw {
  from { stroke-dashoffset: 1; }
}

@keyframes purchase-ring {
  from { transform: scale(1); opacity: 0.7; }
  to { transform: scale(2); opacity: 0; }
}
</style>
