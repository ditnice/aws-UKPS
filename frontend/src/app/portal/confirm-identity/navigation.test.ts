import { describe, expect, it, vi } from 'vitest'

import { notFoundError } from '@/test-utils/nextNavigation'

import { getConfirmIdentityPageHref, getPortalReturnTo, parseTypedPageParams } from './navigation'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

const returnTo = '/portal/protected?tab=a&b=c'

describe('confirm identity navigation', () => {
  it.each(['expired', 'unknownOutcome', 'codeNotSent', undefined] as const)(
    'round-trips returnTo with reason %s',
    async (reason) => {
      const url = new URL(getConfirmIdentityPageHref({ returnTo, reason }), 'http://localhost')

      expect(url.pathname).toBe('/portal/confirm-identity')
      expect(
        await parseTypedPageParams({
          searchParams: Promise.resolve(Object.fromEntries(url.searchParams)),
        }),
      ).toEqual({ returnTo, reason })
    },
  )

  it.each([
    'https://evil.example/portal/a',
    '//evil.example/portal/a',
    '/\\evil.example/portal/a',
    '/auth/sign-in',
    '/portal/x;Path=/',
  ])('leaves out unsafe returnTo %s', (value) => {
    const url = new URL(getConfirmIdentityPageHref({ returnTo: value }), 'http://localhost')

    expect(url.searchParams.has('returnTo')).toBe(false)
  })

  it('ignores an unknown reason', async () => {
    expect(
      await parseTypedPageParams({ searchParams: Promise.resolve({ returnTo, reason: 'other' }) }),
    ).toEqual({ returnTo, reason: undefined })
  })

  it('allows cookie separators in the query', () => {
    expect(getPortalReturnTo('/portal/a?b=c;d,e')).toBe('/portal/a?b=c;d,e')
  })

  it.each([
    ['missing', undefined],
    ['repeated', ['/portal/a', '/portal/b']],
    ['external', 'https://evil.example/portal/a'],
    ['protocol-relative', '//evil.example/portal/a'],
    ['outside the portal', '/auth/sign-in'],
    ['adding cookie attributes', '/portal/x;Path=/;Domain=example.com'],
    ['adding another cookie', '/portal/x,other=value'],
    ['outside the portal after normalising', '/portal/../auth/sign-in'],
  ])('throws not found when returnTo is %s', async (_, value) => {
    await expect(
      parseTypedPageParams({ searchParams: Promise.resolve({ returnTo: value }) }),
    ).rejects.toThrow(notFoundError)
  })
})
