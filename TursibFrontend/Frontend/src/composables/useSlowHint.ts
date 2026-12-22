import { onScopeDispose, ref, watch, type Ref } from 'vue'

/** Devine `true` când o operație durează mult (de ex. serverul gratuit pornește la rece). */
export function useSlowHint(active: () => boolean, delayMs = 6000): Ref<boolean> {
  const slow = ref(false)
  let timer: ReturnType<typeof setTimeout> | undefined

  watch(active, value => {
    clearTimeout(timer)
    slow.value = false
    if (value) timer = setTimeout(() => { slow.value = true }, delayMs)
  }, { immediate: true })

  onScopeDispose(() => clearTimeout(timer))
  return slow
}
