// Clasifică erorile de rețea/API ca interfața să poată spune clar ce s-a întâmplat.
// În producție API-ul e des indisponibil (pornire la rece, serviciu oprit).

export type ApiErrorKind =
  | 'offline' // dispozitivul nu are internet
  | 'unreachable' // nu am primit niciun răspuns
  | 'server' // 5xx
  | 'rateLimit' // 429
  | 'unauthorized' // 401
  | 'other'

interface ErrorShape {
  response?: { status?: number }
  request?: unknown
  code?: string
  message?: string
}

const NETWORK_CODES = ['ERR_NETWORK', 'ECONNABORTED', 'ETIMEDOUT']

export function apiErrorKind(error: unknown): ApiErrorKind {
  const e = (error ?? {}) as ErrorShape
  const status = e.response?.status

  if (status === undefined) {
    // axios pune `request`/`code`; fetch aruncă un TypeError („Failed to fetch”, „Load failed”)
    const noAnswer =
      Boolean(e.request) ||
      NETWORK_CODES.includes(e.code ?? '') ||
      (error instanceof TypeError && /fetch|network|load failed/i.test(error.message))
    if (!noAnswer) return 'other'
    return typeof navigator !== 'undefined' && navigator.onLine === false ? 'offline' : 'unreachable'
  }

  if (status >= 500) return 'server'
  if (status === 429) return 'rateLimit'
  if (status === 401) return 'unauthorized'
  return 'other'
}

const MESSAGE_KEYS: Partial<Record<ApiErrorKind, string>> = {
  offline: 'pageErrOffline',
  unreachable: 'pageErrUnreachable',
  server: 'pageErrServer',
  rateLimit: 'pageErrRateLimit'
}

/** Cheia i18n pentru erorile de conexiune; `null` când mesajul depinde de pagină. */
export function apiErrorMessageKey(error: unknown): string | null {
  return MESSAGE_KEYS[apiErrorKind(error)] ?? null
}
