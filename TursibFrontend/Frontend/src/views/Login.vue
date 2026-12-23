<template>
  <main class="auth-page">
    <div class="auth-shell">
      <AuthAside />
      <div class="auth-card">
        <router-link to="/" class="auth-brand">
          <span class="auth-brand-mark" aria-hidden="true"><BusFront :size="20" /></span>
          <span class="auth-brand-name">Tursib</span>
        </router-link>

        <header>
          <h1 class="auth-title">{{ t('loginTitle') }}</h1>
          <p class="auth-subtitle">{{ t('loginSubtitle') }}</p>
        </header>

        <form @submit.prevent="handleLogin" class="auth-form" novalidate>
          <div class="auth-field">
            <label for="username" class="auth-label">{{ t('username') }}</label>
            <input
              id="username"
              ref="usernameInput"
              v-model="credentials.username"
              type="text"
              class="auth-input"
              :class="{ 'is-invalid': usernameError }"
              :placeholder="t('enterUsername')"
              required
              autocomplete="username"
              autocapitalize="none"
              :disabled="isLoading"
              :aria-invalid="usernameError ? 'true' : undefined"
              :aria-describedby="usernameError ? 'username-error' : undefined"
              @blur="touched.username = credentials.username !== ''"
            />
            <small v-if="usernameError" id="username-error" class="auth-hint is-error">{{ usernameError }}</small>
          </div>

          <div class="auth-field">
            <label for="password" class="auth-label">{{ t('password') }}</label>
            <div class="auth-input-wrap">
              <input
                id="password"
                ref="passwordInput"
                @keydown="watchCapsLock"
                @keyup="watchCapsLock"
                v-model="credentials.password"
                :type="showPassword ? 'text' : 'password'"
                class="auth-input"
                :class="{ 'is-invalid': passwordError }"
                :placeholder="t('enterPassword')"
                required
                autocomplete="current-password"
                :disabled="isLoading"
                :aria-invalid="passwordError ? 'true' : undefined"
                :aria-describedby="passwordError ? 'password-error' : undefined"
              />
              <button
                type="button"
                class="auth-input-action"
                @click="togglePasswordVisibility"
                :aria-label="showPassword ? t('hidePassword') : t('showPassword')"
              >
                <EyeOff v-if="showPassword" :size="18" aria-hidden="true" />
                <Eye v-else :size="18" aria-hidden="true" />
              </button>
            </div>
            <small v-if="capsLock" class="auth-hint auth-caps" role="status">{{ t('uxCapsLock') }}</small>
            <small v-if="passwordError" id="password-error" class="auth-hint is-error">{{ passwordError }}</small>
          </div>

          <label class="auth-check">
            <input type="checkbox" v-model="rememberMe" />
            <span>{{ t('rememberMe') }}</span>
          </label>

          <Transition name="fade">
            <div v-if="errorMessage" class="auth-error" role="alert">
              <WifiOff v-if="canRetry" :size="18" aria-hidden="true" />
              <AlertTriangle v-else :size="18" aria-hidden="true" />
              <span class="auth-error-body">
                <span>{{ errorMessage }}</span>
                <button v-if="canRetry" type="button" class="auth-retry" @click="handleLogin">{{ t('retry') }}</button>
              </span>
            </div>
          </Transition>

          <button type="submit" class="auth-submit" :disabled="isLoading">
            <span v-if="isLoading" class="auth-spinner" aria-hidden="true"></span>
            <LogIn v-else :size="18" aria-hidden="true" />
            {{ isLoading ? t('connecting') : t('loginButton') }}
          </button>

          <p v-if="slow" class="auth-hint" role="status">{{ t('pageSlowServer') }}</p>
          <p v-else class="auth-hint">{{ t('loginHint') }}</p>
        </form>

        <div class="auth-divider">{{ t('or') }}</div>

        <GoogleSignIn @success="handleGoogleSuccess" @error="handleGoogleError" />

        <footer class="auth-footer">
          <router-link to="/signup">{{ t('noAccount') }} <strong>{{ t('createOne') }}</strong></router-link>
          <router-link to="/" class="auth-back"><ArrowLeft :size="16" aria-hidden="true" />{{ t('backToMap') }}</router-link>
        </footer>
      </div>
    </div>
  </main>
</template>

<script setup lang="ts">
import { AlertTriangle, ArrowLeft, BusFront, Eye, EyeOff, LogIn, WifiOff } from 'lucide-vue-next'
import '@/assets/auth.css'
import { computed, onMounted, reactive, ref } from 'vue'
import { authService } from '@/services/adminService'
import GoogleSignIn from '@/components/GoogleSignIn.vue'
import AuthAside from '@/components/page/AuthAside.vue'
import { useLanguage } from '@/composables/useLanguage'
import { useSlowHint } from '@/composables/useSlowHint'
import { useCapsLock } from '@/composables/useCapsLock'
import { apiErrorKind, apiErrorMessageKey } from '@/utils/apiErrors'

const { t } = useLanguage()

const credentials = ref({
  username: '',
  password: ''
})

const isLoading = ref(false)
const errorMessage = ref('')
const canRetry = ref(false)
const rememberMe = ref(false)
const showPassword = ref(false)
const touched = reactive({ username: false, password: false })
const usernameInput = ref<HTMLInputElement | null>(null)
const passwordInput = ref<HTMLInputElement | null>(null)
const slow = useSlowHint(() => isLoading.value)
const { capsLock, watchCapsLock } = useCapsLock()

const usernameError = computed(() => touched.username && !credentials.value.username ? t('pageUsernameRequired') : '')
const passwordError = computed(() => touched.password && !credentials.value.password ? t('pagePasswordRequired') : '')

// Check for saved credentials on mount
onMounted(() => {
  const savedUsername = localStorage.getItem('saved_username')
  if (savedUsername) {
    credentials.value.username = savedUsername
    rememberMe.value = true
  }
})

const handleLogin = async () => {
  if (isLoading.value) return
  errorMessage.value = ''
  canRetry.value = false

  touched.username = true
  touched.password = true
  if (usernameError.value) return usernameInput.value?.focus()
  if (passwordError.value) return passwordInput.value?.focus()

  isLoading.value = true

  try {
    const response = await authService.login(credentials.value)

    // Save credentials if remember me is checked
    if (rememberMe.value) {
      localStorage.setItem('saved_username', credentials.value.username)
    } else {
      localStorage.removeItem('saved_username')
    }

    // Salvează token și user info
    localStorage.setItem('token', response.token)
    localStorage.setItem('user', JSON.stringify({
      username: response.username,
      role: response.role
    }))

    // Reload page pentru a reinițializa toate composable-urile cu noul token
    window.location.href = '/'
  } catch (error: any) {
    console.error('❌ Login error:', error)
    const key = apiErrorMessageKey(error)
    canRetry.value = key !== null && apiErrorKind(error) !== 'rateLimit'
    if (key) {
      errorMessage.value = t(key)
    } else if (apiErrorKind(error) === 'unauthorized') {
      errorMessage.value = t('wrongCredentials')
    } else {
      errorMessage.value = error?.response?.data?.message || t('pageErrGeneric')
    }
  } finally {
    isLoading.value = false
  }
}

const togglePasswordVisibility = () => {
  showPassword.value = !showPassword.value
}

const handleGoogleSuccess = (userData: any) => {
  // Salvează token și user info
  localStorage.setItem('token', userData.token)
  localStorage.setItem('user', JSON.stringify({
    username: userData.username,
    role: userData.role
  }))

  // Reload page pentru a reinițializa toate composable-urile cu noul token
  window.location.href = '/'
}

const handleGoogleError = (error: string) => {
  canRetry.value = false
  errorMessage.value = error || t('googleLoginError')
}
</script>

<style scoped>
.fade-enter-active,
.fade-leave-active {
  transition: opacity 0.2s ease;
}

.fade-enter-from,
.fade-leave-to {
  opacity: 0;
}
</style>
