<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, useTemplateRef } from 'vue'
import { BarChart3, History, Languages, LogIn, LogOut, Moon, Settings, ShieldCheck, Sun, User } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'
import type { MapMenuAction } from './MapControls.vue'

const props = defineProps<{
  username: string
  isAuthenticated: boolean
  isAdmin: boolean
  isDark: boolean
}>()

const emit = defineEmits<{
  menu: [action: MapMenuAction]
  toggleLanguage: []
  toggleDark: []
}>()

const { t, currentLanguage } = useLanguage()

/** „ion.lupu” → IL, „cristi” → CR. */
const initials = computed(() => {
  if (!props.isAuthenticated) return ''
  const parts = props.username.split('@')[0]?.split(/[\s._-]+/).filter(Boolean) ?? []
  const [first, second] = parts
  if (!first) return ''
  return (second ? first.charAt(0) + second.charAt(0) : first.slice(0, 2)).toUpperCase()
})

const open = ref(false)
const root = useTemplateRef<HTMLElement>('root')
const trigger = useTemplateRef<HTMLButtonElement>('trigger')

const choose = (action: MapMenuAction) => {
  open.value = false
  emit('menu', action)
}

const closeOnOutsideClick = (event: MouseEvent) => {
  if (!root.value?.contains(event.target as Node)) open.value = false
}
const closeOnEscape = (event: KeyboardEvent) => {
  if (event.key !== 'Escape' || !open.value) return
  event.preventDefault()
  open.value = false
  trigger.value?.focus()
}
onMounted(() => {
  document.addEventListener('click', closeOnOutsideClick)
  document.addEventListener('keydown', closeOnEscape)
})
onUnmounted(() => {
  document.removeEventListener('click', closeOnOutsideClick)
  document.removeEventListener('keydown', closeOnEscape)
})
</script>

<template>
  <div ref="root" class="account">
    <button
      ref="trigger"
      type="button"
      class="account__avatar"
      :aria-label="t('homeAccount')"
      :aria-expanded="open"
      @click="open = !open"
    >
      <template v-if="initials">{{ initials }}</template>
      <User v-else :size="20" aria-hidden="true" />
    </button>

    <div v-if="open" class="account__menu">
      <button type="button" class="account__item" @click="choose('settings')">
        <Settings :size="18" aria-hidden="true" /><span>{{ t('settings') }}</span>
      </button>
      <button type="button" class="account__item" @click="choose('statistics')">
        <BarChart3 :size="18" aria-hidden="true" /><span>{{ t('statistics') }}</span>
      </button>
      <button type="button" class="account__item" @click="choose('history')">
        <History :size="18" aria-hidden="true" /><span>{{ t('tripHistory') }}</span>
      </button>
      <div class="account__divider"></div>
      <button type="button" class="account__item" @click="emit('toggleLanguage')">
        <Languages :size="18" aria-hidden="true" />
        <span>{{ t('language') }}</span>
        <span class="account__value">{{ currentLanguage.toUpperCase() }}</span>
      </button>
      <button type="button" class="account__item" :aria-pressed="isDark" @click="emit('toggleDark')">
        <Sun v-if="isDark" :size="18" aria-hidden="true" />
        <Moon v-else :size="18" aria-hidden="true" />
        <span>{{ t('darkMode') }}</span>
      </button>
      <div class="account__divider"></div>
      <button v-if="isAdmin" type="button" class="account__item" @click="choose('admin')">
        <ShieldCheck :size="18" aria-hidden="true" /><span>{{ t('adminPanel') }}</span>
      </button>
      <button v-if="!isAuthenticated" type="button" class="account__item" @click="choose('login')">
        <LogIn :size="18" aria-hidden="true" /><span>{{ t('loginButton') }}</span>
      </button>
      <button v-else type="button" class="account__item account__item--danger" @click="choose('logout')">
        <LogOut :size="18" aria-hidden="true" /><span>{{ t('logout') }}</span>
      </button>
    </div>
  </div>
</template>

<style scoped>
.account {
  position: relative;
  flex-shrink: 0;
}

.account__avatar {
  position: relative;
  display: flex;
  align-items: center;
  justify-content: center;
  width: 40px;
  height: 40px;
  border: none;
  border-radius: 50%;
  background: var(--accent-primary);
  color: var(--text-on-accent);
  font: inherit;
  font-size: 13px;
  font-weight: var(--fw-bold);
  cursor: pointer;
}
.account__avatar::after {
  content: '';
  position: absolute;
  inset: -2px;
}
.account__avatar:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.account__menu {
  position: absolute;
  top: calc(100% + 12px);
  right: -8px;
  width: 230px;
  max-height: calc(100dvh - 200px);
  overflow-y: auto;
  padding: 6px;
  border: 1px solid var(--border-primary);
  border-radius: var(--radius-lg);
  background: var(--bg-elevated);
  box-shadow: var(--shadow-xl);
  cursor: default;
}

.account__item {
  display: flex;
  align-items: center;
  gap: 12px;
  width: 100%;
  min-height: 44px;
  padding: 8px 12px;
  border: none;
  border-radius: var(--radius-md);
  background: none;
  color: var(--text-primary);
  font: inherit;
  font-size: 15px;
  font-weight: var(--fw-semibold);
  text-align: left;
  cursor: pointer;
}
.account__item:hover,
.account__item:focus-visible {
  outline: none;
  background: var(--bg-tertiary);
}
.account__item svg { flex-shrink: 0; }
.account__item--danger { color: var(--color-danger); }
.account__value {
  margin-left: auto;
  color: var(--text-secondary);
  font-family: var(--font-display);
  font-size: 13px;
}
.account__divider {
  height: 1px;
  margin: 4px 8px;
  background: var(--border-primary);
}
</style>
