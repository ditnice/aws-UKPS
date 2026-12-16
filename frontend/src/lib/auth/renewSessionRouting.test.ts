import { describe, expect, it } from 'vitest'

import {
  buildRenewSessionHref,
  getRenewSessionReturnTo,
  withoutSessionRenewedMarker,
  withSessionRenewedMarker,
} from './renewSessionRouting'

describe('getRenewSessionReturnTo', () => {
  it.each([
    ['/portal', '/portal'],
    ['/portal/records/5/indication?tab=1', '/portal/records/5/indication?tab=1'],
    ['/portal?x=1#answers', '/portal?x=1#answers'],
  ])('keeps the portal path %s', (returnTo, expected) => {
    expect(getRenewSessionReturnTo(returnTo)).toBe(expected)
  })

  it.each([
    undefined,
    '',
    '/auth/sign-in',
    '/portal-help',
    '/',
    'https://example.com/portal',
    '//example.com/portal',
    '/\\example.com/portal',
    '/\t/example.com/portal',
    '/.//example.com',
    'javascript:alert(1)',
  ])('falls back to /portal for %s', (returnTo) => {
    expect(getRenewSessionReturnTo(returnTo)).toBe('/portal')
  })

  it('strips the renewal marker', () => {
    expect(getRenewSessionReturnTo('/portal/records?_session_renewed=1&page=2')).toBe(
      '/portal/records?page=2',
    )
  })
})

describe('session renewed marker', () => {
  it('adds and removes the marker without touching the rest of the URL', () => {
    const marked = withSessionRenewedMarker('/portal/records?page=2#top')

    expect(marked).toBe('/portal/records?page=2&_session_renewed=1#top')
    expect(withoutSessionRenewedMarker(marked)).toBe('/portal/records?page=2#top')
  })
})

describe('buildRenewSessionHref', () => {
  it('encodes a safe returnTo', () => {
    expect(buildRenewSessionHref('/portal/records?page=2')).toBe(
      '/auth/renew-session?returnTo=%2Fportal%2Frecords%3Fpage%3D2',
    )
  })

  it('marks an attempted renewal', () => {
    expect(buildRenewSessionHref('/portal', { attempted: true })).toBe(
      '/auth/renew-session?returnTo=%2Fportal&attempted=1',
    )
  })
})
