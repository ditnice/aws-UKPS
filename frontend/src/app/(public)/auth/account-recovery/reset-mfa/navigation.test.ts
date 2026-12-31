import { describe, expect, it } from 'vitest'

import { createInvalidMfaResetLinkHref } from './invalid-link/navigation'
import { createResetMfaHref, parseResetMfaArgs, type SearchParams } from './navigation'
import { createResetMfaSuccessHref } from './success/navigation'

const parse = (searchParams: SearchParams) =>
  parseResetMfaArgs({ searchParams: Promise.resolve(searchParams) })

it('builds the path the recovery email links to', () => {
  expect(createResetMfaHref({ token: 'abc' })).toBe('/auth/account-recovery/reset-mfa?token=abc')
})

it('builds the outcome paths', () => {
  expect(createResetMfaSuccessHref()).toBe('/auth/account-recovery/reset-mfa/success')
  expect(createInvalidMfaResetLinkHref()).toBe('/auth/account-recovery/reset-mfa/invalid-link')
})

describe('parseResetMfaArgs', () => {
  it('round-trips a token that needs encoding', async () => {
    const token = 'a+b/c=&d'
    const query = new URL(createResetMfaHref({ token }), 'http://localhost').searchParams

    expect(await parse(Object.fromEntries(query))).toEqual({ token })
  })

  it('uses the first token when the param repeats', async () => {
    expect(await parse({ token: ['first', 'second'] })).toEqual({ token: 'first' })
  })

  it.each([{}, { token: '' }, { token: '  ' }])('has no token for %o', async (searchParams) => {
    expect(await parse(searchParams)).toEqual({ token: undefined })
  })
})
