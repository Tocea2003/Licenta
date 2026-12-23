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
          <h1 class="auth-title">{{ t('signupTitle') }}</h1>
          <p class="auth-subtitle">{{ t('signupSubtitle') }}</p>
        </header>

        <form @submit.prevent="handleSignUp" class="auth-form" novalidate>
          <div class="auth-field">
            <label for="username" class="auth-label">{{ t('username') }}</label>
            <div class="auth-input-wrap">
              <input
                id="username"
                ref="usernameInput"
                autocapitalize="none"
                :aria-invalid="usernameError ? 'true' : undefined"
                @blur="touched.username = credentials.username !== ''"
                v-model="credentials.username"
                type="text"
                class="auth-input"
                :class="{ 'is-valid': usernameValid === true && !usernameError, 'is-invalid': usernameError }"
                :placeholder="t('chooseUsername')"
                required
                autocomplete="username"
                :disabled="isLoading"
                minlength="3"
                aria-describedby="username-hint"
              />
              <span v-if="usernameError || usernameValid" class="auth-input-status" :class="usernameError ? 'is-invalid' : 'is-valid'" aria-hidden="true">
                <X v-if="usernameError" :size="18" />
                <Check v-else :size="18" />
              </span>
            </div>
            <small id="username-hint" class="auth-hint" :class="{ 'is-error': usernameError }">{{ usernameError || t('min3Chars') }}</small>
          </div>

          <div class="auth-field">
            <label for="password" class="auth-label">{{ t('password') }}</label>
            <div class="auth-input-wrap">
              <input
                id="password"
                ref="passwordInput"
                @keydown="watchCapsLock"
                @keyup="watchCapsLock"
                :aria-invalid="passwordError ? 'true' : undefined"
                @blur="touched.password = credentials.password !== ''"
                v-model="credentials.password"
                :type="showPassword ? 'text' : 'password'"
                class="auth-input"
                :class="{ 'is-valid': passwordValid === true, 'is-invalid': passwordError }"
                :placeholder="t('choosePassword')"
                required
                autocomplete="new-password"
                :disabled="isLoading"
                minlength="6"
                aria-describedby="password-hint"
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

            <div v-if="credentials.password" class="password-strength">
              <div class="strength-bar" aria-hidden="true">
                <div
                  class="strength-fill"
                  :style="{
                    width: `${((passwordStrength?.score ?? 0) / 5) * 100}%`,
                    backgroundColor: passwordStrength?.color ?? 'var(--border-secondary)'
                  }"
                ></div>
              </div>
              <small class="auth-hint">{{ passwordStrength?.label ?? '' }}</small>
            </div>
            <small v-if="capsLock" class="auth-hint auth-caps" role="status">{{ t('uxCapsLock') }}</small>
            <small id="password-hint" class="auth-hint" :class="{ 'is-error': passwordError }">{{ passwordError || t('min6Chars') }}</small>
          </div>

          <div class="auth-field">
            <label for="confirmPassword" class="auth-label">{{ t('confirmPassword') }}</label>
            <div class="auth-input-wrap">
              <input
                id="confirmPassword"
                ref="confirmInput"
                :aria-invalid="confirmError ? 'true' : undefined"
                :aria-describedby="confirmError ? 'confirm-error' : undefined"
                v-model="confirmPassword"
                :type="showConfirmPassword ? 'text' : 'password'"
                class="auth-input"
                :class="{ 'is-valid': confirmValid === true, 'is-invalid': confirmError }"
                :placeholder="t('confirmYourPassword')"
                required
                autocomplete="new-password"
                :disabled="isLoading"
              />
              <button
                type="button"
                class="auth-input-action"
                @click="toggleConfirmPasswordVisibility"
                :aria-label="showConfirmPassword ? t('hidePassword') : t('showPassword')"
              >
                <EyeOff v-if="showConfirmPassword" :size="18" aria-hidden="true" />
                <Eye v-else :size="18" aria-hidden="true" />
              </button>
            </div>
            <small v-if="confirmError" id="confirm-error" class="auth-hint is-error" role="alert">
              {{ confirmError }}
            </small>
          </div>

          <Transition name="fade">
            <div v-if="errorMessage" class="auth-error" role="alert">
              <WifiOff v-if="canRetry" :size="18" aria-hidden="true" />
              <AlertTriangle v-else :size="18" aria-hidden="true" />
              <span class="auth-error-body">
                <span>{{ errorMessage }}</span>
                <button v-if="canRetry" type="button" class="auth-retry" @click="handleSignUp">{{ t('retry') }}</button>
              </span>
            </div>
          </Transition>

          <Transition name="fade">
            <div v-if="successMessage" class="auth-success" role="status">
              <CheckCircle2 :size="18" aria-hidden="true" />
              <span>{{ successMessage }}</span>
            </div>
          </Transition>

          <button type="submit" class="auth-submit" :disabled="isLoading || !!successMessage">
            <span v-if="isLoading" class="auth-spinner" aria-hidden="true"></span>
            <UserPlus v-else :size="18" aria-hidden="true" />
            {{ isLoading ? t('creatingAccount') : t('createAccount') }}
          </button>

          <p v-if="slow" class="auth-hint" role="status">{{ t('pageSlowServer') }}</p>
          <p v-else class="auth-hint">{{ t('accountHint') }}</p>
        </form>

        <footer class="auth-footer">
          <router-link to="/login">{{ t('alreadyHaveAccount') }} <strong>{{ t('loginNow') }}</strong></router-link>
          <router-link to="/" class="auth-back"><ArrowLeft :size="16" aria-hidden="true" />{{ t('backToMap') }}</router-link>
        </footer>
      </div>
    </div>
  </main>
</template>

<script setup lang="ts">
import { AlertTriangle, ArrowLeft, BusFront, Check, CheckCircle2, Eye, EyeOff, UserPlus, WifiOff, X } from 'lucide-vue-next'
import '@/assets/auth.css'
import { ref, computed, reactive, watch } from 'vue'
import { useRouter } from 'vue-router'
import { authService } from '@/services/adminService'
import AuthAside from '@/components/page/AuthAside.vue'
import { useLanguage } from '@/composables/useLanguage'
import { useSlowHint } from '@/composables/useSlowHint'
import { useCapsLock } from '@/composables/useCapsLock'
import { apiErrorKind, apiErrorMessageKey } from '@/utils/apiErrors'

const router = useRouter()
const { t } = useLanguage()

const credentials = ref({
  username: '',
  password: ''
})

const confirmPassword = ref('')
const isLoading = ref(false)
const errorMessage = ref('')
const successMessage = ref('')
const showPassword = ref(false)
const showConfirmPassword = ref(false)
const canRetry = ref(false)
const usernameTaken = ref('')
const touched = reactive({ username: false, password: false, confirm: false })
const usernameInput = ref<HTMLInputElement | null>(null)
const passwordInput = ref<HTMLInputElement | null>(null)
const confirmInput = ref<HTMLInputElement | null>(null)
const slow = useSlowHint(() => isLoading.value)
const { capsLock, watchCapsLock } = useCapsLock()

const usernameError = computed(() => {
  const name = credentials.value.username
  if (name && name === usernameTaken.value) return t('pageUsernameTaken')
  if (!touched.username) return ''
  if (!name) return t('pageUsernameRequired')
  return name.length < 3 ? t('min3Chars') : ''
})

const passwordError = computed(() => {
  if (!touched.password) return ''
  const password = credentials.value.password
  if (!password) return t('pagePasswordRequired')
  return password.length < 6 ? t('min6Chars') : ''
})

const confirmError = computed(() => {
  if (confirmPassword.value) return isPasswordMatch.value ? '' : t('passwordsDoNotMatch')
  return touched.confirm ? t('pageConfirmRequired') : ''
})

// Live validation states
const usernameValid = ref<boolean | null>(null)
const passwordValid = ref<boolean | null>(null)
const confirmValid = ref<boolean | null>(null)

// Password strength calculation
const passwordStrength = computed(() => {
  const password = credentials.value.password
  if (!password) return { score: 0, label: '', color: '' }
  
  let score = 0
  if (password.length >= 6) score++
  if (password.length >= 10) score++
  if (/[a-z]/.test(password) && /[A-Z]/.test(password)) score++
  if (/\d/.test(password)) score++
  if (/[^a-zA-Z\d]/.test(password)) score++
  
  const levels = [
    { score: 0, label: '', color: '' },
    { score: 1, label: t('veryWeak'), color: 'var(--color-danger)' },
    { score: 2, label: t('weak'), color: '#ed8936' },
    { score: 3, label: t('medium'), color: '#ecc94b' },
    { score: 4, label: t('good'), color: 'var(--color-success)' },
    { score: 5, label: t('excellent'), color: '#38a169' }
  ]
  
  return levels[score]
})

const isPasswordMatch = computed(() => {
  if (!confirmPassword.value) return true
  return credentials.value.password === confirmPassword.value
})

// Live validation watchers
watch(() => credentials.value.username, (newVal) => {
  if (!newVal) {
    usernameValid.value = null
    return
  }
  usernameValid.value = newVal.length >= 3
})

watch(() => credentials.value.password, (newVal) => {
  if (!newVal) {
    passwordValid.value = null
    return
  }
  passwordValid.value = newVal.length >= 6
})

watch(confirmPassword, (newVal) => {
  if (!newVal) {
    confirmValid.value = null
    return
  }
  confirmValid.value = newVal === credentials.value.password
})

const handleSignUp = async () => {
  if (isLoading.value) return
  errorMessage.value = ''
  successMessage.value = ''
  canRetry.value = false

  // Validare în câmpuri; focusul sare la prima problemă
  touched.username = true
  touched.password = true
  touched.confirm = true
  if (usernameError.value) return usernameInput.value?.focus()
  if (passwordError.value) return passwordInput.value?.focus()
  if (!confirmPassword.value || confirmError.value) return confirmInput.value?.focus()

  isLoading.value = true

  try {
    await authService.register(credentials.value)
    successMessage.value = t('accountCreatedRedirect')

    // Auto-login după înregistrare
    setTimeout(async () => {
      try {
        const response = await authService.login(credentials.value)
        
        // Salvează token și user info
        localStorage.setItem('token', response.token)
        localStorage.setItem('user', JSON.stringify({
          username: response.username,
          role: response.role
        }))
        window.location.href = '/'
      } catch (error) {
        console.error('❌ Auto-login error:', error)
        // Dacă auto-login eșuează, redirecționează la login
        await router.push('/login')
      }
    }, 1500)
    
  } catch (error: any) {
    console.error('❌ Registration error:', error)
    const key = apiErrorMessageKey(error)
    const serverMessage: string = error?.response?.data?.message ?? ''
    canRetry.value = key !== null && apiErrorKind(error) !== 'rateLimit'
    if (key) {
      errorMessage.value = t(key)
    } else if (/există deja/i.test(serverMessage)) {
      usernameTaken.value = credentials.value.username
      usernameInput.value?.focus()
    } else {
      errorMessage.value = serverMessage || t('signupGenericError')
    }
  } finally {
    isLoading.value = false
  }
}

const togglePasswordVisibility = () => {
  showPassword.value = !showPassword.value
}

const toggleConfirmPasswordVisibility = () => {
  showConfirmPassword.value = !showConfirmPassword.value
}
</script>

<style scoped>
.password-strength {
  display: flex;
  align-items: center;
  gap: 10px;
}

.strength-bar {
  flex: 1;
  height: 6px;
  border-radius: 3px;
  background: var(--bg-tertiary);
  overflow: hidden;
}

.strength-fill {
  height: 100%;
  border-radius: 3px;
  transition: width 0.2s ease;
}

.fade-enter-active,
.fade-leave-active {
  transition: opacity 0.2s ease;
}

.fade-enter-from,
.fade-leave-to {
  opacity: 0;
}
</style>
