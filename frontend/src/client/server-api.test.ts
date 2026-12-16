import { beforeEach, describe, expect, it, vi } from 'vitest'

import { redirect } from '@/test-utils/nextNavigation'

import { createPublicServerApiClient, createServerApiClient } from './server-api'

const mocks = vi.hoisted(() => ({
  cookies: vi.fn(),
  createClient: vi.fn(),
  headers: vi.fn(),
}))

vi.mock('next/headers', () => ({ cookies: mocks.cookies, headers: mocks.headers }))
vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('server-only', () => ({}))
let authenticationMode: 'DEV' | undefined
vi.mock('@/env/server', () => ({
  getServerEnv: () => ({
    AUTHENTICATION_MODE: authenticationMode,
    BACKEND_API_BASE_URL: 'https://api.example.test',
    BACKEND_API_TIMEOUT_MS: 2500,
  }),
}))
vi.mock('./generated/client', () => ({ createClient: mocks.createClient }))
vi.mock('./generated', () => ({
  AuthenticationFailCode: {
    SELECTED_ORGANISATION_REQUIRED: 'SelectedOrganisationRequired',
    SELECTED_ORGANISATION_IS_NOT_VALID: 'SelectedOrganisationIsNotValid',
    MEMBERSHIP_DEACTIVATED: 'MembershipDeactivated',
  } as const,
}))

type ClientWithFetch = { fetch: typeof fetch }

async function createTestClient(): Promise<ClientWithFetch> {
  return (await createServerApiClient()) as unknown as ClientWithFetch
}

const defaultClient = {
  interceptors: { error: { use: vi.fn() }, request: { use: vi.fn() } },
}
beforeEach(() => {
  authenticationMode = undefined
  mocks.createClient.mockImplementation((config) => ({ ...config, ...defaultClient }))
})

describe.each([
  ['createPublicServerApiClient', async () => createPublicServerApiClient()],
  ['createServerApiClient', createServerApiClient],
])('%s timeout', (_name, createApiClient) => {
  const url = '/users'
  const fetchMock = vi.fn<typeof fetch>()

  beforeEach(async () => {
    const { createClient } =
      await vi.importActual<typeof import('./generated/client')>('./generated/client')
    mocks.createClient.mockImplementation(createClient)
    mocks.cookies.mockResolvedValue({ get: vi.fn() })
    mocks.headers.mockResolvedValue({ get: vi.fn(() => null) })
    fetchMock.mockReset().mockImplementation(async () => Response.json({}))
    vi.stubGlobal('fetch', fetchMock)
  })

  it('applies the configured timeout by default, including with a custom fetch', async () => {
    const { signal } = new AbortController()
    const timeoutSpy = vi.spyOn(AbortSignal, 'timeout').mockReturnValue(signal)
    const client = await createApiClient()

    await client.get({ url })
    await client.get({ url, fetch: fetchMock })

    expect(timeoutSpy.mock.calls).toEqual([[2500], [2500]])
    expect(fetchMock.mock.calls.map(([, init]) => init?.signal)).toEqual([signal, signal])
    timeoutSpy.mockRestore()
  })

  it("keeps the caller's signal", async () => {
    const { signal } = new AbortController()
    const client = await createApiClient()

    await client.get({ url, signal })

    expect(fetchMock.mock.calls[0][1]?.signal).toBe(signal)
  })
})

describe('createPublicServerApiClient', () => {
  it('uses the backend directly without cookies or authentication redirect handling', () => {
    createPublicServerApiClient()

    expect(mocks.createClient).toHaveBeenCalledWith({
      baseUrl: 'https://api.example.test',
      cache: 'no-store',
    })
    expect(mocks.cookies).not.toHaveBeenCalled()
    expect(mocks.headers).not.toHaveBeenCalled()
    expect(defaultClient.interceptors.error.use).not.toHaveBeenCalled()
  })
})

describe('createServerApiClient', () => {
  it('creates a no-store client with only the access token cookie', async () => {
    const getCookie = vi.fn((name: string) =>
      name === 'access_token' ? { value: 'access-token-value' } : undefined,
    )
    mocks.cookies.mockResolvedValue({ get: getCookie })
    mocks.headers.mockResolvedValue({ get: vi.fn(() => '/portal/organisations/1?page=2') })
    const request = vi.fn()
    const client = { ...defaultClient, request }
    mocks.createClient.mockReturnValue(client)

    expect((await createServerApiClient()).request).toBe(request)
    expect(getCookie).toHaveBeenCalledOnce()
    expect(getCookie).toHaveBeenCalledWith('access_token')
    expect(mocks.createClient).toHaveBeenCalledWith({
      baseUrl: 'https://api.example.test',
      cache: 'no-store',
      fetch: expect.any(Function),
      headers: { Cookie: 'access_token=access-token-value' },
    })
  })

  it.each([
    ['DEV', { Cookie: 'ukps_dev_role=Champion' }],
    [undefined, undefined],
  ] as const)(
    'forwards the dev role cookie only in DEV mode (AUTHENTICATION_MODE=%s)',
    async (mode, expectedHeaders) => {
      authenticationMode = mode
      mocks.cookies.mockResolvedValue({
        get: vi.fn((name: string) =>
          name === 'ukps_dev_role' ? { value: 'Champion' } : undefined,
        ),
      })
      mocks.headers.mockResolvedValue({ get: vi.fn(() => null) })

      await createServerApiClient()

      expect(mocks.createClient).toHaveBeenCalledWith(
        expect.objectContaining({ headers: expectedHeaders }),
      )
    },
  )

  it('redirects server API requests to sign in when the backend returns 401', async () => {
    mocks.cookies.mockResolvedValue({ get: vi.fn(() => undefined) })
    mocks.headers.mockResolvedValue({ get: vi.fn(() => '/portal/organisations/1?page=2') })
    const fetchMock = vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 401 }))
    vi.stubGlobal('fetch', fetchMock)

    const client = await createTestClient()
    await expect(client.fetch('https://api.example.test/organisations/1')).rejects.toThrow(
      'NEXT_REDIRECT: /auth/sign-in?returnTo=%2Fportal%2Forganisations%2F1%3Fpage%3D2',
    )

    expect(redirect).toHaveBeenCalledWith(
      '/auth/sign-in?returnTo=%2Fportal%2Forganisations%2F1%3Fpage%3D2',
    )
  })

  it.each(['SelectedOrganisationRequired', 'SelectedOrganisationIsNotValid'])(
    'redirects to the organisation selection page when the backend returns 401 with %s',
    async (code) => {
      mocks.cookies.mockResolvedValue({ get: vi.fn(() => undefined) })
      mocks.headers.mockResolvedValue({ get: vi.fn(() => '/portal/organisations/2/records') })
      vi.stubGlobal(
        'fetch',
        vi.fn<typeof fetch>().mockResolvedValue(Response.json({ code }, { status: 401 })),
      )

      const client = await createTestClient()
      await expect(client.fetch('https://api.example.test/organisations/2')).rejects.toThrow(
        'NEXT_REDIRECT: /portal/organisations/select?returnTo=%2Fportal%2Forganisations%2F2%2Frecords',
      )

      expect(redirect).toHaveBeenCalledWith(
        '/portal/organisations/select?returnTo=%2Fportal%2Forganisations%2F2%2Frecords',
      )
    },
  )

  it('redirects to the organisation selection page without a returnTo when no forwarded route header is available', async () => {
    mocks.cookies.mockResolvedValue({ get: vi.fn(() => undefined) })
    mocks.headers.mockResolvedValue({ get: vi.fn(() => null) })
    vi.stubGlobal(
      'fetch',
      vi
        .fn<typeof fetch>()
        .mockResolvedValue(
          Response.json({ code: 'SelectedOrganisationRequired' }, { status: 401 }),
        ),
    )

    const client = await createTestClient()
    await expect(client.fetch('https://api.example.test/organisations/2')).rejects.toThrow(
      'NEXT_REDIRECT: /portal/organisations/select',
    )

    expect(redirect).toHaveBeenCalledWith('/portal/organisations/select')
  })

  it('redirects a selected organisation mismatch to the switch page for the requested organisation', async () => {
    mocks.cookies.mockResolvedValue({ get: vi.fn(() => undefined) })
    mocks.headers.mockResolvedValue({ get: vi.fn(() => '/portal/organisations/2/records') })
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
    const expectedHref =
      '/portal/organisations/switch?organisationId=2&returnTo=%2Fportal%2Forganisations%2F2%2Frecords'

    const client = await createTestClient()
    await expect(client.fetch('https://api.example.test/organisations/2')).rejects.toThrow(
      `NEXT_REDIRECT: ${expectedHref}`,
    )

    expect(redirect).toHaveBeenCalledWith(expectedHref)
  })

  it('passes through other conflict responses', async () => {
    mocks.cookies.mockResolvedValue({ get: vi.fn(() => undefined) })
    mocks.headers.mockResolvedValue({ get: vi.fn(() => '/portal') })
    const response = Response.json({ title: 'Conflict' }, { status: 409 })
    vi.stubGlobal('fetch', vi.fn<typeof fetch>().mockResolvedValue(response))

    const client = await createTestClient()

    await expect(client.fetch('https://api.example.test/organisations')).resolves.toBe(response)
    expect(redirect).not.toHaveBeenCalled()
  })

  it('redirects to the authentication error page for other authentication fail codes', async () => {
    mocks.cookies.mockResolvedValue({ get: vi.fn(() => undefined) })
    mocks.headers.mockResolvedValue({ get: vi.fn(() => '/portal') })
    vi.stubGlobal(
      'fetch',
      vi
        .fn<typeof fetch>()
        .mockResolvedValue(Response.json({ code: 'MembershipDeactivated' }, { status: 401 })),
    )

    const client = await createTestClient()
    await expect(client.fetch('https://api.example.test/users/me')).rejects.toThrow(
      'NEXT_REDIRECT: /auth/error?code=MembershipDeactivated',
    )

    expect(redirect).toHaveBeenCalledWith('/auth/error?code=MembershipDeactivated')
  })

  it('uses a portal returnTo fallback when no forwarded route header is available', async () => {
    mocks.cookies.mockResolvedValue({ get: vi.fn(() => undefined) })
    mocks.headers.mockResolvedValue({ get: vi.fn(() => null) })
    vi.stubGlobal(
      'fetch',
      vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 401 })),
    )

    const client = await createTestClient()
    await expect(client.fetch('https://api.example.test/users')).rejects.toThrow(
      'NEXT_REDIRECT: /auth/sign-in?returnTo=%2Fportal',
    )

    expect(redirect).toHaveBeenCalledWith('/auth/sign-in?returnTo=%2Fportal')
  })

  it('does not redirect server auth requests that return 401', async () => {
    mocks.cookies.mockResolvedValue({ get: vi.fn(() => undefined) })
    mocks.headers.mockResolvedValue({ get: vi.fn(() => '/portal') })
    vi.stubGlobal(
      'fetch',
      vi.fn<typeof fetch>().mockResolvedValue(new Response(null, { status: 401 })),
    )

    const client = await createTestClient()
    const response = await client.fetch('https://api.example.test/auth/refresh')

    expect(response.status).toBe(401)
    expect(redirect).not.toHaveBeenCalled()
  })

  it('passes through successful server API responses', async () => {
    mocks.cookies.mockResolvedValue({ get: vi.fn(() => undefined) })
    mocks.headers.mockResolvedValue({ get: vi.fn(() => '/portal') })
    const successResponse = new Response('{}', { status: 200 })
    vi.stubGlobal('fetch', vi.fn<typeof fetch>().mockResolvedValue(successResponse))

    const client = await createTestClient()

    await expect(client.fetch('https://api.example.test/users')).resolves.toBe(successResponse)
    expect(redirect).not.toHaveBeenCalled()
  })
})
