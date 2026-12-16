import { getOrganisationSelectionHref } from './routing'
import { getSessionGeneration, refreshSession } from './sessionRefresh'

/**
 * What happened to the session during a request.
 *
 * - `notNeeded`: no renewal was attempted; handle the response as usual.
 * - `renewed`: the request was rejected, the session was renewed and the request retried once. The
 *   response is the retry's.
 * - `expired`, `csrfFailed`, `unavailable`: renewal did not succeed (see `RefreshOutcome`). The
 *   response is the original 401, and the request was not retried.
 * - `organisationRequired`: the user must select or switch organisation at `href` first.
 * - `stillUnauthorised`: the retry after a renewal was rejected again. This is not expiry.
 */
export type SessionFetchOutcome =
  | { type: 'notNeeded' }
  | { type: 'renewed' }
  | { type: 'expired' }
  | { type: 'csrfFailed' }
  | { type: 'unavailable' }
  | { type: 'organisationRequired'; href: string }
  | { type: 'stillUnauthorised' }

export type SessionFetchResult = { response: Response; outcome: SessionFetchOutcome }

const browserBaseUrl = '/backend-api'

/**
 * Sends a request and, if the API rejects the session with a 401, renews it and retries once.
 * It never navigates: callers decide what each outcome means for the user.
 *
 * A 401 is rejected before the API runs the action, so retrying it cannot repeat a write.
 */
export async function fetchWithSessionRenewal(
  input: RequestInfo | URL,
  init?: RequestInit,
): Promise<SessionFetchResult> {
  const retryInput = getRetryInput(input, init)
  const since = getSessionGeneration()
  const response = await globalThis.fetch(input, init)

  if (isAuthRequest(input)) {
    return { response, outcome: { type: 'notNeeded' } }
  }

  // The session is valid but needs an organisation selected, so refreshing would not help.
  const organisationHref = await getOrganisationHref(response)
  if (organisationHref) {
    return { response, outcome: { type: 'organisationRequired', href: organisationHref } }
  }

  if (response.status !== 401 || retryInput === null) {
    return { response, outcome: { type: 'notNeeded' } }
  }

  const refreshOutcome = await refreshSession({ since, signal: getSignal(input, init) })
  if (refreshOutcome !== 'renewed') {
    return { response, outcome: { type: refreshOutcome } }
  }

  const retryResponse = await globalThis.fetch(retryInput, init)

  // After signing in again elsewhere, the new session may not have an organisation selected yet.
  const retryOrganisationHref = await getOrganisationHref(retryResponse)
  if (retryOrganisationHref) {
    return {
      response: retryResponse,
      outcome: { type: 'organisationRequired', href: retryOrganisationHref },
    }
  }

  return {
    response: retryResponse,
    outcome: retryResponse.status === 401 ? { type: 'stillUnauthorised' } : { type: 'renewed' },
  }
}

/**
 * A fetch for forms holding unsaved answers. It renews the session like the default client fetch
 * but never navigates, and reports each request's outcome to `onOutcome` instead. Pass it per
 * call, for example `saveRecordFormPage({ ..., fetch: createSessionFetch(setOutcome) })`.
 */
export function createSessionFetch(
  onOutcome: (outcome: SessionFetchOutcome) => void,
): typeof fetch {
  return async (input, init) => {
    const { response, outcome } = await fetchWithSessionRenewal(input, init)
    onOutcome(outcome)
    return response
  }
}

async function getOrganisationHref(response: Response): Promise<string | undefined> {
  if (response.status !== 401 && response.status !== 409) {
    return undefined
  }

  const content = await response
    .clone()
    .json()
    .catch(() => null)
  const location = globalThis.location
  return getOrganisationSelectionHref(
    content,
    location ? `${location.pathname}${location.search}` : undefined,
  )
}

function getRetryInput(input: RequestInfo | URL, init?: RequestInit): RequestInfo | URL | null {
  if (init?.body && typeof ReadableStream !== 'undefined' && init.body instanceof ReadableStream) {
    return null
  }

  if (typeof Request !== 'undefined' && input instanceof Request) {
    try {
      return input.clone()
    } catch {
      return null
    }
  }

  return input
}

function getSignal(input: RequestInfo | URL, init?: RequestInit): AbortSignal | undefined {
  if (init?.signal) {
    return init.signal
  }
  return typeof Request !== 'undefined' && input instanceof Request ? input.signal : undefined
}

function isAuthRequest(input: RequestInfo | URL): boolean {
  const requestUrl =
    typeof Request !== 'undefined' && input instanceof Request ? input.url : input.toString()

  try {
    const baseUrl = typeof window !== 'undefined' ? window.location.origin : undefined
    const pathname = new URL(requestUrl, baseUrl).pathname

    return pathname === `${browserBaseUrl}/auth` || pathname.startsWith(`${browserBaseUrl}/auth/`)
  } catch {
    return false
  }
}
