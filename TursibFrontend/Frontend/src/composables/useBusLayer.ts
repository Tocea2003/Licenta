// Autobuzele live ca markeri Leaflet imperativi. La o poziție nouă chemăm doar setLatLng,
// iar tranziția CSS face glisarea; iconița se reconstruiește numai când se schimbă ceva vizibil,
// altfel setIcon ar înlocui elementul DOM și ar întrerupe animația.

import { onScopeDispose, watch, type Ref } from 'vue'
import L from 'leaflet'
import type { BusLocation } from '@/types/bus'
import { remainingEta } from '@/utils/busCard'
import { escapeHtml } from '@/utils/busPopup'
import { isStaleBus } from '@/utils/liveBuses'
import { DELAYED_AFTER_SECONDS } from '@/utils/mapStatus'

export type BusMarkerState = 'normal' | 'highlighted' | 'dimmed' | 'selected'

export interface BusLayerOptions {
  map: () => L.Map | undefined
  /** autobuzele care primesc marker */
  buses: Ref<BusLocation[]>
  selectedRouteId: () => number | null
  selectedId: Ref<string | null>
  routeColors: Ref<Record<number, string>>
  /** ceasul după care o poziție devine întârziată */
  now: Ref<number>
  /** cât timp harta arată o călătorie sau variante, autobuzele dispar */
  showMultimodal: () => boolean
  showTransfer: () => boolean
  showAlternatives: () => boolean
  onSelect: (id: string) => void
  /** Enter pe marker; fără el se folosește onSelect */
  onKeyboardSelect?: (id: string) => void
  /** autobuzele tocmai au fost ascunse */
  onHidden: () => void
  t: (key: string, fallback?: string, params?: Record<string, string | number>) => string
}

function busIcon(bus: BusLocation, state: BusMarkerState, color: string, delayed: boolean): L.DivIcon {
  const label = bus.routeNumber || String(bus.routeId)
  const heading = typeof bus.heading === 'number' ? Math.round(bus.heading / 10) * 10 : null
  const arrow = heading === null ? '' :
    `<svg class="bus-pin__arrow" viewBox="0 0 24 24" aria-hidden="true" style="transform:rotate(${heading}deg)"><path d="M12 3l7 18-7-4-7 4z"/></svg>`
  return L.divIcon({
    className: `bus-marker-animated bus-marker--${state}${delayed ? ' bus-marker--delayed' : ''}`,
    html: `<div class="bus-pin" style="--line:${color}">${arrow}<span>${escapeHtml(label)}</span></div>`,
    iconSize: [0, 0],
    iconAnchor: [0, 0]
  })
}

export function useBusLayer(options: BusLayerOptions) {
  const { t } = options
  const group = L.layerGroup()
  const markers = new Map<string, L.Marker>()
  const signatures = new Map<string, string>()
  let attached = false

  /** Eticheta „Sosește în … în N min” lângă autobuzul ales, doar cu un ETA real și proaspăt. */
  function syncTip(marker: L.Marker, bus: BusLocation | null) {
    const eta = bus ? remainingEta(bus, Date.now()) : null
    if (!bus || !eta) {
      marker.unbindTooltip()
      return
    }
    const text = escapeHtml(t('liveArrivesAt', '', { stop: bus.nextStationName!, eta }))
    if (marker.getTooltip()) marker.setTooltipContent(text)
    else marker.bindTooltip(text, { permanent: true, direction: 'top', offset: [0, -18], className: 'bus-tip', opacity: 1 })
  }

  /** Pune stratul la loc dacă nu e pe hartă și nu arătăm o călătorie. */
  function ensureAttached() {
    const map = options.map()
    if (!map || attached || options.showMultimodal() || options.showTransfer() || options.showAlternatives()) return
    group.addTo(map)
    attached = true
  }

  function render() {
    if (!options.map()) return
    ensureAttached()

    const currentIds = new Set<string>()
    const activeRouteId = options.selectedRouteId()

    for (const bus of options.buses.value) {
      currentIds.add(bus.id)
      const isOnSelectedRoute = activeRouteId != null && bus.routeId === activeRouteId
      const isSelected = bus.id === options.selectedId.value
      const state: BusMarkerState = isSelected ? 'selected' : isOnSelectedRoute ? 'highlighted' : activeRouteId != null ? 'dimmed' : 'normal'
      const color = options.routeColors.value[bus.routeId] || '#5f6672'
      const delayed = isStaleBus(bus, options.now.value, DELAYED_AFTER_SECONDS)
      const signature = `${state}|${color}|${bus.routeNumber}|${delayed}|${typeof bus.heading === 'number' ? Math.round(bus.heading / 10) : '-'}`
      let marker = markers.get(bus.id)
      const zIndexOffset = isSelected ? 2000 : isOnSelectedRoute ? 1000 : 0

      if (marker) {
        marker.setLatLng([bus.latitude, bus.longitude])
        if (signatures.get(bus.id) !== signature) {
          marker.setIcon(busIcon(bus, state, color, delayed))
          marker.setZIndexOffset(zIndexOffset)
          signatures.set(bus.id, signature)
        }
      } else {
        marker = L.marker([bus.latitude, bus.longitude], {
          icon: busIcon(bus, state, color, delayed),
          zIndexOffset,
          keyboard: true,
          title: `${t('busLine')} ${bus.routeNumber || bus.routeId}`
        })
        const id = bus.id
        marker.on('click', () => options.onSelect(id))
        marker.on('keypress', event => {
          if ((event as L.LeafletKeyboardEvent).originalEvent.key === 'Enter') (options.onKeyboardSelect ?? options.onSelect)(id)
        })
        marker.addTo(group)
        markers.set(bus.id, marker)
        signatures.set(bus.id, signature)
      }
      syncTip(marker, isSelected ? bus : null)
    }

    for (const [id, marker] of markers) {
      if (currentIds.has(id)) continue
      marker.remove()
      markers.delete(id)
      signatures.delete(id)
    }
  }

  watch(options.buses, render, { deep: true })
  watch(options.selectedRouteId, render)
  watch(options.selectedId, render)
  // Vârsta pozițiilor se schimbă și fără evenimente noi; culorile liniilor pot sosi mai târziu
  watch(options.now, render)
  watch(options.routeColors, render)

  watch([options.showMultimodal, options.showTransfer, options.showAlternatives], ([multi, transfer, alternatives]) => {
    const map = options.map()
    if (!map) return
    if (multi || transfer || alternatives) {
      options.onHidden()
      group.removeFrom(map)
      attached = false
    } else {
      group.addTo(map)
      attached = true
      render()
    }
  })

  onScopeDispose(() => {
    markers.forEach(marker => marker.remove())
    markers.clear()
    group.clearLayers()
  })

  return { ensureAttached }
}
