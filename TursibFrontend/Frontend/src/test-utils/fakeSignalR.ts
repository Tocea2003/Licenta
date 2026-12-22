/**
 * Conexiuni SignalR false pentru teste. Folosire:
 * `vi.mock('@microsoft/signalr', async () => (await import('@/test-utils/fakeSignalR')).signalRModule)`
 */
import { vi } from 'vitest'

export class FakeConnection {
  handlers: Record<string, (payload: unknown) => void> = {}
  reconnecting: () => void = () => {}
  reconnected: () => void = () => {}
  close: () => void = () => {}

  start = vi.fn(() => fakeHub.startResult())
  stop = vi.fn(() => Promise.resolve())
  invoke = vi.fn((_method: string, _routeId: number): Promise<void> => Promise.resolve())
  send = vi.fn((_method: string, _routeId: number): Promise<void> => Promise.resolve())

  on(name: string, handler: (payload: unknown) => void) {
    this.handlers[name] = handler
  }
  onreconnecting(handler: () => void) {
    this.reconnecting = handler
  }
  onreconnected(handler: () => void) {
    this.reconnected = handler
  }
  onclose(handler: () => void) {
    this.close = handler
  }
  /** Simulează un mesaj de la server. */
  receive(name: string, payload: unknown) {
    this.handlers[name]?.(payload)
  }
}

export const fakeHub = {
  connections: [] as FakeConnection[],
  startResult: (): Promise<void> => Promise.resolve(),
  get last(): FakeConnection {
    const connection = this.connections[this.connections.length - 1]
    if (!connection) throw new Error('nicio conexiune creată')
    return connection
  },
  reset() {
    this.connections = []
    this.startResult = () => Promise.resolve()
  },
}

class HubConnectionBuilder {
  withUrl() {
    return this
  }
  withAutomaticReconnect() {
    return this
  }
  configureLogging() {
    return this
  }
  build() {
    const connection = new FakeConnection()
    fakeHub.connections.push(connection)
    return connection
  }
}

export const signalRModule = { HubConnectionBuilder, LogLevel: { None: 6 } }
