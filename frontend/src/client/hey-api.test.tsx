import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { resetSessionRefreshForTests } from '@/lib/auth/sessionRefresh'

import { createClientConfig } from './hey-api'

const protectedUrl = '/backend-api/widgets'

function configuredFetch() {
  return createClientConfig({}).fetch as typeof fetch
}

function stubLocation(pathname = '/portal/widgets', search = '?tab=details') {
  const replace = vi.fn()
  vi.stubGlobal('location', { origin: 'https://frontend.example', pathname, replace, search })

  return replace
}

beforeEach(() => {
  resetSessionRefreshForTests()
  document.cookie = 'csrf_token=test%20token; path=/'
})

function refreshRejected(code: string) {
  return Response.json({ code }, { status: 401 })
}

afterEach(() => {
  document.cookie = 'csrf_token=; Max-Age=0; path=/'
  vi.restoreAllMocks()
})

describe('createClientConfig', () => {
  it('uses the environment base URL and native fetch on the server without a fallback', () => {
    const nativeFetch = globalThis.fetch
    const previousBaseUrl = process.env.BACKEND_API_BASE_URL
    vi.stubGlobal('window', undefined)

    process.env.BACKEND_API_BASE_URL = 'https://api.example.test'
    expect(createClientConfig({})).toMatchObject({
      baseUrl: 'https://api.example.test',
      fetch: nativeFetch,
    })

    delete process.env.BACKEND_API_BASE_URL
    expect(createClientConfig({}).baseUrl).toBeUndefined()

    if (previousBaseUrl === undefined) {
      delete process.env.BACKEND_API_BASE_URL
    } else {
      process.env.BACKEND_API_BASE_URL = previousBaseUrl
    }
  })

  it('uses the backend proxy and refreshes a protected 401 before one retry', async () => {
    const original401 = new Response(null, { status: 401 })
    const retried200 = new Response('{}', { status: 200 })
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(original401)
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
      .mockResolvedValueOnce(retried200)
    vi.stubGlobal('fetch', fetchMock)

    const config = createClientConfig({})
    const response = await (config.fetch as typeof fetch)(protectedUrl, {
      method: 'POST',
      body: JSON.stringify({ name: 'replayable' }),
      headers: { 'Content-Type': 'application/json' },
    })

    expect(config.baseUrl).toBe('/backend-api')
    expect(response).toBe(retried200)
    expect(fetchMock).toHaveBeenNthCalledWith(
      2,
      '/backend-api/auth/refresh',
      expect.objectContaining({
        method: 'POST',
        credentials: 'include',
        headers: { 'X-CSRF-Token': 'test token' },
      }),
    )
    expect(fetchMock.mock.calls[2]).toEqual(fetchMock.mock.calls[0])
  })

  it.each([403, 401])('does not refresh a %s response from an excluded request', async (status) => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status }))
    vi.stubGlobal('fetch', fetchMock)
    const url = status === 401 ? '/backend-api/auth/login' : protectedUrl

    await configuredFetch()(url)

    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('redirects to sign-in when refresh says the session has ended', async () => {
    const original401 = new Response(null, { status: 401 })
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(original401)
      .mockResolvedValueOnce(refreshRejected('RefreshCredentialsRejected'))
    vi.stubGlobal('fetch', fetchMock)
    const replace = stubLocation()

    const response = await configuredFetch()(protectedUrl)

    expect(response).toBe(original401)
    expect(fetchMock).toHaveBeenCalledTimes(2)
    expect(replace).toHaveBeenCalledWith(
      '/auth/sign-in?returnTo=%2Fportal%2Fwidgets%3Ftab%3Ddetails',
    )
  })

  it.each([
    ['a network error', () => Promise.reject(new Error('refresh unavailable'))],
    ['a 503', () => Promise.resolve(new Response(null, { status: 503 }))],
    ['an uncoded 401', () => Promise.resolve(new Response(null, { status: 401 }))],
    ['a CSRF failure', () => Promise.resolve(refreshRejected('CsrfValidationFailed'))],
  ])(
    'returns the original 401 without redirecting when refresh fails with %s',
    async (_, refresh) => {
      const original401 = new Response(null, { status: 401 })
      const fetchMock = vi.fn<typeof fetch>().mockResolvedValueOnce(original401)
      fetchMock.mockImplementationOnce(refresh)
      vi.stubGlobal('fetch', fetchMock)
      const replace = stubLocation()

      const response = await configuredFetch()(protectedUrl)

      expect(response).toBe(original401)
      expect(fetchMock).toHaveBeenCalledTimes(2)
      expect(replace).not.toHaveBeenCalled()
    },
  )

  it('retries at most once, without redirecting, when the protected request remains unauthorized', async () => {
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(new Response(null, { status: 401 }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
      .mockResolvedValueOnce(new Response(null, { status: 401 }))
    vi.stubGlobal('fetch', fetchMock)
    const replace = stubLocation('/portal/organisations/1', '?page=2')

    const response = await configuredFetch()(protectedUrl)

    expect(response.status).toBe(401)
    expect(fetchMock).toHaveBeenCalledTimes(3)
    expect(replace).not.toHaveBeenCalled()
  })

  it('redirects to organisation selection when the retry after renewal needs one', async () => {
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(new Response(null, { status: 401 }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
      .mockResolvedValueOnce(
        Response.json({ code: 'SelectedOrganisationRequired' }, { status: 401 }),
      )
    vi.stubGlobal('fetch', fetchMock)
    const replace = stubLocation('/portal/organisations/2/records', '')

    await configuredFetch()(protectedUrl)

    expect(replace).toHaveBeenCalledWith(
      '/portal/organisations/select?returnTo=%2Fportal%2Forganisations%2F2%2Frecords',
    )
  })

  it.each(['SelectedOrganisationRequired', 'SelectedOrganisationIsNotValid'])(
    'redirects to the organisation selection page without refreshing for a 401 with %s',
    async (code) => {
      const original = Response.json({ code }, { status: 401 })
      const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(original)
      vi.stubGlobal('fetch', fetchMock)
      const replace = stubLocation('/portal/organisations/2/records', '?page=2')

      const response = await configuredFetch()(protectedUrl)

      expect(response).toBe(original)
      expect(fetchMock).toHaveBeenCalledTimes(1)
      expect(replace).toHaveBeenCalledWith(
        '/portal/organisations/select?returnTo=%2Fportal%2Forganisations%2F2%2Frecords%3Fpage%3D2',
      )
    },
  )

  it('redirects a selected organisation mismatch to the switch page for the requested organisation', async () => {
    const conflict = Response.json(
      { code: 'SelectedOrganisationMismatch', organisationId: 2 },
      { status: 409 },
    )
    vi.stubGlobal('fetch', vi.fn<typeof fetch>().mockResolvedValue(conflict))
    const replace = stubLocation('/portal/organisations/2/records', '?page=2')

    const response = await configuredFetch()(protectedUrl)

    expect(response).toBe(conflict)
    expect(replace).toHaveBeenCalledWith(
      '/portal/organisations/switch?organisationId=2&returnTo=%2Fportal%2Forganisations%2F2%2Frecords%3Fpage%3D2',
    )
  })

  it.each(['/portal/organisations/select', '/portal/organisations/switch'])(
    'does not redirect when already on %s',
    async (pathname) => {
      vi.stubGlobal(
        'fetch',
        vi
          .fn<typeof fetch>()
          .mockResolvedValue(
            Response.json(
              { code: 'SelectedOrganisationMismatch', organisationId: 2 },
              { status: 409 },
            ),
          ),
      )
      const replace = stubLocation(pathname, '')

      await configuredFetch()(protectedUrl)

      expect(replace).not.toHaveBeenCalled()
    },
  )

  it('returns other conflict responses without redirecting', async () => {
    const conflict = Response.json({ title: 'Conflict' }, { status: 409 })
    vi.stubGlobal('fetch', vi.fn<typeof fetch>().mockResolvedValue(conflict))
    const replace = stubLocation()

    const response = await configuredFetch()(protectedUrl)

    expect(response).toBe(conflict)
    expect(replace).not.toHaveBeenCalled()
  })

  it('does not redirect unauthorised auth requests', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 401 }))
    vi.stubGlobal('fetch', fetchMock)
    const replace = stubLocation()

    await configuredFetch()('/backend-api/auth/login')

    expect(replace).not.toHaveBeenCalled()
  })

  it('does not redirect when already on the sign-in page', async () => {
    const original401 = new Response(null, { status: 401 })
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(original401)
      .mockResolvedValueOnce(refreshRejected('RefreshCredentialsRejected'))
    vi.stubGlobal('fetch', fetchMock)
    const replace = stubLocation('/auth/sign-in', '?returnTo=%2Fportal')

    await configuredFetch()(protectedUrl)

    expect(replace).not.toHaveBeenCalled()
  })

  it('clones Request input for replay', async () => {
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(new Response(null, { status: 401 }))
      .mockResolvedValueOnce(new Response(null, { status: 204 }))
      .mockResolvedValueOnce(new Response('{}', { status: 200 }))
    vi.stubGlobal('fetch', fetchMock)
    const request = new Request('https://example.test/backend-api/widgets', {
      method: 'POST',
      body: JSON.stringify({ id: 1 }),
    })

    await configuredFetch()(request)

    const replay = fetchMock.mock.calls[2][0]
    expect(replay).toBeInstanceOf(Request)
    expect(replay).not.toBe(request)
    expect(await (replay as Request).text()).toBe('{"id":1}')
  })

  it('does not refresh a request with a non-replayable stream body', async () => {
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 401 }))
    vi.stubGlobal('fetch', fetchMock)

    await configuredFetch()(protectedUrl, { method: 'POST', body: new ReadableStream() })

    expect(fetchMock).toHaveBeenCalledTimes(1)
  })

  it('shares one refresh across concurrent protected requests', async () => {
    let resolveRefresh: (response: Response) => void = () => undefined
    const refreshResponse = new Promise<Response>((resolve) => {
      resolveRefresh = resolve
    })
    let protectedCalls = 0
    const fetchMock = vi.fn<typeof fetch>(async (input) => {
      if (input === '/backend-api/auth/refresh') {
        return refreshResponse
      }

      protectedCalls += 1
      return new Response(null, { status: protectedCalls <= 2 ? 401 : 200 })
    })
    vi.stubGlobal('fetch', fetchMock)
    const clientFetch = configuredFetch()

    const first = clientFetch('/backend-api/one')
    const second = clientFetch('/backend-api/two')
    await vi.waitFor(() => {
      expect(
        fetchMock.mock.calls.filter(([input]) => input === '/backend-api/auth/refresh'),
      ).toHaveLength(1)
    })
    resolveRefresh(new Response(null, { status: 204 }))

    expect((await first).status).toBe(200)
    expect((await second).status).toBe(200)
    expect(fetchMock).toHaveBeenCalledTimes(5)
  })

  it('does not refresh again when a delayed 401 arrives after refresh completed', async () => {
    let resolveDelayedRequest: (response: Response) => void = () => undefined
    const delayedResponse = new Promise<Response>((resolve) => {
      resolveDelayedRequest = resolve
    })
    let protectedCalls = 0
    const fetchMock = vi.fn<typeof fetch>(async (input) => {
      if (input === '/backend-api/auth/refresh') {
        return new Response(null, { status: 204 })
      }

      protectedCalls += 1
      if (protectedCalls === 2) return delayedResponse
      return new Response(null, { status: protectedCalls === 1 ? 401 : 200 })
    })
    vi.stubGlobal('fetch', fetchMock)
    const clientFetch = configuredFetch()

    const first = clientFetch('/backend-api/one')
    const delayed = clientFetch('/backend-api/two')
    expect((await first).status).toBe(200)
    resolveDelayedRequest(new Response(null, { status: 401 }))

    expect((await delayed).status).toBe(200)
    expect(
      fetchMock.mock.calls.filter(([input]) => input === '/backend-api/auth/refresh'),
    ).toHaveLength(1)
  })
})
