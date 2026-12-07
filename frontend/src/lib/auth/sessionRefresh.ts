import { RefreshFailCode } from '@/client/generated/types.gen'

import { csrfCookieName, csrfHeaderName, getCookie } from './cookies'

/**
 * The result of trying to renew the session.
 *
 * - `renewed`: the refresh succeeded, or another request or tab renewed the session first.
 * - `expired`: the refresh credentials were rejected, or there is no session. Only this outcome
 *   means the session has ended.
 * - `csrfFailed`: the CSRF check failed and the CSRF cookie has not changed.
 * - `unavailable`: a network error, timeout, 5xx or any response not recognised above.
 */
export type RefreshOutcome = 'renewed' | 'expired' | 'csrfFailed' | 'unavailable'

/**
 * Marks which session a request was made with. Every successful refresh replaces the CSRF
 * cookie, so a different value means the session was renewed (or replaced by a new sign-in).
 * `count` covers refreshes in this tab, including where the cookie cannot be read.
 */
export type SessionGeneration = { csrfToken: string | null; count: number }

export const refreshUrl = '/backend-api/auth/refresh'
const lockName = 'ukps-session-refresh'

/**
 * How long a caller waits for a refresh. The request itself is never aborted: Cognito rotates the
 * refresh token, so abandoning a request it has completed would lose the new token, and the old
 * one stops working after a short grace period. For the same reason the backend-api proxy waits
 * longer for this route than the backend waits for Cognito, so the new cookie still arrives after
 * callers have stopped waiting.
 */
export const refreshTimeoutMs = 15_000

let refreshCount = 0
let inFlightRefresh: Promise<RefreshOutcome> | null = null
// The CSRF cookie of a session that refresh confirmed has ended. Further attempts with the same
// cookie cannot succeed, so they return `expired` without a request until the cookie changes.
let expiredCsrfToken: string | null | undefined

export function getSessionGeneration(): SessionGeneration {
  return { csrfToken: getCookie(csrfCookieName), count: refreshCount }
}

export function hasSessionChanged(since: SessionGeneration): boolean {
  const current = getSessionGeneration()
  return current.count !== since.count || current.csrfToken !== since.csrfToken
}

/**
 * Renews the session through `POST /backend-api/auth/refresh`.
 *
 * Calls in one tab share a single request, and tabs take turns through `navigator.locks`, so only
 * one refresh token is ever in use. Pass the generation recorded when the failing request was
 * made: if the session has changed since, it was already renewed and no request is sent.
 *
 * A caller's `signal` only stops that caller waiting; the shared request carries on.
 */
export async function refreshSession(
  options: { since?: SessionGeneration; signal?: AbortSignal } = {},
): Promise<RefreshOutcome> {
  const since = options.since ?? getSessionGeneration()

  if (hasSessionChanged(since)) {
    return 'renewed'
  }
  if (since.csrfToken === null || since.csrfToken === expiredCsrfToken) {
    return 'expired'
  }

  if (!inFlightRefresh) {
    inFlightRefresh = withRefreshLock(() => performRefresh(since)).finally(() => {
      inFlightRefresh = null
    })
  }

  return waitForRefresh(inFlightRefresh, options.signal)
}

async function performRefresh(since: SessionGeneration): Promise<RefreshOutcome> {
  // Another tab may have renewed the session while this one waited for the lock.
  if (hasSessionChanged(since)) {
    return 'renewed'
  }

  const csrfToken = getCookie(csrfCookieName)
  if (csrfToken === null) {
    return 'expired'
  }

  let response: Response
  try {
    response = await globalThis.fetch(refreshUrl, {
      method: 'POST',
      credentials: 'include',
      headers: { [csrfHeaderName]: csrfToken },
    })
  } catch {
    return 'unavailable'
  }

  if (response.ok) {
    refreshCount += 1
    return 'renewed'
  }

  if (response.status !== 401) {
    return 'unavailable'
  }

  const code = await readRefreshFailCode(response)
  // A sign-in or refresh elsewhere may have replaced the cookies while this request was in flight.
  if (getCookie(csrfCookieName) !== csrfToken) {
    return 'renewed'
  }

  switch (code) {
    case RefreshFailCode.REFRESH_CREDENTIALS_REJECTED:
      expiredCsrfToken = csrfToken
      return 'expired'
    case RefreshFailCode.CSRF_VALIDATION_FAILED:
      return 'csrfFailed'
    default:
      // An uncoded 401 does not prove the session has ended.
      return 'unavailable'
  }
}

async function readRefreshFailCode(response: Response): Promise<unknown> {
  const content: unknown = await response.json().catch(() => null)
  return content && typeof content === 'object' && 'code' in content ? content.code : undefined
}

function withRefreshLock(refresh: () => Promise<RefreshOutcome>): Promise<RefreshOutcome> {
  const locks = typeof navigator === 'undefined' ? undefined : navigator.locks
  if (!locks) {
    return refresh()
  }

  // The lock is held until the request settles, even after callers stop waiting, so no other
  // tab sends the refresh token that this request may be replacing.
  return locks.request(lockName, refresh).catch(() => 'unavailable' as const)
}

function waitForRefresh(
  refresh: Promise<RefreshOutcome>,
  signal: AbortSignal | undefined,
): Promise<RefreshOutcome> {
  return new Promise<RefreshOutcome>((resolve, reject) => {
    if (signal?.aborted) {
      reject(signal.reason)
      return
    }

    const timeout = setTimeout(() => finish(() => resolve('unavailable')), refreshTimeoutMs)
    const onAbort = () => finish(() => reject(signal?.reason))
    signal?.addEventListener('abort', onAbort, { once: true })

    function finish(settle: () => void) {
      clearTimeout(timeout)
      signal?.removeEventListener('abort', onAbort)
      settle()
    }

    refresh.then(
      (outcome) => finish(() => resolve(outcome)),
      () => finish(() => resolve('unavailable')),
    )
  })
}

/** Clears module state between tests. */
export function resetSessionRefreshForTests(): void {
  refreshCount = 0
  inFlightRefresh = null
  expiredCsrfToken = undefined
}
