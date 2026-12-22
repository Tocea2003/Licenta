// Ajutoare pentru cererile panoului: în producție API-ul poate lipsi sau „dormi”.

export const REQUEST_TIMEOUT_MS = 30_000

/** Respinge dacă cererea nu răspunde la timp, ca panoul să nu rămână în încărcare. */
export function withTimeout<T>(request: Promise<T>, ms = REQUEST_TIMEOUT_MS): Promise<T> {
  return new Promise<T>((resolve, reject) => {
    const timer = window.setTimeout(() => reject(new Error('Request timed out')), ms)
    Promise.resolve(request).then(
      value => { window.clearTimeout(timer); resolve(value) },
      error => { window.clearTimeout(timer); reject(error) }
    )
  })
}

/** Un API configurat greșit poate răspunde 200 cu HTML: acceptăm doar liste. */
export function expectList<T>(data: T[]): T[] {
  if (!Array.isArray(data)) throw new Error('Unexpected response')
  return data
}

/** Fără răspuns, 5xx sau 429 înseamnă server indisponibil, nu „nu există rezultate”. */
export function isServerFailure(error: unknown): boolean {
  const status = (error as { response?: { status?: number } } | null)?.response?.status
  return status === undefined || status >= 500 || status === 429
}
