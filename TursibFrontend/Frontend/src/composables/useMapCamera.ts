// Camera hărții: instanța Leaflet, centrarea (ținând cont de ce acoperă panourile de pe telefon)
// și încadrarea călătoriilor.

import { ref, shallowRef, type Ref, type ShallowRef } from 'vue'
import L from 'leaflet'
import type { LatLngTuple } from '@/utils/geo'
import { NO_INSETS, tripFitPadding, type Insets } from '@/utils/mapCamera'
import { aboveSheetShiftPx, PHONE_NAV_PX, PHONE_TOP_PX } from '@/utils/phoneLayout'
import { SHEET_COLLAPSED_PX, SHEET_HALF_PX, type SheetSnap } from '@/utils/sheetSnap'

/** Sibiu, Piața Mare. */
export const SIBIU: LatLngTuple = [45.797, 24.1523]

export interface MapCameraOptions {
  /** componenta <l-map> */
  component: Readonly<ShallowRef<{ leafletObject?: L.Map } | null>>
  isPhone: Ref<boolean>
  /** panoul „Lângă tine”: poziția lui, sau null dacă nu e afișat */
  sheet: () => SheetSnap | null
  /** cardul autobuzului ales, dacă există */
  card: () => HTMLElement | undefined
  /** harta urmează să fie mutată de noi */
  beforeMove: () => void
}

export function useMapCamera(options: MapCameraOptions) {
  /** instanța Leaflet, disponibilă după ce harta e gata */
  const leaflet = shallowRef<L.Map | null>(null)
  const center = ref<LatLngTuple>([...SIBIU])
  const zoom = ref(13)
  /** centrul porțiunii de hartă rămase vizibile */
  const viewCenter = ref({ lat: SIBIU[0], lon: SIBIU[1] })
  let pending: { center: LatLngTuple; zoom: number } | null = null

  const attached = () => options.component.value?.leafletObject

  // Harta vizibilă pe telefon e între filtre și panoul de jos
  function updateViewCenter() {
    const map = attached()
    if (!map) return
    const size = map.getSize()
    const offset = options.isPhone.value ? (PHONE_NAV_PX + SHEET_HALF_PX - PHONE_TOP_PX) / 2 : 0
    const point = map.containerPointToLatLng([size.x / 2, size.y / 2 - offset])
    viewCenter.value = { lat: point.lat, lon: point.lng }
  }

  /** De chemat când harta Leaflet e complet inițializată. */
  function onReady(map: L.Map) {
    // Conturul alb al traseelor stă într-un pane sub liniile colorate (overlayPane = 400)
    if (!map.getPane('casingPane')) {
      map.createPane('casingPane').style.zIndex = '390'
    }

    // Cât se schimbă zoom-ul, markerii nu își mai animă separat deplasarea
    const container = map.getContainer()
    map.on('zoomstart', () => container.classList.add('map-zooming'))
    // și la `moveend`: un zoom întrerupt nu mai emite `zoomend`
    map.on('zoomend moveend', () => requestAnimationFrame(() => container.classList.remove('map-zooming')))
    leaflet.value = map

    if (pending) {
      map.setView(pending.center, pending.zoom, { animate: false })
      pending = null
    }

    map.on('moveend', updateViewCenter)
    updateViewCenter()
  }

  /** Centrul de cerut hărții ca punctul să apară deasupra panoului, nu sub el. */
  function aboveSheet(lat: number, lon: number, atZoom: number): LatLngTuple {
    const map = attached()
    const sheet = options.sheet()
    if (!map || !sheet) return [lat, lon]
    const point = map.project([lat, lon], atZoom)
    point.y += aboveSheetShiftPx(sheet)
    const target = map.unproject(point, atZoom)
    return [target.lat, target.lng]
  }

  function centerMap(lat: number, lon: number, newZoom: number = 15) {
    options.beforeMove()
    const target = aboveSheet(lat, lon, newZoom)
    center.value = target
    zoom.value = newZoom

    const map = attached()
    if (map) {
      map.setView(target, newZoom, { animate: true })
      pending = null
    } else {
      pending = { center: target, zoom: newZoom }
    }
  }

  /** Încadrează o călătorie în porțiunea de hartă neacoperită de panoul cu pașii ei. */
  function fitTrip(points: LatLngTuple[]) {
    const map = leaflet.value
    if (!map) return
    const size = map.getSize()
    map.fitBounds(L.latLngBounds(points), tripFitPadding(size.x, size.y, options.isPhone.value))
  }

  /** Cât acoperă cardul (sus) și panoul cu bara de jos pe telefon. */
  function insets(): Insets {
    if (!options.isPhone.value) return NO_INSETS
    const card = options.card()?.getBoundingClientRect()
    const container = leaflet.value?.getContainer().getBoundingClientRect()
    return {
      ...NO_INSETS,
      top: card?.height && container ? card.bottom - container.top : PHONE_TOP_PX,
      bottom: PHONE_NAV_PX + (options.sheet() ? SHEET_COLLAPSED_PX : 0)
    }
  }

  const invalidateSize = () => { attached()?.invalidateSize() }

  return {
    leaflet, center, zoom, viewCenter,
    onReady, centerMap, fitTrip, insets, invalidateSize,
    zoomIn: () => attached()?.zoomIn(),
    zoomOut: () => attached()?.zoomOut()
  }
}
