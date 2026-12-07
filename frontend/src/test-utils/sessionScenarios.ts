import { vi } from 'vitest'

import { refreshUrl, resetSessionRefreshForTests } from '@/lib/auth/sessionRefresh'

/** How the backend responds when a request's access token has expired. */
export type SessionScenario =
  | 'renewed'
  | 'expired'
  | 'csrfFailed'
  | 'unavailable'
  | 'organisationRequired'
  | 'stillUnauthorised'

const refreshResponses: Record<SessionScenario, () => Response> = {
  renewed: () => new Response(null, { status: 200 }),
  stillUnauthorised: () => new Response(null, { status: 200 }),
  organisationRequired: () => new Response(null, { status: 200 }),
  expired: () => Response.json({ code: 'RefreshCredentialsRejected' }, { status: 401 }),
  csrfFailed: () => Response.json({ code: 'CsrfValidationFailed' }, { status: 401 }),
  unavailable: () => new Response(null, { status: 503 }),
}

/**
 * Stubs `fetch` so the first API request is rejected with a 401, and the refresh and the retry
 * behave as `scenario` describes. Later requests get `data` while the session is renewed.
 */
export function stubSessionScenario(scenario: SessionScenario, data: unknown = {}) {
  resetSessionRefreshForTests()
  document.cookie = 'csrf_token=test-token; path=/'
  let renewed = false
  let successfulWrites = 0

  const fetchMock = vi.fn<typeof fetch>(async (input) => {
    const url = input instanceof Request ? input.url : input.toString()

    if (url === refreshUrl) {
      const response = refreshResponses[scenario]()
      renewed = response.ok
      return response
    }

    if (!renewed) {
      return new Response(null, { status: 401 })
    }
    if (scenario === 'organisationRequired') {
      return Response.json({ code: 'SelectedOrganisationRequired' }, { status: 401 })
    }
    if (scenario === 'stillUnauthorised') {
      return new Response(null, { status: 401 })
    }
    successfulWrites += 1
    return Response.json(data, { status: 200 })
  })

  vi.stubGlobal('fetch', fetchMock)
  return {
    fetchMock,
    /** Lets later requests and refreshes succeed, as after signing in again in another tab. */
    recover: () => {
      scenario = 'renewed'
      document.cookie = 'csrf_token=token-after-sign-in; path=/'
    },
    /** API requests, other than refresh, that succeeded. */
    successfulWrites: () => successfulWrites,
    refreshCalls: () =>
      fetchMock.mock.calls.filter(([input]) => input.toString() === refreshUrl).length,
  }
}

type SdkOptions = { fetch?: typeof fetch; signal?: AbortSignal }

/**
 * An SDK function mock that sends its request through the `fetch` passed to it, as the generated
 * client does, and returns the client's `{ data, error, response }` result.
 */
export function sdkThroughFetch(url: string) {
  return async (options: SdkOptions) => {
    const response = await (options.fetch ?? globalThis.fetch)(url, {
      method: 'POST',
      body: '{}',
      signal: options.signal,
    })
    const content: unknown = await response
      .clone()
      .json()
      .catch(() => ({}))
    return response.ok ? { data: content, response } : { error: content, response }
  }
}

export function clearSessionScenario() {
  document.cookie = 'csrf_token=; Max-Age=0; path=/'
  vi.unstubAllGlobals()
}
