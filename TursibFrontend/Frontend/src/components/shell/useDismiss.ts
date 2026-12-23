import { onMounted, onUnmounted, type Ref } from 'vue'

/**
 * Închide un meniu la click în afară, la Escape sau când focusul pleacă din el.
 * `pointerdown` în faza de captură: Leaflet oprește propagarea click-urilor de pe hartă.
 */
export function useDismiss(
  root: Readonly<Ref<HTMLElement | null>>,
  open: Ref<boolean>,
  trigger?: Readonly<Ref<HTMLElement | null>>
) {
  const inside = (target: EventTarget | null) => !!root.value?.contains(target as Node)

  const onPointerDown = (event: Event) => {
    if (open.value && !inside(event.target)) open.value = false
  }
  const onKeydown = (event: KeyboardEvent) => {
    if (event.key !== 'Escape' || !open.value) return
    // Escape închide doar meniul, nu și pagina din panou
    event.preventDefault()
    open.value = false
    trigger?.value?.focus()
  }
  // Safari nu dă focus butoanelor la click: închidem doar când focusul chiar ajunge altundeva
  const onFocusIn = (event: FocusEvent) => {
    if (open.value && !inside(event.target)) open.value = false
  }

  onMounted(() => {
    document.addEventListener('pointerdown', onPointerDown, true)
    document.addEventListener('keydown', onKeydown)
    document.addEventListener('focusin', onFocusIn)
  })
  onUnmounted(() => {
    document.removeEventListener('pointerdown', onPointerDown, true)
    document.removeEventListener('keydown', onKeydown)
    document.removeEventListener('focusin', onFocusIn)
  })
}
