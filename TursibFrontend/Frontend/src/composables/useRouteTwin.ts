import { onScopeDispose, readonly, ref, watch, type Ref } from 'vue'
import type { HubConnection } from '@microsoft/signalr'
import type { BunchingEvent, HoldAdvice, TwinVehicle } from '@/types/dispatch'
import { normalizeAdvice, normalizeEpisode, normalizeTwinVehicles } from '@/utils/dispatchLive'
import { liveHubUrl, signalrEnabled } from '@/utils/liveSource'

const API_URL = import.meta.env.VITE_API_URL || 'http://localhost:5022/api'

/** Reîncercarea hub-ului după închidere/eșec: 60 s, apoi dublat până la 5 min (ca în stores/liveBuses). */
export const TWIN_RETRY_INITIAL_MS = 60_000
export const TWIN_RETRY_MAX_MS = 5 * 60_000

/**
 * - `off`: fără hub (nepornit, absent sau închis); datele vin doar din polling;
 * - `connecting`: prima conectare sau abonarea la ruta nouă;
 * - `live`: abonat la ruta selectată;
 * - `reconnecting`: conexiune pierdută, SignalR încearcă s-o refacă.
 */
export type RouteTwinStatus = 'off' | 'connecting' | 'live' | 'reconnecting'

export interface RouteTwinOptions {
  routeId: Readonly<Ref<number | null>>
  /** hub-ul se încearcă doar cât timp e `true` (în producție, fără twin, nu se face nicio cerere) */
  enabled: Readonly<Ref<boolean>>
  onVehicles: (vehicles: TwinVehicle[]) => void
  onEpisode: (episode: BunchingEvent) => void
  /** mesajul `control` (stage 4C), trimis doar când controlul live e pornit */
  onAdvice?: (advice: HoldAdvice) => void
  /** abonarea la rută a reușit (prima dată, la schimbarea rutei, după reconectare): se recitește starea completă */
  onWatching: () => void
}

/**
 * Mesajele `twin`, `bunching` și `control` ale rutei selectate, din hub-ul `/hubs/vehicles`.
 * Folosește o conexiune proprie, separată de cea a hărții (stores/liveBuses).
 */
export function useRouteTwin(options: RouteTwinOptions) {
  const { routeId, enabled } = options
  const status = ref<RouteTwinStatus>('off')

  let hub: HubConnection | null = null
  let connected = false
  /** ruta pentru care am trimis `WatchRoute` pe conexiunea curentă */
  let watched: number | null = null
  /** crește la fiecare (re)abonare, ca răspunsul unei abonări vechi să fie ignorat */
  let watchToken = 0
  let starting = false
  let disposed = false
  let retryTimer: ReturnType<typeof setTimeout> | null = null
  let retryDelay = TWIN_RETRY_INITIAL_MS

  const wanted = () => !disposed && enabled.value

  function clearRetry() {
    if (retryTimer) clearTimeout(retryTimer)
    retryTimer = null
  }

  function scheduleRetry() {
    if (!wanted() || retryTimer) return
    const delay = retryDelay
    retryDelay = Math.min(retryDelay * 2, TWIN_RETRY_MAX_MS)
    retryTimer = setTimeout(() => {
      retryTimer = null
      void connect()
    }, delay)
  }

  /** Aliniază abonarea de pe server la ruta selectată (invocările pleacă în ordine pe aceeași conexiune). */
  async function syncRoute() {
    const connection = hub
    if (!connection || !connected || watched === routeId.value) return
    const token = ++watchToken
    const target = routeId.value

    if (watched !== null) connection.invoke('UnwatchRoute', watched).catch(() => {})
    watched = target
    status.value = 'connecting'
    if (target === null) return

    try {
      await connection.invoke('WatchRoute', target)
    } catch {
      // rămânem pe polling; conexiunea pierdută e tratată de onreconnecting/onclose
      if (token === watchToken && hub === connection && connected) {
        watched = null
        status.value = 'off'
      }
      return
    }
    if (token !== watchToken || hub !== connection || !connected) return
    status.value = 'live'
    options.onWatching()
  }

  function onConnected() {
    connected = true
    watched = null // o conexiune nouă nu face parte din niciun grup
    void syncRoute()
  }

  function onDisconnected(next: RouteTwinStatus) {
    connected = false
    watched = null
    watchToken++
    status.value = next
  }

  async function connect() {
    if (hub || starting || !wanted() || !signalrEnabled(import.meta.env.VITE_LIVE_SOURCE)) return
    starting = true
    status.value = 'connecting'
    let connection: HubConnection
    try {
      const signalR = await import('@microsoft/signalr')
      if (!wanted()) {
        status.value = 'off'
        return
      }
      connection = new signalR.HubConnectionBuilder()
        .withUrl(liveHubUrl(API_URL), { withCredentials: false })
        .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
        .configureLogging(signalR.LogLevel.None)
        .build()
    } catch {
      // modulul nu s-a putut încărca (ex. offline)
      status.value = 'off'
      scheduleRetry()
      return
    } finally {
      starting = false
    }
    hub = connection

    connection.on('twin', (raw: unknown) => {
      if (hub !== connection) return
      // un mesaj întârziat al rutei anterioare nu are ce căuta pe ruta curentă
      const vehicles = normalizeTwinVehicles(raw).filter((v) => v.routeId === routeId.value)
      if (vehicles.length > 0) options.onVehicles(vehicles)
    })
    connection.on('bunching', (raw: unknown) => {
      if (hub !== connection) return
      const episode = normalizeEpisode(raw)
      if (episode && episode.routeId === routeId.value) options.onEpisode(episode)
    })
    connection.on('control', (raw: unknown) => {
      if (hub !== connection) return
      const advice = normalizeAdvice(raw)
      if (advice && advice.routeId === routeId.value) options.onAdvice?.(advice)
    })
    connection.onreconnecting(() => {
      if (hub === connection) onDisconnected('reconnecting')
    })
    connection.onreconnected(() => {
      if (hub === connection) onConnected()
    })
    connection.onclose(() => {
      if (hub !== connection) return
      hub = null
      onDisconnected('off')
      scheduleRetry()
    })

    try {
      await connection.start()
    } catch {
      if (hub !== connection) return
      hub = null
      onDisconnected('off')
      scheduleRetry()
      return
    }
    if (hub !== connection) return
    retryDelay = TWIN_RETRY_INITIAL_MS
    onConnected()
  }

  function disconnect() {
    clearRetry()
    retryDelay = TWIN_RETRY_INITIAL_MS
    const connection = hub
    const route = connected ? watched : null
    hub = null
    onDisconnected('off')
    if (!connection) return
    const left = route === null ? Promise.resolve() : connection.send('UnwatchRoute', route)
    void left
      .catch(() => {})
      .then(() => connection.stop())
      .catch(() => {})
  }

  watch(routeId, () => void syncRoute(), { flush: 'sync' })
  watch(enabled, (on) => (on ? void connect() : disconnect()), { immediate: true })
  onScopeDispose(() => {
    disposed = true
    disconnect()
  })

  return { status: readonly(status) }
}
