// Distribuire: Web Share unde există, altfel clipboard.

export type ShareOutcome = 'shared' | 'copied' | 'cancelled' | 'failed'

export async function shareText(data: { title: string; text: string }): Promise<ShareOutcome> {
  if (typeof navigator.share === 'function') {
    try {
      await navigator.share(data)
      return 'shared'
    } catch (error) {
      // utilizatorul a închis fereastra: nu copiem pe la spatele lui
      if ((error as Error)?.name === 'AbortError') return 'cancelled'
    }
  }
  try {
    await navigator.clipboard.writeText(data.text)
    return 'copied'
  } catch {
    return 'failed'
  }
}
