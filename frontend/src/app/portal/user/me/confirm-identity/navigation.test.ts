import { describe, expect, it } from 'vitest'

import { buildConfirmIdentityHref, parseTypedParamsFromSearchParams } from './navigation'

describe('buildConfirmIdentityHref', () => {
  it('links to the password step with the encoded returnTo', () => {
    expect(buildConfirmIdentityHref({ returnTo: '/portal/user/me/update-mfa?x=1' })).toBe(
      '/portal/user/me/confirm-identity?returnTo=%2Fportal%2Fuser%2Fme%2Fupdate-mfa%3Fx%3D1',
    )
  })

  it('links to the code step', () => {
    expect(buildConfirmIdentityHref({ returnTo: '/portal', step: 'code' })).toBe(
      '/portal/user/me/confirm-identity?step=code&returnTo=%2Fportal',
    )
  })
})

describe('parseTypedParamsFromSearchParams', () => {
  it('reads a safe returnTo and the code step', () => {
    expect(parseTypedParamsFromSearchParams({ returnTo: '/portal/x', step: 'code' })).toEqual({
      returnTo: '/portal/x',
      step: 'code',
    })
  })

  it.each([undefined, '//evil.example', 'https://evil.example', ['/portal/a', '/portal/b']])(
    'falls back to My details for returnTo %o',
    (returnTo) => {
      expect(parseTypedParamsFromSearchParams({ returnTo }).returnTo).toBe('/portal/user/me')
    },
  )

  it.each([undefined, 'password', ['code']])('treats step %o as the password step', (step) => {
    expect(parseTypedParamsFromSearchParams({ returnTo: '/portal', step }).step).toBeUndefined()
  })
})
