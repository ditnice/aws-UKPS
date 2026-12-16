import { ErrorState } from '@/components/Placeholder/ErrorState'
import { buildSignInHref } from '@/lib/auth/routing'
import type { SessionProblem } from '@/lib/form/sessionSaveOutcome'

type SessionProblemMessageProps = {
  problem: SessionProblem
}

function currentPath(): string | undefined {
  return typeof window === 'undefined'
    ? undefined
    : `${globalThis.location.pathname}${globalThis.location.search}`
}

/**
 * Explains why a save did not go through while the form keeps the user's answers. Links open in a
 * new tab, so leaving to sign in or choose an organisation does not discard what is on this page.
 */
export function SessionProblemMessage({ problem }: SessionProblemMessageProps) {
  switch (problem.kind) {
    case 'expired':
      return (
        <ErrorState>
          <p>Your session has ended, so your answers have not been saved yet.</p>
          <p>
            <a href={buildSignInHref(currentPath())} target="_blank" rel="noopener noreferrer">
              Sign in again (opens in a new tab)
            </a>{' '}
            with the same account and organisation. Then come back to this tab and save again. Your
            answers are still here.
          </p>
        </ErrorState>
      )
    case 'organisationRequired':
      return (
        <ErrorState>
          <p>Your answers have not been saved yet, because you need to choose an organisation.</p>
          <p>
            <a href={problem.href} target="_blank" rel="noopener noreferrer">
              Choose your organisation (opens in a new tab)
            </a>
            . Then come back to this tab and save again. Your answers are still here.
          </p>
        </ErrorState>
      )
    case 'unavailable':
      return (
        <ErrorState>
          <p>
            Your answers have not been saved, because we could not confirm you are still signed in.
            Your answers are still here. Please try saving again.
          </p>
        </ErrorState>
      )
    case 'stillUnauthorised':
      return (
        <ErrorState>
          <p>
            Your answers have not been saved, because the request was not allowed. Your answers are
            still here. Please try saving again.
          </p>
        </ErrorState>
      )
  }
}
