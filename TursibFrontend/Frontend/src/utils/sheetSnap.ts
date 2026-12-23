// Pozițiile fixe ale panoului de jos.
export const SHEET_SNAPS = ['collapsed', 'half', 'full'] as const
export type SheetSnap = (typeof SHEET_SNAPS)[number]

export const SHEET_COLLAPSED_PX = 96
export const SHEET_HALF_PX = 340
/** Spațiul lăsat liber sus când panoul e deschis complet (bara de căutare). */
export const SHEET_TOP_GAP_PX = 76
/** Peste această viteză (px/ms) gestul mută panoul în direcția lui, oricât de scurt. */
export const FLICK_VELOCITY = 0.5

export function sheetHeights(available: number): Record<SheetSnap, number> {
  const full = Math.max(SHEET_COLLAPSED_PX, available - SHEET_TOP_GAP_PX)
  return { collapsed: SHEET_COLLAPSED_PX, half: Math.min(SHEET_HALF_PX, full), full }
}

/** Unde se oprește panoul după un gest: `velocity` pozitivă înseamnă în sus. */
export function snapAfterDrag(height: number, velocity: number, heights: Record<SheetSnap, number>): SheetSnap {
  if (velocity > FLICK_VELOCITY) return SHEET_SNAPS.find(snap => heights[snap] > height) ?? 'full'
  if (velocity < -FLICK_VELOCITY) return [...SHEET_SNAPS].reverse().find(snap => heights[snap] < height) ?? 'collapsed'
  return SHEET_SNAPS.reduce((best, snap) =>
    Math.abs(heights[snap] - height) < Math.abs(heights[best] - height) ? snap : best,
  )
}

export function stepSnap(snap: SheetSnap, direction: 1 | -1): SheetSnap {
  const index = Math.min(SHEET_SNAPS.length - 1, Math.max(0, SHEET_SNAPS.indexOf(snap) + direction))
  return SHEET_SNAPS[index] ?? snap
}

/** Butonul de pe mâner: mai mare cât se poate, apoi restrâns. */
export const cycleSnap = (snap: SheetSnap): SheetSnap => (snap === 'full' ? 'collapsed' : stepSnap(snap, 1))
