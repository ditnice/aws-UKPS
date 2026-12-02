import { createRemoteJWKSet, jwtVerify } from 'jose'
import { NextRequest, NextResponse } from 'next/server'

import { csrfCookieName } from '@/lib/auth/cookies'
import {
  buildRenewSessionHref,
  sessionRenewedMarker,
  withoutSessionRenewedMarker,
} from '@/lib/auth/renewSessionRouting'
import { signInPath } from '@/lib/auth/routing'

const cognitoIssuer = process.env.COGNITO_ISSUER
const cognitoClientId = process.env.COGNITO_CLIENT_ID
const authenticationMode = process.env.AUTHENTICATION_MODE
const robotsNoIndex = process.env.ROBOTS_NOINDEX === 'true'
const cognitoJwks = cognitoIssuer
  ? createRemoteJWKSet(new URL(`${cognitoIssuer}/.well-known/jwks.json`))
  : undefined

export const config = {
  matcher: ['/:path*'],
}

const portalPathPattern = /^\/portal(\/|$)/

export async function proxy(req: NextRequest) {
  const response = portalPathPattern.test(req.nextUrl.pathname)
    ? await authorisePortalRequest(req)
    : NextResponse.next()

  if (robotsNoIndex) {
    response.headers.set('X-Robots-Tag', 'noindex, nofollow')
  }

  return response
}

async function authorisePortalRequest(req: NextRequest) {
  const accessToken = req.cookies.get('access_token')?.value
  const path = `${req.nextUrl.pathname}${req.nextUrl.search}`
  const returnTo = withoutSessionRenewedMarker(path)
  const renewalAttempted = req.nextUrl.searchParams.has(sessionRenewedMarker)
  let accessTokenExpired = false

  if (authenticationMode === 'DEV') {
    return NextResponse.next()
  }

  if (accessToken) {
    try {
      if (!cognitoIssuer) {
        throw Error('Cognito issuer is not configured')
      }

      if (!cognitoClientId) {
        throw Error('Cognito client ID is not configured')
      }

      if (!cognitoJwks) {
        throw Error('Cognito JWKS is not configured')
      }
      const { payload } = await jwtVerify(accessToken, cognitoJwks, {
        issuer: cognitoIssuer,
      })

      if (payload.token_use === 'access' && payload.client_id === cognitoClientId) {
        // Back from the recovery page with a usable token: drop the marker from the address.
        if (renewalAttempted) {
          return NextResponse.redirect(new URL(returnTo, req.nextUrl))
        }

        const requestHeaders = new Headers(req.headers)
        requestHeaders.set('x-ukps-return-to', path)

        return NextResponse.next({
          request: {
            headers: requestHeaders,
          },
        })
      }
    } catch (error) {
      accessTokenExpired = isExpiredTokenError(error)
      console.error('Failed to verify Cognito access token', {
        error: error instanceof Error ? error.message : error,
        path: req.nextUrl.pathname,
      })
    }
  }

  if (canRenewSession(req, !accessToken || accessTokenExpired)) {
    // The refresh cookie is scoped to /backend-api/auth, so the proxy cannot renew the session
    // itself. The recovery page renews it in the browser and returns here once.
    // A return that still has no usable token means the renewal did not take effect.
    const log = renewalAttempted ? console.warn : console.info
    log('Sending portal request to session renewal', {
      attempted: renewalAttempted,
      path: req.nextUrl.pathname,
      tokenState: accessToken ? 'expired' : 'missing',
    })
    return NextResponse.redirect(
      new URL(buildRenewSessionHref(returnTo, { attempted: renewalAttempted }), req.nextUrl),
    )
  }

  const signInUrl = req.nextUrl.clone()
  signInUrl.pathname = signInPath
  signInUrl.search = ''
  signInUrl.searchParams.set('returnTo', returnTo)

  return NextResponse.redirect(signInUrl)
}

// Renewal is only worth trying for a page load whose access token is missing or has simply
// expired, while a session exists. The CSRF cookie lasts as long as the refresh cookie, which the
// proxy cannot see. It does not prove the session is valid: after the session's 8 hour limit, the
// recovery page finds it has ended and sends the user to sign-in. A bad signature, issuer or
// client ID, or a configuration error, never tries renewal.
function canRenewSession(req: NextRequest, tokenMissingOrExpired: boolean): boolean {
  return (
    (req.method === 'GET' || req.method === 'HEAD') &&
    tokenMissingOrExpired &&
    Boolean(req.cookies.get(csrfCookieName)?.value)
  )
}

function isExpiredTokenError(error: unknown): boolean {
  return (
    typeof error === 'object' &&
    error !== null &&
    'code' in error &&
    error.code === 'ERR_JWT_EXPIRED'
  )
}
