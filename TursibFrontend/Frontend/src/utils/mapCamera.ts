// Calcule pure pentru cameră și etichete: ce parte din hartă se vede și ce încape pe ea.

import { haversineKm, type GeoPoint } from '@/utils/geo'

/** Câți pixeli din fiecare margine a hărții sunt acoperiți de controale. */
export interface Insets {
  top: number
  right: number
  bottom: number
  left: number
}

export const NO_INSETS: Insets = { top: 0, right: 0, bottom: 0, left: 0 }

/** Cu cât trebuie mutat centrul hărții (px) ca un punct să ajungă în mijlocul porțiunii vizibile. */
export function centerShift(insets: Insets): { x: number; y: number } {
  return { x: (insets.right - insets.left) / 2, y: (insets.bottom - insets.top) / 2 }
}

export interface LabelCandidate {
  id: number
  /** poziția punctului pe ecran */
  x: number
  y: number
  text: string
  /** capăt de linie: are prioritate */
  important: boolean
}

export const LABEL_MIN_ZOOM = 13
export const ALL_LABELS_ZOOM = 15

const LABEL_HEIGHT = 24
const LABEL_GAP_X = 12
const CHAR_WIDTH = 7
const LABEL_PADDING = 18

/**
 * Ce etichete de stații încap fără să se suprapună: nimic sub zoom 13, doar capetele la 13–14,
 * apoi toate cele care au loc (capetele primele).
 */
export function visibleLabels(candidates: readonly LabelCandidate[], zoom: number): Set<number> {
  if (zoom < LABEL_MIN_ZOOM) return new Set()
  const eligible = zoom < ALL_LABELS_ZOOM ? candidates.filter(c => c.important) : [...candidates]
  eligible.sort((a, b) => Number(b.important) - Number(a.important))

  const placed: { left: number; right: number; top: number; bottom: number }[] = []
  const shown = new Set<number>()
  for (const c of eligible) {
    const box = {
      left: c.x + LABEL_GAP_X,
      right: c.x + LABEL_GAP_X + c.text.length * CHAR_WIDTH + LABEL_PADDING,
      top: c.y - LABEL_HEIGHT / 2,
      bottom: c.y + LABEL_HEIGHT / 2,
    }
    const overlaps = placed.some(p =>
      box.left < p.right && box.right > p.left && box.top < p.bottom && box.bottom > p.top)
    if (overlaps) continue
    placed.push(box)
    shown.add(c.id)
  }
  return shown
}

/**
 * Geometria GTFS e folosibilă pentru stațiile afișate doar dacă trece pe lângă toate
 * (altfel e altă variantă a liniei și desenul ar ocoli stații).
 */
export function shapeCoversStops(
  shape: readonly GeoPoint[],
  stops: readonly GeoPoint[],
  maxMetres = 150,
): boolean {
  if (shape.length < 2) return false
  const metresPerLat = 111_195
  return stops.every(stop => {
    const metresPerLon = metresPerLat * Math.cos((stop.latitude * Math.PI) / 180)
    for (let i = 1; i < shape.length; i++) {
      const a = shape[i - 1]!
      const b = shape[i]!
      const dx = (b.longitude - a.longitude) * metresPerLon
      const dy = (b.latitude - a.latitude) * metresPerLat
      const length = dx * dx + dy * dy
      const along = length === 0 ? 0 : Math.min(1, Math.max(0,
        ((stop.longitude - a.longitude) * metresPerLon * dx + (stop.latitude - a.latitude) * metresPerLat * dy) / length))
      const nearest = {
        latitude: a.latitude + (b.latitude - a.latitude) * along,
        longitude: a.longitude + (b.longitude - a.longitude) * along,
      }
      if (haversineKm(stop.latitude, stop.longitude, nearest.latitude, nearest.longitude) * 1000 <= maxMetres) return true
    }
    return false
  })
}
