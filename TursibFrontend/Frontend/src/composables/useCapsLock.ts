import { ref } from 'vue'

/** Caps Lock, aflat din tastele apăsate în câmpul de parolă. */
export function useCapsLock() {
  const capsLock = ref(false)
  // autocompletarea trimite evenimente fără `getModifierState`
  const watchCapsLock = (event: Event) => {
    capsLock.value = (event as KeyboardEvent).getModifierState?.('CapsLock') ?? false
  }
  return { capsLock, watchCapsLock }
}
