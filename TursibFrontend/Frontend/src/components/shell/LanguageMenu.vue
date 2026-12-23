<script setup lang="ts">
import { ref, useTemplateRef } from 'vue'
import { Check } from 'lucide-vue-next'
import { useLanguage, type Language } from '@/composables/useLanguage'
import { useDismiss } from './useDismiss'
import './shell.css'

const { t, currentLanguage, setLanguage } = useLanguage()

const LANGUAGES: { code: Language; name: string }[] = [
  { code: 'ro', name: 'Română' },
  { code: 'en', name: 'English' },
  { code: 'de', name: 'Deutsch' }
]

const open = ref(false)
const root = useTemplateRef<HTMLElement>('root')
const trigger = useTemplateRef<HTMLButtonElement>('trigger')
useDismiss(root, open, trigger)

const choose = (code: Language) => {
  setLanguage(code)
  open.value = false
  trigger.value?.focus()
}
</script>

<template>
  <div ref="root" class="shell-popover shell-language">
    <button
      ref="trigger"
      type="button"
      class="shell-btn"
      :aria-label="`${t('language')}: ${currentLanguage.toUpperCase()}`"
      :aria-expanded="open"
      :title="t('language')"
      @click="open = !open"
    >
      {{ currentLanguage.toUpperCase() }}
    </button>

    <Transition name="shell-drop">
      <div v-if="open" class="shell-menu" role="group" :aria-label="t('language')">
        <button
          v-for="language in LANGUAGES"
          :key="language.code"
          type="button"
          class="shell-menu__item"
          :lang="language.code"
          :aria-pressed="currentLanguage === language.code"
          @click="choose(language.code)"
        >
          <span>{{ language.name }}</span>
          <Check v-if="currentLanguage === language.code" :size="18" class="shell-language__check" aria-hidden="true" />
        </button>
      </div>
    </Transition>
  </div>
</template>

<style scoped>
.shell-language .shell-menu { width: 180px; }
.shell-language__check { margin-left: auto; color: var(--accent-primary); }
</style>
