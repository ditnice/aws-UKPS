import { getSafeReturnTo } from './routing'

/** A public page that renews the session in the browser, then returns to a portal page. */
export const renewSessionPath = '/auth/renew-session'

/**
 * Added to the return URL after the recovery page renews the session. If the proxy then still
 * finds no usable access token, the marker tells it not to try again automatically, so a session
 * that cannot be renewed cannot loop. It only ever suppresses an attempt and never grants access.
 */
export const sessionRenewedMarker = '_session_renewed'

const defaultReturnTo = '/portal'
const markerBase = 'http://return-to.invalid'

/**
 * Where the recovery page may return to: a safe, same-origin `/portal` path with the marker
 * removed. Anything else returns to `/portal`.
 */
export function getRenewSessionReturnTo(returnTo: string | undefined): string {
  const safeReturnTo = getSafeReturnTo(returnTo)
  if (!safeReturnTo || !/^\/portal(?:[/?#]|$)/.test(safeReturnTo)) {
    return defaultReturnTo
  }

  return withoutSessionRenewedMarker(safeReturnTo)
}

export function buildRenewSessionHref(returnTo: string, options: { attempted?: boolean } = {}) {
  const params = new URLSearchParams({ returnTo: getRenewSessionReturnTo(returnTo) })
  if (options.attempted) {
    params.set('attempted', '1')
  }
  return `${renewSessionPath}?${params.toString()}`
}

export function withSessionRenewedMarker(path: string): string {
  const url = new URL(path, markerBase)
  url.searchParams.set(sessionRenewedMarker, '1')
  return `${url.pathname}${url.search}${url.hash}`
}

export function withoutSessionRenewedMarker(path: string): string {
  const url = new URL(path, markerBase)
  url.searchParams.delete(sessionRenewedMarker)
  return `${url.pathname}${url.search}${url.hash}`
}
