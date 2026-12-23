// Traseul ales, desenat imperativ: contur, linia care se desenează animat, săgețile de sens,
// numele stațiilor la zoom potrivit și încadrarea lină a hărții.

import { nextTick, onScopeDispose, shallowRef, watch, type ShallowRef } from 'vue'
import L from 'leaflet'
import 'leaflet-polylinedecorator'
import apiService, { type Station } from '@/services/apiService'
import { fetchOsrmRoute } from '@/services/osrmService'
import { haversineKm, type LatLngTuple } from '@/utils/geo'
import { shapeCoversStops, visibleLabels } from '@/utils/mapCamera'
import { prefersReducedMotion } from '@/utils/motion'

export interface FitPadding {
  topLeft: [number, number]
  bottomRight: [number, number]
}

/**
 * Geometria liniei prin stațiile ei: shape-ul GTFS dacă trece pe la toate, altfel ruta OSRM,
 * iar în ultimă instanță segmente drepte.
 */
export async function loadRoutePath(routeId: number | null, stations: Station[]): Promise<LatLngTuple[]> {
  if (stations.length < 2) return []
  if (routeId != null) {
    try {
      const { points } = await apiService.getRouteShape(routeId)
      if (shapeCoversStops(points, stations)) {
        const path = points.map(p => [p.latitude, p.longitude] as LatLngTuple)
        // săgețile urmează ordinea stațiilor, deci întoarcem un shape desenat invers
        const start = points[0]!
        const toFirst = haversineKm(start.latitude, start.longitude, stations[0]!.latitude, stations[0]!.longitude)
        const last = stations[stations.length - 1]!
        const toLast = haversineKm(start.latitude, start.longitude, last.latitude, last.longitude)
        return toLast < toFirst ? path.reverse() : path
      }
    } catch {
      // fără shape: OSRM mai jos
    }
  }
  const route = await fetchOsrmRoute('driving', stations.map(s => ({ lat: s.latitude, lon: s.longitude })))
  return route?.path ?? stations.map(s => [s.latitude, s.longitude] as LatLngTuple)
}

export interface RouteLayerOptions {
  map: ShallowRef<L.Map | null>
  stations: () => Station[]
  routeId: () => number | null
  color: () => string
  /** fals cât timp harta arată un plan de călătorie */
  visible: () => boolean
  padding: () => FitPadding
  /** harta urmează să fie mutată de noi */
  beforeFit: () => void
}

export function useRouteLayer(options: RouteLayerOptions) {
  const path = shallowRef<LatLngTuple[]>([])
  const lines = L.layerGroup()
  const labels = L.layerGroup()
  /** etichetele de pe hartă: la mutarea hărții le păstrăm pe cele rămase, ca să nu clipească */
  const labelMarkers = new Map<string, L.Marker>()
  let arrows: L.Layer | null = null
  let drawn: LatLngTuple[] | null = null
  let request = 0

  function fit(points: LatLngTuple[]) {
    const map = options.map.value
    if (!map || !options.visible() || points.length < 2) return
    options.beforeFit()
    const { topLeft, bottomRight } = options.padding()
    // pe hărți joase marginile se micșorează, altfel nu mai rămâne loc pentru linie
    const scale = Math.min(1, (map.getSize().y * 0.6) / (topLeft[1] + bottomRight[1]))
    const fitOptions = {
      paddingTopLeft: [topLeft[0], topLeft[1] * scale] as [number, number],
      paddingBottomRight: [bottomRight[0], bottomRight[1] * scale] as [number, number],
      maxZoom: 16
    }
    if (prefersReducedMotion()) map.fitBounds(points, { ...fitOptions, animate: false })
    // lista de puncte, nu un LatLngBounds: harta lui vue-leaflet poate folosi altă copie de Leaflet
    else map.flyToBounds(points, { ...fitOptions, duration: 0.8 })
  }

  const stationPoints = () => options.stations().map(s => [s.latitude, s.longitude] as LatLngTuple)

  function removeArrows() {
    arrows?.remove()
    arrows = null
  }

  function addArrows(line: L.Polyline, color: string) {
    const map = options.map.value
    if (!map || !lines.hasLayer(line)) return
    removeArrows()
    const extended = L as any
    arrows = extended.polylineDecorator(line, {
      patterns: [{
        offset: '10%',
        repeat: 100,
        symbol: extended.Symbol.arrowHead({
          pixelSize: 12,
          polygon: false,
          pathOptions: { stroke: true, color, weight: 3, opacity: 0.9, interactive: false }
        })
      }]
    }) as L.Layer
    arrows.addTo(map)
  }

  function renderLine() {
    const map = options.map.value
    lines.clearLayers()
    removeArrows()
    if (!map || !options.visible() || path.value.length < 2) return
    if (!map.getPane('casingPane')) map.createPane('casingPane').style.zIndex = '390'
    lines.addTo(map)

    // Animația rulează o singură dată pentru fiecare geometrie, nu la schimbarea culorii
    const animate = drawn !== path.value && !prefersReducedMotion()
    drawn = path.value
    const color = options.color()
    const common: L.PolylineOptions = {
      noClip: true,
      interactive: false,
      className: animate ? 'route-draw' : ''
    }
    const casing = L.polyline(path.value, { ...common, color: '#ffffff', weight: 9, opacity: 0.95, pane: 'casingPane' })
    const line = L.polyline(path.value, { ...common, color, weight: 5, opacity: 1 })
    casing.addTo(lines)
    line.addTo(lines)

    if (!animate) {
      addArrows(line, color)
      return
    }
    for (const layer of [casing, line]) {
      const element = layer.getElement()
      // pathLength=1 face liniuța independentă de zoom
      element?.setAttribute('pathLength', '1')
      element?.addEventListener('animationend', () => {
        element.classList.remove('route-draw')
        element.removeAttribute('pathLength')
        if (layer === line) addArrows(line, color)
      }, { once: true })
    }
  }

  function renderLabels() {
    const map = options.map.value
    const stations = options.stations()
    if (!map || !options.visible() || stations.length === 0) {
      labels.clearLayers()
      labelMarkers.clear()
      return
    }
    labels.addTo(map)
    const bounds = map.getBounds().pad(0.05)
    const candidates = stations
      .map((station, index) => ({ station, important: index === 0 || index === stations.length - 1 }))
      .filter(({ station }) => bounds.contains([station.latitude, station.longitude]))
      .map(({ station, important }) => {
        const point = map.latLngToContainerPoint([station.latitude, station.longitude])
        return { id: station.id, x: point.x, y: point.y, text: station.name, important, station }
      })
    const shown = visibleLabels(candidates, map.getZoom())
    const keep = new Set<string>()
    for (const { id, station, important } of candidates) {
      if (!shown.has(id)) continue
      const key = `${id}|${important}`
      keep.add(key)
      if (labelMarkers.has(key)) continue
      const name = document.createElement('span')
      name.className = `stop-label${important ? ' stop-label--terminus' : ''}`
      name.textContent = station.name
      const marker = L.marker([station.latitude, station.longitude], {
        icon: L.divIcon({ className: 'map-divicon', html: name, iconSize: [0, 0], iconAnchor: [0, 0] }),
        interactive: false,
        keyboard: false,
        zIndexOffset: -100
      }).addTo(labels)
      labelMarkers.set(key, marker)
    }
    for (const [key, marker] of labelMarkers) {
      if (keep.has(key)) continue
      labels.removeLayer(marker)
      labelMarkers.delete(key)
    }
  }

  watch(options.stations, async stations => {
    const current = ++request
    // linia veche nu mai corespunde stațiilor și culorii noi, deci nu o lăsăm pe hartă
    path.value = []
    if (stations.length === 0) {
      renderLabels()
      return
    }
    // După ce s-au aplicat mutările cerute de părinte, încadrăm linia
    await nextTick()
    if (current !== request) return
    fit(stationPoints())
    renderLabels()
    const loaded = await loadRoutePath(options.routeId(), stations)
    if (current === request) path.value = loaded
  }, { immediate: true })

  watch(path, renderLine)
  watch(options.color, () => { if (path.value.length > 0) renderLine() })
  watch(options.visible, () => { renderLine(); renderLabels() })
  watch(options.map, (map, previous) => {
    previous?.off('zoomend moveend', renderLabels)
    if (!map) return
    map.on('zoomend moveend', renderLabels)
    fit(stationPoints())
    renderLine()
    renderLabels()
  })

  onScopeDispose(() => {
    request++
    options.map.value?.off('zoomend moveend', renderLabels)
    removeArrows()
    lines.remove()
    labels.remove()
  })

  return { path }
}
