import { cookies, headers } from 'next/headers'
import { redirect, unstable_rethrow } from 'next/navigation'
import 'server-only'

import { getServerEnv } from '@/env/server'
import { devRoleCookieName } from '@/lib/auth/cookies'
import { buildSignInHref, getOrganisationSelectionHref } from '@/lib/auth/routing'

import { AuthenticationFailCode } from './generated'
import { createClient } from './generated/client'

import type { Client } from './generated/client'

const fallbackReturnTo = '/portal'

/**
 * Creates a server client for anonymous backend calls, such as validating a sign-up link.
 * It forwards no cookies and does not redirect on 401, so use createServerApiClient for any
 * call made on behalf of a signed-in user.
 */
export function createPublicServerApiClient(): Client {
  return withDefaultTimeout(
    createClient({
      baseUrl: getServerEnv().BACKEND_API_BASE_URL,
      cache: 'no-store',
    }),
  )
}

/**
 * Creates a server client that forwards the user's access token (and the dev role cookie in DEV
 * mode). A 401 or organisation-selection 409 from the backend redirects to the matching auth page,
 * except for auth endpoints, which receive the response unchanged.
 */
export async function createServerApiClient(): Promise<Client> {
  const env = getServerEnv()

  const cookieStore = await cookies()
  const accessToken = cookieStore.get('access_token')?.value
  const devRole =
    env.AUTHENTICATION_MODE === 'DEV' ? cookieStore.get(devRoleCookieName)?.value : undefined
  const forwardedCookies = [
    accessToken && `access_token=${accessToken}`,
    devRole && `${devRoleCookieName}=${devRole}`,
  ].filter(Boolean)
  const returnTo = (await headers()).get('x-ukps-return-to') ?? undefined

  const client: Client = createClient({
    baseUrl: env.BACKEND_API_BASE_URL,
    cache: 'no-store',
    // TODO: Server Components cannot persist refreshed cookies. Until a renewal layer exists,
    // server-side 401 responses should redirect to authentication.
    fetch: createServerFetch(returnTo),
    headers: forwardedCookies.length > 0 ? { Cookie: forwardedCookies.join('; ') } : undefined,
  })

  client.interceptors.error.use((err) => {
    unstable_rethrow(err)
    return err
  })

  return withDefaultTimeout(client)
}

const withDefaultTimeout = (client: Client): Client => {
  client.interceptors.request.use((options) => {
    options.signal ??= AbortSignal.timeout(getServerEnv().BACKEND_API_TIMEOUT_MS)
  })
  return client
}

function createServerFetch(returnTo: string | undefined): typeof fetch {
  return async (input, init) => {
    const response = await globalThis.fetch(input, init)

    if ((response.status !== 401 && response.status !== 409) || isAuthRequest(input)) {
      return response
    }

    const content = await response
      .clone()
      .json()
      .catch(() => null)

    const organisationSelectionHref = getOrganisationSelectionHref(content, returnTo)
    if (organisationSelectionHref) {
      redirect(organisationSelectionHref)
    }

    // Other conflicts are for the caller to handle.
    if (response.status === 409) {
      return response
    }

    if (isAuthorisationFailCode(content?.code)) {
      redirectToAuthenticationError(content?.code)
    }

    redirect(buildSignInHref(returnTo ?? fallbackReturnTo))
  }
}

function isAuthorisationFailCode(value: unknown): value is AuthenticationFailCode {
  return (
    typeof value === 'string' &&
    Object.values(AuthenticationFailCode).includes(value as AuthenticationFailCode)
  )
}

function isAuthRequest(input: RequestInfo | URL): boolean {
  const requestUrl = input instanceof Request ? input.url : input.toString()

  try {
    return new URL(requestUrl).pathname.startsWith('/auth/')
  } catch {
    return requestUrl === '/auth' || requestUrl.startsWith('/auth/')
  }
}

function redirectToAuthenticationError(code: AuthenticationFailCode) {
  redirect(`/auth/error?code=${code}`)
}
