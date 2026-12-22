import { afterEach, describe, expect, it, vi } from 'vitest'
import { apiErrorKind, apiErrorMessageKey } from '@/utils/apiErrors'

describe('apiErrorKind', () => {
  afterEach(() => {
    vi.restoreAllMocks()
  })

  it('treats a request without a response as an unreachable server', () => {
    expect(apiErrorKind({ request: {}, code: 'ERR_NETWORK' })).toBe('unreachable')
    expect(apiErrorKind({ code: 'ECONNABORTED' })).toBe('unreachable')
    expect(apiErrorKind(new TypeError('Failed to fetch'))).toBe('unreachable')
    expect(apiErrorKind(new TypeError('Load failed'))).toBe('unreachable')
  })

  it('reports offline when the browser has no connection', () => {
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false)
    expect(apiErrorKind({ request: {} })).toBe('offline')
  })

  it('maps HTTP statuses', () => {
    expect(apiErrorKind({ response: { status: 500 } })).toBe('server')
    expect(apiErrorKind({ response: { status: 503 } })).toBe('server')
    expect(apiErrorKind({ response: { status: 429 } })).toBe('rateLimit')
    expect(apiErrorKind({ response: { status: 401 } })).toBe('unauthorized')
    expect(apiErrorKind({ response: { status: 400 } })).toBe('other')
  })

  it('does not blame the network for programming errors', () => {
    expect(apiErrorKind(new TypeError('x is undefined'))).toBe('other')
    expect(apiErrorKind(undefined)).toBe('other')
  })

  it('offers a message key only for connection problems', () => {
    expect(apiErrorMessageKey({ request: {} })).toBe('pageErrUnreachable')
    expect(apiErrorMessageKey({ response: { status: 502 } })).toBe('pageErrServer')
    expect(apiErrorMessageKey({ response: { status: 404 } })).toBeNull()
  })
})
