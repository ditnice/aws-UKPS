// @vitest-environment jsdom

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import {
  getSessionGeneration,
  refreshSession,
  refreshTimeoutMs,
  refreshUrl,
  resetSessionRefreshForTests,
} from './sessionRefresh'

function setCsrfCookie(value: string) {
  document.cookie = `csrf_token=${value}; path=/`
}

function clearCsrfCookie() {
  document.cookie = 'csrf_token=; Max-Age=0; path=/'
}

function coded401(code: string) {
  return Response.json({ code }, { status: 401 })
}

function deferred<T>() {
  let resolve: (value: T) => void = () => undefined
  const promise = new Promise<T>((r) => {
    resolve = r
  })
  return { promise, resolve }
}

beforeEach(() => {
  resetSessionRefreshForTests()
  setCsrfCookie('token-a')
})

afterEach(() => {
  clearCsrfCookie()
  vi.useRealTimers()
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('refreshSession', () => {
  it('posts to refresh with the CSRF header and returns renewed on success', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 200 }))
    vi.stubGlobal('fetch', fetchMock)

    await expect(refreshSession()).resolves.toBe('renewed')

    expect(fetchMock).toHaveBeenCalledWith(refreshUrl, {
      method: 'POST',
      credentials: 'include',
      headers: { 'X-CSRF-Token': 'token-a' },
    })
    expect(fetchMock.mock.calls[0][1]).not.toHaveProperty('signal')
  })

  it('returns expired without a request when there is no CSRF cookie', async () => {
    clearCsrfCookie()
    const fetchMock = vi.fn<typeof fetch>()
    vi.stubGlobal('fetch', fetchMock)

    await expect(refreshSession()).resolves.toBe('expired')
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it.each([
    ['RefreshCredentialsRejected', 'expired'],
    ['CsrfValidationFailed', 'csrfFailed'],
  ])('maps a 401 with %s to %s', async (code, outcome) => {
    vi.stubGlobal('fetch', vi.fn<typeof fetch>().mockResolvedValue(coded401(code)))

    await expect(refreshSession()).resolves.toBe(outcome)
  })

  it.each([
    ['an uncoded 401', () => Promise.resolve(new Response(null, { status: 401 }))],
    ['a 401 with an unknown code', () => Promise.resolve(coded401('Something'))],
    ['a 503', () => Promise.resolve(new Response(null, { status: 503 }))],
    ['a 500', () => Promise.resolve(new Response(null, { status: 500 }))],
    ['a 400', () => Promise.resolve(new Response(null, { status: 400 }))],
    ['a network error', () => Promise.reject(new TypeError('Failed to fetch'))],
  ])('returns unavailable for %s', async (_, response) => {
    vi.stubGlobal('fetch', vi.fn<typeof fetch>(response))

    await expect(refreshSession()).resolves.toBe('unavailable')
  })

  it('stops trying after the session has ended until the CSRF cookie changes', async () => {
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(coded401('RefreshCredentialsRejected'))
      .mockResolvedValueOnce(new Response(null, { status: 200 }))
    vi.stubGlobal('fetch', fetchMock)

    await expect(refreshSession()).resolves.toBe('expired')
    await expect(refreshSession()).resolves.toBe('expired')
    expect(fetchMock).toHaveBeenCalledTimes(1)

    setCsrfCookie('token-after-sign-in')
    await expect(refreshSession()).resolves.toBe('renewed')
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })

  it('returns renewed when the CSRF cookie changes while a rejected refresh is in flight', async () => {
    vi.stubGlobal(
      'fetch',
      vi.fn<typeof fetch>(async () => {
        setCsrfCookie('token-from-another-tab')
        return coded401('CsrfValidationFailed')
      }),
    )

    await expect(refreshSession()).resolves.toBe('renewed')
  })

  it('returns renewed without a request when the session changed after the failing request', async () => {
    const fetchMock = vi.fn<typeof fetch>()
    vi.stubGlobal('fetch', fetchMock)
    const since = getSessionGeneration()

    setCsrfCookie('token-from-another-tab')

    await expect(refreshSession({ since })).resolves.toBe('renewed')
    expect(fetchMock).not.toHaveBeenCalled()
  })

  it('returns renewed for a request made before a refresh in this tab completed', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 200 }))
    vi.stubGlobal('fetch', fetchMock)
    const since = getSessionGeneration()

    await refreshSession()
    await expect(refreshSession({ since })).resolves.toBe('renewed')
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('shares one request between concurrent callers', async () => {
    const response = deferred<Response>()
    const fetchMock = vi.fn<typeof fetch>(() => response.promise)
    vi.stubGlobal('fetch', fetchMock)

    const first = refreshSession()
    const second = refreshSession()
    response.resolve(new Response(null, { status: 200 }))

    await expect(first).resolves.toBe('renewed')
    await expect(second).resolves.toBe('renewed')
    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  describe('timeouts', () => {
    it('stops waiting after the timeout but lets the request finish', async () => {
      vi.useFakeTimers()
      const response = deferred<Response>()
      const fetchMock = vi.fn<typeof fetch>(() => response.promise)
      vi.stubGlobal('fetch', fetchMock)
      const since = getSessionGeneration()

      const timedOut = refreshSession({ since })
      await vi.advanceTimersByTimeAsync(refreshTimeoutMs)
      await expect(timedOut).resolves.toBe('unavailable')

      // A caller arriving while the request is still in flight joins it rather than sending the
      // refresh token again.
      const joined = refreshSession({ since })
      response.resolve(new Response(null, { status: 200 }))

      await expect(joined).resolves.toBe('renewed')
      expect(fetchMock).toHaveBeenCalledTimes(1)

      // The late success counts, so a request made before it does not refresh again.
      await expect(refreshSession({ since })).resolves.toBe('renewed')
      expect(fetchMock).toHaveBeenCalledTimes(1)
    })
  })

  describe('caller abort', () => {
    it('rejects the aborted caller only, and the shared refresh carries on', async () => {
      const response = deferred<Response>()
      vi.stubGlobal(
        'fetch',
        vi.fn<typeof fetch>(() => response.promise),
      )
      const controller = new AbortController()

      const aborted = refreshSession({ signal: controller.signal })
      const other = refreshSession()
      controller.abort(new DOMException('Aborted', 'AbortError'))
      response.resolve(new Response(null, { status: 200 }))

      await expect(aborted).rejects.toMatchObject({ name: 'AbortError' })
      await expect(other).resolves.toBe('renewed')
    })

    it('rejects at once for a signal that is already aborted', async () => {
      const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 200 }))
      vi.stubGlobal('fetch', fetchMock)

      await expect(refreshSession({ signal: AbortSignal.abort() })).rejects.toBeDefined()
    })
  })

  describe('navigator.locks', () => {
    it('refreshes under the shared lock', async () => {
      const request = vi.fn((_: string, callback: () => Promise<unknown>) => callback())
      vi.stubGlobal('navigator', { locks: { request } })
      vi.stubGlobal(
        'fetch',
        vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 200 })),
      )

      await expect(refreshSession()).resolves.toBe('renewed')
      expect(request).toHaveBeenCalledWith('ukps-session-refresh', expect.any(Function))
    })

    it('returns renewed without a request when another tab renewed while this one waited', async () => {
      const request = vi.fn(async (_: string, callback: () => Promise<unknown>) => {
        // The other tab holds the lock, refreshes and replaces the CSRF cookie.
        setCsrfCookie('token-from-another-tab')
        return callback()
      })
      vi.stubGlobal('navigator', { locks: { request } })
      const fetchMock = vi.fn<typeof fetch>()
      vi.stubGlobal('fetch', fetchMock)

      await expect(refreshSession()).resolves.toBe('renewed')
      expect(fetchMock).not.toHaveBeenCalled()
    })

    it('returns unavailable when the lock request fails', async () => {
      vi.stubGlobal('navigator', {
        locks: { request: vi.fn().mockRejectedValue(new Error('locks unavailable')) },
      })
      vi.stubGlobal('fetch', vi.fn<typeof fetch>())

      await expect(refreshSession()).resolves.toBe('unavailable')
    })

    it('still refreshes where navigator.locks is not supported', async () => {
      vi.stubGlobal('navigator', {})
      vi.stubGlobal(
        'fetch',
        vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 200 })),
      )

      await expect(refreshSession()).resolves.toBe('renewed')
    })
  })
})
