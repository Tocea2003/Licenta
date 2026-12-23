<script setup lang="ts">
import { computed, nextTick, onMounted, onUnmounted, ref, useTemplateRef, watch } from 'vue'
import { RouterLink, type RouteLocationRaw } from 'vue-router'
import { Clock, Heart, Map as MapIcon, Ticket } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'

export type ShellSection = 'map' | 'departures' | 'tickets' | 'favorites'

const props = defineProps<{
  active: ShellSection | null
  /** panoul e pe orar, chiar dacă acum e deschisă altă pagină */
  scheduleOpen: boolean
}>()

const { t, currentLanguage } = useLanguage()

const items = computed(() => [
  {
    id: 'map' as const,
    label: t('map'),
    icon: MapIcon,
    // De pe orar, „Hartă” întoarce planificatorul; altfel nu schimbă tabul ales în panou
    to: (props.scheduleOpen ? { path: '/', query: { tab: 'plan' } } : '/') as RouteLocationRaw
  },
  { id: 'departures' as const, label: t('homeNavDepartures'), icon: Clock, to: { path: '/', query: { tab: 'departures' } } },
  { id: 'tickets' as const, label: t('tickets'), icon: Ticket, to: '/tickets' },
  { id: 'favorites' as const, label: t('favorites'), icon: Heart, to: '/favorites' }
])

// Pastila închisă alunecă sub elementul activ
const nav = useTemplateRef<HTMLElement>('nav')
const ink = ref<{ x: number; width: number } | null>(null)

const measure = async () => {
  await nextTick()
  const current = nav.value?.querySelector<HTMLElement>('[aria-current="page"]')
  ink.value = current?.offsetWidth ? { x: current.offsetLeft, width: current.offsetWidth } : null
}

watch(() => [props.active, currentLanguage.value], measure)

let observer: ResizeObserver | null = null
onMounted(() => {
  void measure()
  if (typeof ResizeObserver === 'function' && nav.value) {
    observer = new ResizeObserver(() => { void measure() })
    observer.observe(nav.value)
  }
  // Fonturile vin după prima randare și schimbă lățimile
  void document.fonts?.ready.then(measure)
})
onUnmounted(() => observer?.disconnect())
</script>

<template>
  <nav ref="nav" class="shell-nav" :class="{ 'shell-nav--inked': ink }" :aria-label="t('homeNavLabel')">
    <span
      v-if="ink"
      class="shell-nav__ink"
      :style="{ width: `${ink.width}px`, transform: `translateX(${ink.x}px)` }"
      aria-hidden="true"
    ></span>
    <RouterLink v-for="item in items" :key="item.id" v-slot="{ href, navigate }" :to="item.to" custom>
      <a
        :href="href"
        class="shell-nav__link"
        :class="{ active: active === item.id }"
        :aria-current="active === item.id ? 'page' : undefined"
        :title="item.label"
        @click="navigate"
      >
        <component :is="item.icon" :size="18" class="shell-nav__icon" aria-hidden="true" />
        <span class="shell-nav__label">{{ item.label }}</span>
      </a>
    </RouterLink>
  </nav>
</template>

<style scoped>
.shell-nav {
  position: relative;
  display: flex;
  gap: 4px;
  margin-left: auto;
  flex-shrink: 0;
}

.shell-nav__ink {
  position: absolute;
  top: 0;
  bottom: 0;
  left: 0;
  border-radius: var(--radius-md);
  background: var(--bg-inverse);
  transition: transform 0.28s cubic-bezier(0.32, 0.72, 0, 1), width 0.28s cubic-bezier(0.32, 0.72, 0, 1);
}

.shell-nav__link {
  position: relative;
  display: flex;
  align-items: center;
  justify-content: center;
  min-width: 44px;
  min-height: 44px;
  padding: 0 14px;
  border-radius: var(--radius-md);
  color: var(--text-primary);
  font-size: 14px;
  font-weight: var(--fw-semibold);
  white-space: nowrap;
  text-decoration: none;
  transition: var(--transition-colors);
}

.shell-nav__link:hover {
  background: var(--bg-tertiary);
  color: var(--text-primary);
  text-decoration: none;
}

.shell-nav__link:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.shell-nav__link.active {
  background: var(--bg-inverse);
  color: var(--text-inverse);
}

/* Cu pastila măsurată, fundalul îl desenează ea */
.shell-nav--inked .shell-nav__link.active { background: transparent; }

.shell-nav__icon { display: none; }

/* Bară îngustă: doar iconițe, cu numele pentru cititoarele de ecran */
@media (max-width: 1099px) {
  .shell-nav__link { padding: 0; }
  .shell-nav__icon { display: block; }

  .shell-nav__label {
    position: absolute;
    width: 1px;
    height: 1px;
    overflow: hidden;
    clip-path: inset(50%);
    white-space: nowrap;
  }
}
</style>
