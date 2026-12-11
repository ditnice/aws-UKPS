import {
  buildSignInHref,
  selectOrganisationPath,
  signInPath,
  switchOrganisationPath,
} from '@/lib/auth/routing'
import { fetchWithSessionRenewal } from '@/lib/auth/sessionFetch'

import type { CreateClientConfig } from './generated/client.gen'

const browserBaseUrl = '/backend-api'

export const createClientConfig: CreateClientConfig = (config) => {
  const isBrowser = typeof window !== 'undefined'

  return {
    ...config,
    baseUrl: isBrowser ? browserBaseUrl : undefined,
    fetch: isBrowser ? browserFetch : rejectServerFetch,
    // The client otherwise returns errors, which callers could mistake for a failed response.
    ...(!isBrowser && { throwOnError: true }),
  }
}

const rejectServerFetch: typeof fetch = async () => {
  throw new Error(
    'The default API client cannot be used on the server. Pass a client from createServerApiClient or createPublicServerApiClient.',
  )
}

// The default browser fetch. It renews the session on a 401 and retries once, and navigates only
// when the outcome leaves no other choice: to sign-in when the session has ended, or to select an
// organisation. Any other failure returns the response for the caller to show an error. Forms with
// unsaved answers pass createSessionFetch per call instead, which never navigates.
const browserFetch: typeof fetch = async (input, init) => {
  const { response, outcome } = await fetchWithSessionRenewal(input, init)

  switch (outcome.type) {
    case 'expired':
      redirectToSignIn()
      break
    case 'organisationRequired':
      redirectToOrganisationSelection(outcome.href)
      break
  }

  return response
}

function redirectToOrganisationSelection(href: string): void {
  const { pathname } = globalThis.location
  if (pathname !== selectOrganisationPath && pathname !== switchOrganisationPath) {
    globalThis.location.replace(href)
  }
}

function redirectToSignIn(): void {
  if (typeof window === 'undefined') {
    return
  }

  const returnTo = `${globalThis.location.pathname}${globalThis.location.search}`
  if (globalThis.location.pathname === signInPath) {
    return
  }

  globalThis.location.replace(buildSignInHref(returnTo))
}
