// Stratul „autobuze după orar”: oprit implicit, încarcă rețeaua zilei doar la cerere și mută
// insigne goale (vizibil diferite de cele live) pe geometria curselor. NU sunt poziții live.

import { onScopeDispose, ref, watch, type ShallowRef } from 'vue'
import L from 'leaflet'
import { escapeHtml } from '@/utils/busPopup'
import { formatClock } from '@/utils/marey'
import { prefersReducedMotion } from '@/utils/motion'
import {
  bucharestClock,
  prepareNetwork,
  shiftDate,
  timetableVehicles,
  type NetworkDto,
  type PreparedNetwork,
  type TimetableVehicle,
} from '@/utils/timetablePositions'

const API_URL = import.meta.env.VITE_API_URL || 'http://localhost:5022/api'

/** Serverul gratuit poate porni greu. */
const FETCH_TIMEOUT_MS = 90_000
const TICK_MS = 1000
const REDUCED_TICK_MS = 10_000
/** Până la această oră locală mai pot circula curse ale zilei de ieri. */
const YESTERDAY_UNTIL_SEC = 4 * 3600
/** Cât stă mesajul „indisponibil” înainte să dispară cu tot cu opțiunea. */
const FAILURE_MESSAGE_MS = 8000
/** Cât așteptăm după o zi nouă care nu s-a putut încărca. */
const RELOAD_RETRY_MS = 60_000

/** `off` = oferit, `failed` = mesaj scurt, `gone` = nu mai oferim în această sesiune */
export type TimetableState = 'off' | 'loading' | 'on' | 'failed' | 'gone'

export interface TimetableOptions {
  map: ShallowRef<L.Map | null>
  color: (routeId: number) => string
  line: (routeId: number) => string
  /** filtrele de linii ale hărții */
  filter: (vehicles: TimetableVehicle[]) => TimetableVehicle[]
  selectedRouteId: () => number | null
  /** harta arată un plan de călătorie, deci fără autobuze */
  hidden: () => boolean
  t: (key: string, fallback?: string, params?: Record<string, string | number>) => string
}

/** Null = în ziua aceea nu circulă nimic (404); orice altă problemă e o eroare. */
async function fetchNetwork(date: string, signal: AbortSignal): Promise<PreparedNetwork | null> {
  const response = await fetch(`${API_URL}/twin/network?date=${date}`, { signal })
  if (response.status === 404) return null
  if (!response.ok) throw new Error(`HTTP ${response.status}`)
  return prepareNetwork(await response.json() as NetworkDto)
}

export function useTimetableBuses(options: TimetableOptions) {
  const state = ref<TimetableState>('off')
  /** câte curse sunt în desfășurare acum (null înainte de prima desenare) */
  const running = ref<number | null>(null)

  const layer = L.layerGroup()
  const markers = new Map<string, { marker: L.Marker; signature: string }>()
  const vehiclesById = new Map<string, TimetableVehicle>()
  let networks: PreparedNetwork[] = []
  /** data locală pentru care am încărcat rețeaua */
  let loadedFor = ''
  let reloading = false
  let retryAt = 0
  let controller: AbortController | null = null
  let timer: ReturnType<typeof setInterval> | null = null
  let failureTimer: ReturnType<typeof setTimeout> | null = null

  function popupHtml(vehicle: TimetableVehicle): string {
    const { t } = options
    return `<div class="ghost-popup">
      <strong class="ghost-popup__badge">${escapeHtml(t('liveTimetableBadge'))}</strong>
      <div class="ghost-popup__head">
        <span class="line-pill line-pill--lg" style="background:${escapeHtml(options.color(vehicle.routeId))}">${escapeHtml(options.line(vehicle.routeId))}</span>
        <span>${escapeHtml(t('mapTowards', '', { name: vehicle.destination }))}</span>
      </div>
      <p>${escapeHtml(t('liveTimetableNext', '', { stop: vehicle.nextStopName, time: formatClock(vehicle.nextStopSec) }))}</p>
      <p class="ghost-popup__note">${escapeHtml(t('liveTimetableNotLive'))}</p>
    </div>`
  }

  function icon(vehicle: TimetableVehicle, dimmed: boolean, color: string, label: string): L.DivIcon {
    return L.divIcon({
      className: `ghost-marker${dimmed ? ' ghost-marker--dimmed' : ''}`,
      html: `<div class="ghost-pin" style="--line:${escapeHtml(color)}"><svg class="ghost-pin__arrow" viewBox="0 0 24 24" aria-hidden="true" style="transform:rotate(${Math.round(vehicle.heading / 10) * 10}deg)"><path d="M12 3l7 18-7-4-7 4z"/></svg><span>${escapeHtml(label)}</span></div>`,
      iconSize: [0, 0],
      iconAnchor: [0, 0]
    })
  }

  function clearMarkers() {
    layer.clearLayers()
    markers.clear()
    vehiclesById.clear()
  }

  function render() {
    const map = options.map.value
    if (!map || state.value !== 'on') return
    if (options.hidden()) {
      layer.remove()
      return
    }
    layer.addTo(map)

    const vehicles = options.filter(timetableVehicles(networks, Date.now()))
    running.value = vehicles.length
    const bounds = map.getBounds().pad(0.1)
    const selected = options.selectedRouteId()
    const seen = new Set<string>()

    for (const vehicle of vehicles) {
      // doar ce se vede (plus popup-ul deschis, care trebuie să-și urmeze autobuzul)
      const open = markers.get(vehicle.id)?.marker.isPopupOpen() ?? false
      if (!open && !bounds.contains([vehicle.latitude, vehicle.longitude])) continue
      seen.add(vehicle.id)
      vehiclesById.set(vehicle.id, vehicle)

      const dimmed = selected != null && vehicle.routeId !== selected
      const color = options.color(vehicle.routeId)
      const label = options.line(vehicle.routeId)
      const signature = `${dimmed}|${color}|${label}|${Math.round(vehicle.heading / 10)}`
      const existing = markers.get(vehicle.id)
      if (existing) {
        existing.marker.setLatLng([vehicle.latitude, vehicle.longitude])
        if (existing.signature !== signature) {
          existing.marker.setIcon(icon(vehicle, dimmed, color, label))
          existing.signature = signature
        }
        if (open) existing.marker.getPopup()?.setContent(popupHtml(vehicle))
      } else {
        const marker = L.marker([vehicle.latitude, vehicle.longitude], {
          icon: icon(vehicle, dimmed, color, label),
          title: `${options.t('busLine')} ${label} · ${options.t('liveTimetableBadge')}`,
          zIndexOffset: -50
        })
        marker.bindPopup(() => popupHtml(vehiclesById.get(vehicle.id) ?? vehicle), {
          offset: [0, -12],
          minWidth: 220,
          maxWidth: 280,
          autoPanPaddingTopLeft: [16, window.innerWidth < 768 ? 130 : 84],
          autoPanPaddingBottomRight: [72, 96]
        })
        // După prima poziționare nu mai mutăm harta la fiecare actualizare
        marker.on('popupopen', () => { marker.getPopup()!.options.autoPan = false })
        marker.on('popupclose', () => {
          const popup = marker.getPopup()
          if (popup) popup.options.autoPan = true
        })
        marker.addTo(layer)
        markers.set(vehicle.id, { marker, signature })
      }
    }

    for (const [id, { marker }] of markers) {
      if (seen.has(id)) continue
      marker.remove()
      markers.delete(id)
      vehiclesById.delete(id)
    }
  }

  function stopTimer() {
    if (timer) clearInterval(timer)
    timer = null
  }

  function startTimer() {
    stopTimer()
    if (document.hidden) return
    timer = setInterval(tick, prefersReducedMotion() ? REDUCED_TICK_MS : TICK_MS)
  }

  async function load(signal: AbortSignal): Promise<{ date: string; networks: PreparedNetwork[] }> {
    const { date, sec } = bucharestClock(Date.now())
    const wanted = sec < YESTERDAY_UNTIL_SEC ? [date, shiftDate(date, -1)] : [date]
    // o zi lipsă din cauza unei erori ar arăta „nicio cursă” deși nu știm: atunci eșuăm cu totul
    const results = await Promise.all(wanted.map(day => fetchNetwork(day, signal)))
    const loaded = results.filter(network => network !== null)
    if (loaded.length === 0) throw new Error('No timetable network')
    return { date, networks: loaded }
  }

  /** La schimbarea datei aducem rețeaua nouă; cea veche rămâne pentru cursele de după miezul nopții. */
  async function reloadForNewDay() {
    if (reloading || !controller) return
    reloading = true
    const current = controller
    try {
      const { date, networks: loaded } = await load(current.signal)
      if (controller !== current) return
      const known = new Set(loaded.map(n => n.serviceDate))
      networks = [...loaded, ...networks.filter(n => n.serviceDate === loadedFor && !known.has(n.serviceDate))]
      loadedFor = date
    } catch {
      // rămânem pe ce avem și reîncercăm peste un minut, nu la fiecare tick
      retryAt = Date.now() + RELOAD_RETRY_MS
    } finally {
      reloading = false
    }
  }

  function tick() {
    if (bucharestClock(Date.now()).date !== loadedFor && Date.now() >= retryAt) void reloadForNewDay()
    render()
  }

  function onVisibility() {
    if (state.value !== 'on') return
    if (document.hidden) stopTimer()
    else {
      tick()
      startTimer()
    }
  }

  async function enable() {
    if (state.value !== 'off') return
    state.value = 'loading'
    retryAt = 0
    const current = new AbortController()
    controller = current
    const timeout = setTimeout(() => current.abort(), FETCH_TIMEOUT_MS)
    try {
      const { date, networks: loaded } = await load(current.signal)
      if (controller !== current) return
      networks = loaded
      loadedFor = date
      state.value = 'on'
      document.addEventListener('visibilitychange', onVisibility)
      render()
      startTimer()
    } catch {
      if (controller !== current) return
      state.value = 'failed'
      failureTimer = setTimeout(() => { state.value = 'gone' }, FAILURE_MESSAGE_MS)
    } finally {
      clearTimeout(timeout)
    }
  }

  function disable() {
    if (state.value !== 'on' && state.value !== 'loading') return
    controller?.abort()
    controller = null
    stopTimer()
    document.removeEventListener('visibilitychange', onVisibility)
    clearMarkers()
    layer.remove()
    networks = []
    running.value = null
    state.value = 'off'
  }

  watch(options.map, (map, previous) => {
    previous?.off('moveend zoomend', render)
    map?.on('moveend zoomend', render)
    render()
  }, { immediate: true })
  watch([options.hidden, options.selectedRouteId], render)

  onScopeDispose(() => {
    disable()
    if (failureTimer) clearTimeout(failureTimer)
    options.map.value?.off('moveend zoomend', render)
  })

  return { state, running, enable, disable, render }
}
