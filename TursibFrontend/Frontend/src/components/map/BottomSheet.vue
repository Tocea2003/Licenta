<script setup lang="ts">
import { computed, ref, useTemplateRef } from 'vue'
import { useLanguage } from '@/composables/useLanguage'
import { cycleSnap, sheetHeights, snapAfterDrag, stepSnap, type SheetSnap } from '@/utils/sheetSnap'

const props = defineProps<{
  snap: SheetSnap
  label: string
  expandLabel: string
  collapseLabel: string
}>()

const emit = defineEmits<{ 'update:snap': [snap: SheetSnap] }>()

const { t } = useLanguage()
const sheet = useTemplateRef<HTMLElement>('sheet')

/** Sub atâția pixeli gestul e o apăsare, nu o tragere. */
const DRAG_THRESHOLD = 6

const dragHeight = ref<number | null>(null)
let start: { y: number; height: number } | null = null
let last = { y: 0, t: 0 }
let velocity = 0
let dragged = false

const heights = () => {
  const bottom = sheet.value?.getBoundingClientRect().bottom ?? 0
  return sheetHeights(bottom > 0 ? bottom : window.innerHeight - 76)
}

const setSnap = (snap: SheetSnap) => {
  if (snap !== props.snap) emit('update:snap', snap)
}

function onPointerDown(event: PointerEvent) {
  if (event.button !== 0) return
  start = { y: event.clientY, height: sheet.value?.offsetHeight || heights()[props.snap] }
  last = { y: event.clientY, t: event.timeStamp }
  velocity = 0
  dragged = false
}

function onPointerMove(event: PointerEvent) {
  if (!start) return
  const delta = start.y - event.clientY
  if (dragHeight.value === null) {
    if (Math.abs(delta) < DRAG_THRESHOLD) return
    // Captura vine abia acum, ca o simplă apăsare să ajungă la butonul de pe mâner
    ;(event.currentTarget as HTMLElement).setPointerCapture?.(event.pointerId)
    dragged = true
  }
  velocity = (last.y - event.clientY) / Math.max(1, event.timeStamp - last.t)
  last = { y: event.clientY, t: event.timeStamp }
  const limits = heights()
  dragHeight.value = Math.min(limits.full, Math.max(limits.collapsed, start.height + delta))
}

function onPointerUp() {
  if (dragHeight.value !== null) setSnap(snapAfterDrag(dragHeight.value, velocity, heights()))
  dragHeight.value = null
  start = null
}

function onHandleClick() {
  if (dragged) {
    dragged = false
    return
  }
  setSnap(cycleSnap(props.snap))
}

function onKeydown(event: KeyboardEvent) {
  const next: Partial<Record<string, SheetSnap>> = {
    ArrowUp: stepSnap(props.snap, 1),
    ArrowDown: stepSnap(props.snap, -1),
    Home: 'full',
    End: 'collapsed',
    Escape: 'collapsed',
  }
  const snap = next[event.key]
  if (!snap) return
  event.preventDefault()
  setSnap(snap)
}

const dragging = computed(() => dragHeight.value !== null)
const bodyHidden = computed(() => props.snap === 'collapsed' && !dragging.value)
const handleLabel = computed(() => (props.snap === 'full' ? props.collapseLabel : props.expandLabel))
</script>

<template>
  <section
    ref="sheet"
    class="bottom-sheet"
    :class="[`bottom-sheet--${snap}`, { 'bottom-sheet--dragging': dragging }]"
    :style="dragHeight === null ? undefined : { height: `${dragHeight}px` }"
    :aria-label="label"
  >
    <div v-if="$slots.floating && snap !== 'full'" class="bottom-sheet__floating">
      <slot name="floating" />
    </div>

    <div
      class="bottom-sheet__head"
      @pointerdown="onPointerDown"
      @pointermove="onPointerMove"
      @pointerup="onPointerUp"
      @pointercancel="onPointerUp"
    >
      <button
        type="button"
        class="bottom-sheet__handle"
        :aria-label="handleLabel"
        :aria-expanded="snap !== 'collapsed'"
        :title="t('homeSheetDragHint')"
        @click="onHandleClick"
        @keydown="onKeydown"
      >
        <span aria-hidden="true"></span>
      </button>
      <slot name="header" />
    </div>

    <div class="bottom-sheet__body" :class="{ 'bottom-sheet__body--hidden': bodyHidden }" :inert="bodyHidden">
      <slot />
    </div>

    <slot name="footer" />
  </section>
</template>

<style scoped>
.bottom-sheet {
  --sheet-bottom: max(var(--nav-height), calc(59px + env(safe-area-inset-bottom, 0px)));
  --sheet-full: calc(100dvh - var(--sheet-bottom) - 76px - env(safe-area-inset-top, 0px));
  position: fixed;
  left: 0;
  right: 0;
  bottom: var(--sheet-bottom);
  z-index: 1050;
  display: flex;
  flex-direction: column;
  border-radius: 22px 22px 0 0;
  background: var(--bg-primary);
  color: var(--text-primary);
  box-shadow: 0 -6px 24px rgba(22, 24, 29, 0.14);
  font-family: var(--font-sans);
  font-variant-numeric: tabular-nums;
  transition: height 0.25s var(--ease-standard);
}

.bottom-sheet--collapsed { height: 96px; }
.bottom-sheet--half { height: min(340px, var(--sheet-full)); }
.bottom-sheet--full { height: var(--sheet-full); }
.bottom-sheet--dragging { transition: none; }

.bottom-sheet__floating {
  position: absolute;
  right: 16px;
  bottom: calc(100% + 8px);
}

.bottom-sheet__head {
  flex-shrink: 0;
  touch-action: none;
  cursor: grab;
  user-select: none;
}
.bottom-sheet--dragging .bottom-sheet__head { cursor: grabbing; }

.bottom-sheet__handle {
  position: relative;
  display: flex;
  justify-content: center;
  width: 100%;
  padding: 10px 0 4px;
  border: none;
  background: none;
  cursor: inherit;
}
/* Ținta de atingere are 44px, deși mânerul e subțire */
.bottom-sheet__handle::after {
  content: '';
  position: absolute;
  left: 50%;
  top: -8px;
  width: 120px;
  height: 44px;
  transform: translateX(-50%);
}
.bottom-sheet__handle span {
  width: 40px;
  height: 5px;
  border-radius: 3px;
  background: var(--border-primary);
}
.bottom-sheet__handle:focus-visible { outline: none; }
.bottom-sheet__handle:focus-visible span { box-shadow: var(--ring-focus); background: var(--accent-primary); }

.bottom-sheet__body {
  flex: 1;
  min-height: 0;
  overflow-y: auto;
  overscroll-behavior: contain;
}
.bottom-sheet__body--hidden { visibility: hidden; }
</style>
