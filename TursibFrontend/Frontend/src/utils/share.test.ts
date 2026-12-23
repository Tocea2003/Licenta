import { afterEach, describe, expect, it, vi } from 'vitest'
import { shareText } from '@/utils/share'

const data = { title: 'Tursib', text: '20:56 – 21:18' }

describe('shareText', () => {
  afterEach(() => vi.unstubAllGlobals())

  it('uses the system share sheet when there is one', async () => {
    const share = vi.fn().mockResolvedValue(undefined)
    vi.stubGlobal('navigator', { share })

    expect(await shareText(data)).toBe('shared')
    expect(share).toHaveBeenCalledWith(data)
  })

  it('does not copy when the user closes the share sheet', async () => {
    const writeText = vi.fn()
    vi.stubGlobal('navigator', {
      share: vi.fn().mockRejectedValue(Object.assign(new Error('closed'), { name: 'AbortError' })),
      clipboard: { writeText }
    })

    expect(await shareText(data)).toBe('cancelled')
    expect(writeText).not.toHaveBeenCalled()
  })

  it('falls back to the clipboard, and says when that fails too', async () => {
    const writeText = vi.fn().mockResolvedValueOnce(undefined).mockRejectedValueOnce(new Error('denied'))
    vi.stubGlobal('navigator', { clipboard: { writeText } })

    expect(await shareText(data)).toBe('copied')
    expect(writeText).toHaveBeenCalledWith(data.text)
    expect(await shareText(data)).toBe('failed')
  })
})
