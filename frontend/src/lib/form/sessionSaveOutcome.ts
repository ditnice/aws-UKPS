import { createSessionFetch, type SessionFetchOutcome } from '@/lib/auth/sessionFetch'

/**
 * Why a save did not reach the API with a usable session. The form keeps the user's answers for
 * every one of these, and the user saves again once it is resolved.
 */
export type SessionProblem =
  | { kind: 'expired' }
  | { kind: 'unavailable' }
  | { kind: 'organisationRequired'; href: string }
  | { kind: 'stillUnauthorised' }

/**
 * A fetch for one save request, and the session outcome it reported. Create one per submission,
 * pass `fetch` to the SDK call and read `problem()` after it returns, before looking at the
 * response.
 */
export function trackSaveSession(): { fetch: typeof fetch; problem: () => SessionProblem | null } {
  let outcome: SessionFetchOutcome = { type: 'notNeeded' }

  return {
    fetch: createSessionFetch((reported) => {
      outcome = reported
    }),
    problem: () => toSessionProblem(outcome),
  }
}

export function toSessionProblem(outcome: SessionFetchOutcome): SessionProblem | null {
  switch (outcome.type) {
    case 'notNeeded':
    case 'renewed':
      return null
    case 'expired':
      return { kind: 'expired' }
    // A failed CSRF check is reported as a save that did not go through: retrying may succeed,
    // and the session has not been shown to have ended.
    case 'csrfFailed':
    case 'unavailable':
      return { kind: 'unavailable' }
    case 'organisationRequired':
      return { kind: 'organisationRequired', href: outcome.href }
    case 'stillUnauthorised':
      return { kind: 'stillUnauthorised' }
  }
}

/** A fetch for background requests such as suggestions: it renews the session but never navigates. */
export const backgroundSessionFetch: typeof fetch = createSessionFetch(() => undefined)
