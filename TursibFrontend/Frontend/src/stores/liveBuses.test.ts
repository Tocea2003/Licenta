import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { createPinia, setActivePinia } from 'pinia'
import { watch } from 'vue'
import { liveHubUrl, signalrEnabled } from '@/utils/liveSource'

// ---- Firebase mock: captures the child_* and .info/connected listeners ----
type Snap = { key: string | null; val: () => unknown }
type Listener = (snap: Snap) => void
const firebase = vi.hoisted(() => ({
  listeners: {} as Record<'added' | 'changed' | 'removed' | 'connected', ((snap: { key: string | null; val: () => unknown }) => void) | null>,
  errorCallbacks: [] as Array<(err: Error) => void>,
  unsubscribe: vi.fn(),
  listens: 0,
}))
vi.mock('firebase/database', () => {
  const listen = (name: 'added' | 'changed' | 'removed') =>
    vi.fn((_ref: unknown, cb: Listener, onError: (err: Error) => void) => {
      firebase.listeners[name] = cb
      firebase.errorCallbacks.push(onError)
      if (name === 'added') firebase.listens++
      return firebase.unsubscribe
    })
  return {
    getDatabase: vi.fn(() => ({})),
    ref: vi.fn((_db: unknown, path: string) => ({ path })),
    onChildAdded: listen('added'),
    onChildChanged: listen('changed'),
    onChildRemoved: listen('removed'),
    onValue: vi.fn((ref: { path: string }, cb: Listener) => {
      if (ref.path === '.info/connected') firebase.listeners.connected = cb
      return firebase.unsubscribe
    }),
  }
})

// ---- SignalR mock: a fake connection whose handlers the test can fire ----
const hub = vi.hoisted(() => ({
  handlers: {} as Record<string, (arg: unknown) => void>,
  onclose: null as null | (() => void),
  onreconnecting: null as null | (() => void),
  start: vi.fn(),
  stop: vi.fn(),
}))
vi.mock('@microsoft/signalr', () => {
  class HubConnectionBuilder {
    withUrl() { return this }
    withAutomaticReconnect() { return this }
    configureLogging() { return this }
    build() {
      return {
        on: (name: string, handler: (arg: unknown) => void) => { hub.handlers[name] = handler },
        onreconnecting: (handler: () => void) => { hub.onreconnecting = handler },
        onreconnected: vi.fn(),
        onclose: (handler: () => void) => { hub.onclose = handler },
        start: hub.start,
        stop: hub.stop,
      }
    }
  }
  return { HubConnectionBuilder, LogLevel: { None: 6 } }
})

const { useLiveBusesStore, SIGNALR_RETRY_INITIAL_MS, STALE_CHECK_INTERVAL_MS } = await import('./liveBuses')

const NOW = Date.parse('2026-01-01T10:00:00Z')
const nowSeconds = () => Math.floor(Date.now() / 1000)

// The store loads @microsoft/signalr lazily; wait until it has started the connection
const hubStarted = (times = 1) => vi.waitFor(() => expect(hub.start).toHaveBeenCalledTimes(times))
/** Child events are coalesced into one update per microtask. */
const flush = () => Promise.resolve()
const position = (vehicleId: string, latitude = 45.79) => ({
  vehicleId, routeId: 1, latitude, longitude: 24.15, timestamp: 1, speed: 20, heading: 0,
})
const fbBus = (routeId: number, extra: Record<string, unknown> = {}) => ({ latitude: 45.7, longitude: 24.1, routeId, ...extra })
const childAdded = (key: string, value: unknown) => firebase.listeners.added!({ key, val: () => value })
const childChanged = (key: string, value: unknown) => firebase.listeners.changed!({ key, val: () => value })
const childRemoved = (key: string) => firebase.listeners.removed!({ key, val: () => null })

describe('liveSource config', () => {
  it('derives the hub URL from the API URL', () => {
    expect(liveHubUrl('http://localhost:5022/api')).toBe('http://localhost:5022/hubs/vehicles')
    expect(liveHubUrl('https://x.onrender.com/api/')).toBe('https://x.onrender.com/hubs/vehicles')
  })

  it('only disables SignalR when explicitly set to firebase', () => {
    expect(signalrEnabled(undefined)).toBe(true)
    expect(signalrEnabled('auto')).toBe(true)
    expect(signalrEnabled(' Firebase ')).toBe(false)
  })
})

describe('liveBuses store', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    vi.setSystemTime(NOW)
    setActivePinia(createPinia())
    firebase.listeners = { added: null, changed: null, removed: null, connected: null }
    firebase.errorCallbacks = []
    firebase.listens = 0
    firebase.unsubscribe.mockClear()
    hub.handlers = {}
    hub.onclose = null
    hub.onreconnecting = null
    hub.start.mockReset().mockResolvedValue(undefined)
    hub.stop.mockReset().mockResolvedValue(undefined)
  })
  afterEach(() => {
    vi.clearAllTimers()
    vi.useRealTimers()
  })

  it('shows Firebase data immediately', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    childAdded('route_1_bus_0', fbBus(1))
    await flush()

    expect(store.source).toBe('firebase')
    expect(store.connected).toBe(true)
    expect(store.buses.map(b => b.id)).toEqual(['route_1_bus_0'])
    await hubStarted()
  })

  it('coalesces many child events in one tick into a single update', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    const updates = vi.fn()
    watch(() => store.buses, updates, { flush: 'sync' })

    for (let i = 0; i < 20; i++) childAdded(`route_1_bus_${i}`, fbBus(1))
    expect(store.buses).toHaveLength(0)
    await flush()

    expect(store.buses).toHaveLength(20)
    expect(updates).toHaveBeenCalledTimes(1)
  })

  it('applies child changes and removals and ignores legacy / invalid entries', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    childAdded('route_1_bus_0', fbBus(1))
    childAdded('route_2_bus_0', fbBus(2))
    childAdded('legacy_bus_7', fbBus(3))
    childAdded('route_3_bus_0', { routeId: 3 }) // no coordinates
    await flush()
    expect(store.buses.map(b => b.id).sort()).toEqual(['route_1_bus_0', 'route_2_bus_0'])

    childChanged('route_1_bus_0', fbBus(1, { latitude: 45.8 }))
    childRemoved('route_2_bus_0')
    await flush()
    expect(store.buses.map(b => [b.id, b.latitude])).toEqual([['route_1_bus_0', 45.8]])

    // a change that loses the coordinates removes the bus
    childChanged('route_1_bus_0', { routeId: 1 })
    await flush()
    expect(store.buses).toEqual([])
  })

  it('marks Firebase as the source when connected even if bus_locations is empty', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    firebase.listeners.connected!({ key: 'connected', val: () => true })
    expect(store.source).toBe('firebase')
    expect(store.connected).toBe(true)

    firebase.listeners.connected!({ key: 'connected', val: () => false })
    expect(store.connected).toBe(false)
  })

  it('reports Firebase errors', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    firebase.errorCallbacks[0]!(new Error('permission_denied'))
    expect(store.connected).toBe(false)
    expect(store.error).toBe('permission_denied')
  })

  it('drops stale Firebase buses, also later without new events', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    childAdded('route_1_bus_0', fbBus(1, { timestamp: nowSeconds() - 3 * 24 * 3600 })) // days old
    childAdded('route_1_bus_1', fbBus(1, { timestamp: nowSeconds() - 100 }))
    childAdded('route_1_bus_2', fbBus(1)) // no timestamp: kept
    await flush()
    expect(store.buses.map(b => b.id).sort()).toEqual(['route_1_bus_1', 'route_1_bus_2'])

    // route_1_bus_1 crosses 120 s; the periodic check removes it without any Firebase event
    vi.advanceTimersByTime(STALE_CHECK_INTERVAL_MS * 2)
    expect(store.buses.map(b => b.id)).toEqual(['route_1_bus_2'])
  })

  it('switches to SignalR on the first hub snapshot and stops Firebase', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    await hubStarted()
    childAdded('route_9_bus_0', fbBus(9))
    await flush()

    hub.handlers.snapshot!([position('route_1_bus_0'), position('route_1_bus_1')])

    expect(store.source).toBe('signalr')
    expect(store.buses.map(b => b.id).sort()).toEqual(['route_1_bus_0', 'route_1_bus_1'])
    // child_added, child_changed, child_removed and .info/connected
    expect(firebase.unsubscribe).toHaveBeenCalledTimes(4)
  })

  it('does not publish a coalesced Firebase update after switching to SignalR', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    await hubStarted()
    childAdded('route_9_bus_0', fbBus(9))
    hub.handlers.snapshot!([position('route_1_bus_0')])
    await flush()

    expect(store.source).toBe('signalr')
    expect(store.buses.map(b => b.id)).toEqual(['route_1_bus_0'])
  })

  it('applies batched updates and removals from the hub', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    await hubStarted()
    hub.handlers.snapshot!([position('route_1_bus_0'), position('route_1_bus_1')])

    hub.handlers.positions!([position('route_1_bus_0', 45.8)])
    expect(store.buses.find(b => b.id === 'route_1_bus_0')?.latitude).toBe(45.8)

    hub.handlers.removed!(['route_1_bus_1'])
    expect(store.buses.map(b => b.id)).toEqual(['route_1_bus_0'])
  })

  it('stays on Firebase while the hub is connected but empty', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    await hubStarted()
    childAdded('route_9_bus_0', fbBus(9))
    await flush()

    hub.handlers.snapshot!([])

    expect(store.source).toBe('firebase')
    expect(store.buses).toHaveLength(1)
  })

  it('stays on Firebase when the hub cannot connect (e.g. 404 on Render)', async () => {
    hub.start.mockRejectedValue(new Error('404'))
    const store = useLiveBusesStore()
    store.subscribe()
    await hubStarted()
    childAdded('route_9_bus_0', fbBus(9))
    await flush()

    expect(store.source).toBe('firebase')
    expect(firebase.unsubscribe).not.toHaveBeenCalled()
  })

  it('uses Firebase while the hub is reconnecting and returns to SignalR on the new snapshot', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    await hubStarted()
    hub.handlers.snapshot!([position('route_1_bus_0')])
    expect(firebase.listens).toBe(1)

    hub.onreconnecting!()
    expect(store.connected).toBe(false)
    expect(firebase.listens).toBe(2)
    childAdded('route_9_bus_0', fbBus(9))
    await flush()
    expect(store.source).toBe('firebase')
    expect(store.buses.map(b => b.id)).toEqual(['route_9_bus_0'])

    // on reconnect the server sends a fresh snapshot (OnConnectedAsync)
    firebase.unsubscribe.mockClear()
    hub.handlers.snapshot!([position('route_1_bus_0'), position('route_1_bus_1')])
    expect(store.source).toBe('signalr')
    expect(store.connected).toBe(true)
    expect(store.buses.map(b => b.id).sort()).toEqual(['route_1_bus_0', 'route_1_bus_1'])
    expect(firebase.unsubscribe).toHaveBeenCalled()
  })

  it('falls back to Firebase when the hub closes for good', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    await hubStarted()
    hub.handlers.snapshot!([position('route_1_bus_0')])
    expect(store.source).toBe('signalr')

    hub.onclose!()
    childAdded('route_9_bus_0', fbBus(9))
    await flush()

    expect(store.source).toBe('firebase')
    expect(store.buses.map(b => b.id)).toEqual(['route_9_bus_0'])
  })

  it('retries the hub with backoff after a failed start', async () => {
    hub.start.mockRejectedValue(new Error('404'))
    const store = useLiveBusesStore()
    store.subscribe()
    await hubStarted(1)

    // (vi.waitFor advances fake timers a little while polling, hence the 1 s margins)
    await vi.advanceTimersByTimeAsync(SIGNALR_RETRY_INITIAL_MS - 1000)
    expect(hub.start).toHaveBeenCalledTimes(1)
    await vi.advanceTimersByTimeAsync(1000)
    await hubStarted(2)

    // second wait is doubled
    await vi.advanceTimersByTimeAsync(SIGNALR_RETRY_INITIAL_MS)
    expect(hub.start).toHaveBeenCalledTimes(2)
    await vi.advanceTimersByTimeAsync(SIGNALR_RETRY_INITIAL_MS)
    await hubStarted(3)

    // once the hub works, it takes over
    hub.start.mockResolvedValue(undefined)
    await vi.advanceTimersByTimeAsync(4 * SIGNALR_RETRY_INITIAL_MS)
    await hubStarted(4)
    hub.handlers.snapshot!([position('route_1_bus_0')])
    expect(store.source).toBe('signalr')
  })

  it('caps the retry backoff at 5 minutes', async () => {
    hub.start.mockRejectedValue(new Error('404'))
    const store = useLiveBusesStore()
    store.subscribe()
    await hubStarted(1)
    // 60 s + 120 s + 240 s + 300 s + 300 s
    await vi.advanceTimersByTimeAsync((1 + 2 + 4 + 5 + 5) * SIGNALR_RETRY_INITIAL_MS)
    await hubStarted(6)
    expect(store.source).not.toBe('signalr')
  })

  it('retries the hub after it closes', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    await hubStarted(1)
    hub.onclose!()

    await vi.advanceTimersByTimeAsync(SIGNALR_RETRY_INITIAL_MS)
    await hubStarted(2)
    expect(store.source).not.toBe('signalr')
  })

  it('stops retrying after the last unsubscribe', async () => {
    hub.start.mockRejectedValue(new Error('404'))
    const store = useLiveBusesStore()
    store.subscribe()
    await hubStarted(1)
    store.unsubscribe()

    await vi.advanceTimersByTimeAsync(10 * SIGNALR_RETRY_INITIAL_MS)
    expect(hub.start).toHaveBeenCalledTimes(1)
  })

  it('ignores close events from a connection it already stopped', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    await hubStarted(1)
    const oldClose = hub.onclose!
    store.unsubscribe()
    store.subscribe()
    await hubStarted(2)
    hub.handlers.snapshot!([position('route_1_bus_0')])

    oldClose()
    expect(store.source).toBe('signalr')
    expect(store.buses.map(b => b.id)).toEqual(['route_1_bus_0'])
  })

  it('opens one connection for many subscribers and closes it after the last', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    store.subscribe()
    await hubStarted()
    expect(hub.start).toHaveBeenCalledTimes(1)

    store.unsubscribe()
    expect(hub.stop).not.toHaveBeenCalled()
    store.unsubscribe()
    expect(hub.stop).toHaveBeenCalledTimes(1)
    expect(store.source).toBeNull()
  })
})

describe('latestPositionAt', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    vi.setSystemTime(NOW)
    setActivePinia(createPinia())
  })
  afterEach(() => vi.useRealTimers())

  it('remembers the newest timestamp even when the position is too old to show', async () => {
    const store = useLiveBusesStore()
    store.subscribe()
    const oldSeconds = nowSeconds() - 3 * 86_400
    childAdded('route_1_bus_0', fbBus(1, { timestamp: oldSeconds }))
    await flush()

    expect(store.buses).toEqual([])
    expect(store.latestPositionAt).toBe(oldSeconds * 1000)
    store.unsubscribe()
  })
})
