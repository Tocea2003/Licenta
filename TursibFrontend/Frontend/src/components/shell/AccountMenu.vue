<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref, useTemplateRef, watch } from 'vue'
import { RouterLink, useRoute, useRouter } from 'vue-router'
import { BarChart3, Info, LogIn, LogOut, Settings, ShieldCheck, User, UserPlus } from 'lucide-vue-next'
import { useLanguage } from '@/composables/useLanguage'
import { authService } from '@/services/adminService'
import { useDismiss } from './useDismiss'
import './shell.css'

const { t } = useLanguage()
const route = useRoute()
const router = useRouter()

const readSession = () => {
  if (!authService.isAuthenticated()) return { signedIn: false, username: '', isAdmin: false }
  let user: { username: string; role: string } | null
  try {
    user = authService.getUser()
  } catch {
    user = null
  }
  return { signedIn: true, username: user?.username ?? '', isAdmin: user?.role?.toLowerCase() === 'admin' }
}

// localStorage nu e reactiv: recitim la navigare, la deschidere și rar (deconectare din meniul hărții)
const session = ref(readSession())
const refresh = () => { session.value = readSession() }
let timer: number | undefined
onMounted(() => { timer = window.setInterval(refresh, 2000) })
onUnmounted(() => window.clearInterval(timer))

/** „ion.lupu” → IL, „cristi” → CR. */
const initials = computed(() => {
  const [first, second] = session.value.username.split('@')[0]?.split(/[\s._-]+/).filter(Boolean) ?? []
  if (!first) return ''
  return (second ? first.charAt(0) + second.charAt(0) : first.slice(0, 2)).toUpperCase()
})

const open = ref(false)
const root = useTemplateRef<HTMLElement>('root')
const trigger = useTemplateRef<HTMLButtonElement>('trigger')
useDismiss(root, open, trigger)

const toggle = () => {
  refresh()
  open.value = !open.value
}

watch(() => route.fullPath, () => {
  open.value = false
  refresh()
})

/** Elementul ales dispare odată cu meniul: focusul revine pe buton, nu pe `body`. */
const onChoose = (event: MouseEvent) => {
  if (!(event.target as Element).closest('a, button')) return
  open.value = false
  trigger.value?.focus()
}

const logout = () => {
  authService.logout()
  refresh()
  open.value = false
  if (route.meta.requiresAuth) void router.push('/')
}
</script>

<template>
  <div ref="root" class="shell-popover">
    <button
      ref="trigger"
      type="button"
      class="shell-avatar"
      :class="{ 'shell-avatar--guest': !session.signedIn }"
      :aria-label="t('homeAccount')"
      :aria-expanded="open"
      :title="session.username || t('homeAccount')"
      @click="toggle"
    >
      <span class="shell-avatar__face">
        <template v-if="initials">{{ initials }}</template>
        <User v-else :size="20" aria-hidden="true" />
      </span>
    </button>

    <Transition name="shell-drop">
      <div v-if="open" class="shell-menu" @click="onChoose">
        <p v-if="session.signedIn" class="shell-account__who">
          <strong>{{ session.username }}</strong>
          <span>{{ t('pageSignedIn') }}</span>
        </p>
        <template v-else>
          <RouterLink to="/login" class="shell-menu__item">
            <LogIn :size="18" aria-hidden="true" /><span>{{ t('loginButton') }}</span>
          </RouterLink>
          <RouterLink to="/signup" class="shell-menu__item">
            <UserPlus :size="18" aria-hidden="true" /><span>{{ t('createAccount') }}</span>
          </RouterLink>
          <div class="shell-menu__divider"></div>
        </template>

        <RouterLink to="/settings" class="shell-menu__item">
          <Settings :size="18" aria-hidden="true" /><span>{{ t('settings') }}</span>
        </RouterLink>
        <RouterLink to="/statistics" class="shell-menu__item">
          <BarChart3 :size="18" aria-hidden="true" /><span>{{ t('statistics') }}</span>
        </RouterLink>
        <RouterLink to="/about" class="shell-menu__item">
          <Info :size="18" aria-hidden="true" /><span>{{ t('aboutApp') }}</span>
        </RouterLink>

        <template v-if="session.signedIn">
          <div class="shell-menu__divider"></div>
          <RouterLink v-if="session.isAdmin" to="/admin/routes" class="shell-menu__item">
            <ShieldCheck :size="18" aria-hidden="true" /><span>{{ t('adminPanel') }}</span>
          </RouterLink>
          <button type="button" class="shell-menu__item shell-menu__item--danger" @click="logout">
            <LogOut :size="18" aria-hidden="true" /><span>{{ t('logout') }}</span>
          </button>
        </template>
      </div>
    </Transition>
  </div>
</template>

<style scoped>
.shell-avatar {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 44px;
  height: 44px;
  padding: 2px;
  border: none;
  border-radius: 50%;
  background: transparent;
  color: var(--text-on-accent);
  font: inherit;
  font-size: 14px;
  font-weight: var(--fw-bold);
  cursor: pointer;
  transition: transform 0.1s ease;
}

.shell-avatar__face {
  display: flex;
  align-items: center;
  justify-content: center;
  width: 100%;
  height: 100%;
  border-radius: 50%;
  background: var(--accent-primary);
}

.shell-avatar--guest .shell-avatar__face {
  border: 1px solid var(--border-primary);
  background: var(--bg-tertiary);
  color: var(--text-primary);
}

.shell-avatar:active { transform: scale(0.96); }

.shell-avatar:focus-visible {
  outline: none;
  box-shadow: var(--ring-focus);
}

.shell-account__who {
  display: flex;
  flex-direction: column;
  margin: 0 0 4px;
  padding: 8px 12px;
  border-bottom: 1px solid var(--border-primary);
  overflow-wrap: anywhere;
}

.shell-account__who span {
  font-size: 13px;
  color: var(--text-secondary);
}

@media (prefers-reduced-motion: reduce) {
  .shell-avatar:active { transform: none; }
}
</style>
