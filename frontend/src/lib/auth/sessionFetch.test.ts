// @vitest-environment jsdom

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { createSessionFetch, type SessionFetchOutcome } from './sessionFetch'
import { resetSessionRefreshForTests } from './sessionRefresh'

const protectedUrl = '/backend-api/records/1/pages/2'

function stubLocation() {
  const replace = vi.fn()
  const assign = vi.fn()
  vi.stubGlobal('location', {
    origin: 'https://frontend.example',
    pathname: '/portal/records/1/2',
    search: '',
    replace,
    assign,
  })
  return { replace, assign }
}

function sessionFetch() {
  const outcomes: SessionFetchOutcome[] = []
  return { fetch: createSessionFetch((outcome) => outcomes.push(outcome)), outcomes }
}

beforeEach(() => {
  resetSessionRefreshForTests()
  document.cookie = 'csrf_token=token-a; path=/'
})

afterEach(() => {
  document.cookie = 'csrf_token=; Max-Age=0; path=/'
  vi.unstubAllGlobals()
  vi.restoreAllMocks()
})

describe('createSessionFetch', () => {
  it('reports notNeeded for a response that needs no renewal', async () => {
    const ok = Response.json({}, { status: 200 })
    vi.stubGlobal('fetch', vi.fn<typeof fetch>().mockResolvedValue(ok))
    const { fetch, outcomes } = sessionFetch()

    await expect(fetch(protectedUrl)).resolves.toBe(ok)
    expect(outcomes).toEqual([{ type: 'notNeeded' }])
  })

  it('renews, retries once and reports renewed', async () => {
    const retried = Response.json({}, { status: 200 })
    const fetchMock = vi
      .fn<typeof fetch>()
      .mockResolvedValueOnce(new Response(null, { status: 401 }))
      .mockResolvedValueOnce(new Response(null, { status: 200 }))
      .mockResolvedValueOnce(retried)
    vi.stubGlobal('fetch', fetchMock)
    const { fetch, outcomes } = sessionFetch()

    await expect(fetch(protectedUrl, { method: 'PUT', body: '{}' })).resolves.toBe(retried)
    expect(fetchMock).toHaveBeenCalledTimes(3)
    expect(outcomes).toEqual([{ type: 'renewed' }])
  })

  it.each([
    ['expired', Response.json({ code: 'RefreshCredentialsRejected' }, { status: 401 })],
    ['csrfFailed', Response.json({ code: 'CsrfValidationFailed' }, { status: 401 })],
    ['unavailable', new Response(null, { status: 503 })],
  ])(
    'reports %s, returns the original 401 and never navigates or retries',
    async (type, refresh) => {
      const original = new Response(null, { status: 401 })
      const fetchMock = vi
        .fn<typeof fetch>()
        .mockResolvedValueOnce(original)
        .mockResolvedValueOnce(refresh)
      vi.stubGlobal('fetch', fetchMock)
      const { replace, assign } = stubLocation()
      const { fetch, outcomes } = sessionFetch()

      await expect(fetch(protectedUrl)).resolves.toBe(original)
      expect(fetchMock).toHaveBeenCalledTimes(2)
      expect(outcomes).toEqual([{ type }])
      expect(replace).not.toHaveBeenCalled()
      expect(assign).not.toHaveBeenCalled()
    },
  )

  it('reports stillUnauthorised when the retry after renewal is rejected again', async () => {
    vi.stubGlobal(
      'fetch',
      vi
        .fn<typeof fetch>()
        .mockResolvedValueOnce(new Response(null, { status: 401 }))
        .mockResolvedValueOnce(new Response(null, { status: 200 }))
        .mockResolvedValueOnce(new Response(null, { status: 401 })),
    )
    const { replace } = stubLocation()
    const { fetch, outcomes } = sessionFetch()

    await fetch(protectedUrl)

    expect(outcomes).toEqual([{ type: 'stillUnauthorised' }])
    expect(replace).not.toHaveBeenCalled()
  })

  it('reports organisationRequired with the selection link instead of navigating', async () => {
    vi.stubGlobal(
      'fetch',
      vi
        .fn<typeof fetch>()
        .mockResolvedValue(
          Response.json({ code: 'SelectedOrganisationRequired' }, { status: 401 }),
        ),
    )
    const { replace } = stubLocation()
    const { fetch, outcomes } = sessionFetch()

    await fetch(protectedUrl)

    expect(outcomes).toEqual([
      {
        type: 'organisationRequired',
        href: '/portal/organisations/select?returnTo=%2Fportal%2Frecords%2F1%2F2',
      },
    ])
    expect(replace).not.toHaveBeenCalled()
  })

  it('reports organisationRequired when the retry after renewal needs an organisation', async () => {
    vi.stubGlobal(
      'fetch',
      vi
        .fn<typeof fetch>()
        .mockResolvedValueOnce(new Response(null, { status: 401 }))
        .mockResolvedValueOnce(new Response(null, { status: 200 }))
        .mockResolvedValueOnce(
          Response.json(
            { code: 'SelectedOrganisationMismatch', organisationId: 3 },
            { status: 409 },
          ),
        ),
    )
    stubLocation()
    const { fetch, outcomes } = sessionFetch()

    await fetch(protectedUrl)

    expect(outcomes).toEqual([
      {
        type: 'organisationRequired',
        href: '/portal/organisations/switch?organisationId=3&returnTo=%2Fportal%2Frecords%2F1%2F2',
      },
    ])
  })

  it('lets a network error on the request itself propagate without reporting an outcome', async () => {
    vi.stubGlobal('fetch', vi.fn<typeof fetch>().mockRejectedValue(new TypeError('offline')))
    const { fetch, outcomes } = sessionFetch()

    await expect(fetch(protectedUrl)).rejects.toThrow('offline')
    expect(outcomes).toEqual([])
  })
})
