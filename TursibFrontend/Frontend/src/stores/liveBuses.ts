import { ref, shallowRef } from 'vue'
import { defineStore } from 'pinia'
import {
  getDatabase,
  onChildAdded,
  onChildChanged,
  onChildRemoved,
  onValue,
  ref as dbRef,
  type DataSnapshot,
  type Unsubscribe
} from 'firebase/database'
import type { HubConnection } from '@microsoft/signalr'
import type { BusLocation } from '@/types/bus'
import { dropStaleBuses, parseBusLocations, timestampToMs } from '@/utils/liveBuses'
import { liveHubUrl, signalrEnabled, type LiveSource } from '@/utils/liveSource'

const API_URL = import.meta.env.VITE_API_URL || 'http://localhost:5022/api'

/** Cât de des reevaluăm pozițiile Firebase vechi, ca autobuzele oprite să dispară și fără evenimente noi. */
export const STALE_CHECK_INTERVAL_MS = 15_000
/** Reîncercarea hub-ului SignalR după închidere/eșec: 60 s, apoi dublat până la 5 min. */
export const SIGNALR_RETRY_INITIAL_MS = 60_000
export const SIGNALR_RETRY_MAX_MS = 5 * 60_000

/**
 * Sursa unică de poziții live pentru toată aplicația (MapView, AdminBuses, AdminAnalytics).
 *
 * Pornește imediat pe Firebase (harta nu stă goală) și, în paralel, încearcă hub-ul SignalR
 * al backend-ului (pipeline-ul MQTT → Kafka). La primele date de pe hub trece pe SignalR și
 * oprește Firebase. Cât timp hub-ul se reconectează, Firebase pornește din nou ca rezervă;
 * dacă hub-ul se închide definitiv (sau nu pornește), rămâne pe Firebase și reîncearcă hub-ul rar.
 * Pe Render hub-ul nu există (404), deci rămâne pe Firebase.
 */
export const useLiveBusesStore = defineStore('liveBuses', () => {
  const buses = shallowRef<BusLocation[]>([])
  const connected = ref(false)
  const error = ref<string | null>(null)
  /** momentul ultimei actualizări primite (ms) */
  const lastUpdate = ref<number | null>(null)
  /** de unde vin pozițiile acum */
  const source = ref<LiveSource | null>(null)
  /** timestamp-ul celei mai noi poziții primite (ms), chiar dacă e prea veche ca să fie afișată */
  const latestPositionAt = ref<number | null>(null)

  let subscribers = 0
  let staleTimer: ReturnType<typeof setInterval> | null = null

  // ---- Firebase ----
  /** funcțiile de dezabonare ale listener-elor (nu apelăm niciodată off() pe tot `bus_locations`) */
  let firebaseUnsubscribers: Unsubscribe[] | null = null
  /** autobuzele din Firebase, după cheia copilului (route_X_bus_Y) */
  let firebaseBuses = new Map<string, BusLocation>()
  let firebaseFlushQueued = false
  /** crește la fiecare oprire, ca o actualizare comasată dintr-o sesiune veche să nu se mai publice */
  let firebaseGeneration = 0

  // ---- SignalR ----
  let hub: HubConnection | null = null
  /** hub-ul e sursa activă (are date și e conectat) */
  let hubActive = false
  /** pozițiile primite pe hub, după id (route_X_bus_Y) */
  let hubPositions: Record<string, unknown> = {}
  let retryTimer: ReturnType<typeof setTimeout> | null = null
  let retryDelay = SIGNALR_RETRY_INITIAL_MS

  function noteLatest(list: Iterable<BusLocation>) {
    for (const bus of list) {
      const ms = timestampToMs(bus.timestamp)
      if (ms !== null && ms > (latestPositionAt.value ?? 0)) latestPositionAt.value = ms
    }
  }

  /** Lista curentă din Firebase, fără pozițiile vechi. */
  function freshFirebaseBuses(): BusLocation[] {
    return dropStaleBuses([...firebaseBuses.values()])
  }

  function publishFirebase() {
    if (hubActive || !firebaseUnsubscribers) return
    noteLatest(firebaseBuses.values())
    buses.value = freshFirebaseBuses()
    source.value = 'firebase'
    connected.value = true
    error.value = null
    lastUpdate.value = Date.now()
  }

  /** Comasează mai multe evenimente child_* din același tick într-o singură actualizare. */
  function queueFirebasePublish() {
    if (firebaseFlushQueued) return
    firebaseFlushQueued = true
    const generation = firebaseGeneration
    void Promise.resolve().then(() => {
      if (generation !== firebaseGeneration) return
      firebaseFlushQueued = false
      publishFirebase()
    })
  }

  function upsertFirebaseChild(snapshot: DataSnapshot) {
    const key = snapshot.key
    if (!key) return
    // Aceleași reguli ca parseBusLocations: doar route_*, doar cu coordonate
    const [bus] = parseBusLocations({ [key]: snapshot.val() })
    if (bus) firebaseBuses.set(key, bus)
    else firebaseBuses.delete(key)
    queueFirebasePublish()
  }

  function removeFirebaseChild(snapshot: DataSnapshot) {
    if (snapshot.key && firebaseBuses.delete(snapshot.key)) queueFirebasePublish()
  }

  function onFirebaseError(err: Error) {
    if (hubActive) return
    connected.value = false
    error.value = err.message
  }

  function startFirebase() {
    if (firebaseUnsubscribers) return
    const db = getDatabase()
    const busesRef = dbRef(db, 'bus_locations')
    firebaseUnsubscribers = [
      onChildAdded(busesRef, upsertFirebaseChild, onFirebaseError),
      onChildChanged(busesRef, upsertFirebaseChild, onFirebaseError),
      onChildRemoved(busesRef, removeFirebaseChild, onFirebaseError),
      // Starea conexiunii (nod local al SDK-ului): marcăm sursa și când `bus_locations` e gol
      onValue(dbRef(db, '.info/connected'), snapshot => {
        if (hubActive) return
        const isConnected = snapshot.val() === true
        connected.value = isConnected
        if (!isConnected) return
        error.value = null
        if (source.value === null) source.value = 'firebase'
      })
    ]
  }

  function stopFirebase() {
    if (!firebaseUnsubscribers) return
    for (const unsubscribe of firebaseUnsubscribers) unsubscribe()
    firebaseUnsubscribers = null
    firebaseBuses = new Map()
    firebaseGeneration++
    firebaseFlushQueued = false
  }

  /** Reevaluează periodic pozițiile Firebase: cele care au devenit vechi dispar fără evenimente noi. */
  function checkStale() {
    if (hubActive || !firebaseUnsubscribers || source.value !== 'firebase') return
    const fresh = freshFirebaseBuses()
    if (fresh.length !== buses.value.length) buses.value = fresh
  }

  // ---- SignalR ----

  /** Publică pozițiile de pe hub; trece pe SignalR abia când există date. */
  function applyHubPositions() {
    const parsed = parseBusLocations(hubPositions)
    if (parsed.length === 0 && !hubActive) return
    hubActive = true
    noteLatest(parsed)
    buses.value = parsed
    source.value = 'signalr'
    connected.value = true
    error.value = null
    lastUpdate.value = Date.now()
    stopFirebase()
  }

  function withId(list: Array<{ vehicleId: string }>) {
    for (const position of list) hubPositions[position.vehicleId] = position
  }

  function fallBackToFirebase() {
    hubActive = false
    if (subscribers === 0) return
    if (source.value === 'signalr') source.value = null
    startFirebase()
    // Dacă Firebase are deja date, le afișăm imediat (altfel harta ar păstra pozițiile vechi de pe hub)
    if (firebaseBuses.size > 0) queueFirebasePublish()
  }

  function clearRetry() {
    if (retryTimer) clearTimeout(retryTimer)
    retryTimer = null
  }

  /** Reîncearcă hub-ul rar, cu backoff (pe Render hub-ul dă 404, nu vrem să-l bombardăm). */
  function scheduleSignalRRetry() {
    if (subscribers === 0 || retryTimer) return
    const delay = retryDelay
    retryDelay = Math.min(retryDelay * 2, SIGNALR_RETRY_MAX_MS)
    retryTimer = setTimeout(() => {
      retryTimer = null
      if (subscribers === 0 || hub) return
      void startSignalR()
    }, delay)
  }

  async function startSignalR() {
    if (hub || !signalrEnabled(import.meta.env.VITE_LIVE_SOURCE)) return
    const signalR = await import('@microsoft/signalr')
    if (subscribers === 0 || hub) return

    const connection = new signalR.HubConnectionBuilder()
      .withUrl(liveHubUrl(API_URL), { withCredentials: false })
      .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
      .configureLogging(signalR.LogLevel.None)
      .build()
    hub = connection

    connection.on('snapshot', (list: Array<{ vehicleId: string }>) => {
      hubPositions = {}
      withId(list)
      applyHubPositions()
    })
    connection.on('positions', (list: Array<{ vehicleId: string }>) => {
      withId(list)
      applyHubPositions()
    })
    connection.on('removed', (ids: string[]) => {
      for (const id of ids) delete hubPositions[id]
      applyHubPositions()
    })
    connection.onreconnecting(() => {
      if (hub !== connection) return
      // Reconectarea poate dura ~47 s: între timp afișăm Firebase.
      // La reconectare serverul retrimite `snapshot`, care oprește din nou Firebase.
      const wasActive = hubActive
      hubActive = false
      if (wasActive) connected.value = false
      if (subscribers > 0) startFirebase()
    })
    connection.onclose(() => {
      if (hub !== connection) return
      hub = null
      hubPositions = {}
      fallBackToFirebase()
      scheduleSignalRRetry()
    })

    try {
      await connection.start()
      if (hub === connection) retryDelay = SIGNALR_RETRY_INITIAL_MS
    } catch {
      // Hub indisponibil (ex. 404 pe Render): rămânem pe Firebase și reîncercăm mai târziu
      if (hub === connection) {
        hub = null
        scheduleSignalRRetry()
      }
    }
  }

  /** Pornește ascultarea (o singură conexiune, indiferent câte componente o cer). */
  function subscribe() {
    subscribers++
    if (subscribers > 1) return
    retryDelay = SIGNALR_RETRY_INITIAL_MS
    startFirebase()
    staleTimer = setInterval(checkStale, STALE_CHECK_INTERVAL_MS)
    void startSignalR()
  }

  /** Oprește ascultarea când ultima componentă interesată se demontează. */
  function unsubscribeOne() {
    subscribers = Math.max(0, subscribers - 1)
    if (subscribers > 0) return
    stopFirebase()
    clearRetry()
    if (staleTimer) clearInterval(staleTimer)
    staleTimer = null
    const connection = hub
    hub = null
    hubActive = false
    hubPositions = {}
    void connection?.stop()
    connected.value = false
    source.value = null
    latestPositionAt.value = null
  }

  return { buses, connected, error, lastUpdate, latestPositionAt, source, subscribe, unsubscribe: unsubscribeOne }
})
