import { describe, expect, it } from 'vitest'

import {
  createAccountRecoveryHref,
  parseAccountRecoveryArgs,
  type SearchParams,
} from './navigation'

const parse = (searchParams: SearchParams) =>
  parseAccountRecoveryArgs({ searchParams: Promise.resolve(searchParams) })

describe('createAccountRecoveryHref', () => {
  it('returns the plain path by default', () => {
    expect(createAccountRecoveryHref()).toBe('/auth/account-recovery')
  })

  it('flags an exceeded password reset limit in the query string', () => {
    expect(createAccountRecoveryHref({ numberOfPasswordResetRequestsExceeded: true })).toBe(
      '/auth/account-recovery?numberOfPasswordResetRequestsExceeded=true',
    )
  })
})

describe('parseAccountRecoveryArgs', () => {
  it('round-trips the args built into the href', async () => {
    const args = { numberOfPasswordResetRequestsExceeded: true } as const
    const query = new URL(createAccountRecoveryHref(args), 'http://localhost').searchParams

    expect(await parse(Object.fromEntries(query))).toEqual(args)
  })

  it.each(['TRUE', 'True'])('treats %s as true', async (value) => {
    expect(await parse({ numberOfPasswordResetRequestsExceeded: value })).toEqual({
      numberOfPasswordResetRequestsExceeded: true,
    })
  })

  it('uses the first value when the param repeats', async () => {
    expect(await parse({ numberOfPasswordResetRequestsExceeded: ['true', 'false'] })).toEqual({
      numberOfPasswordResetRequestsExceeded: true,
    })
  })

  it.each([
    {},
    { numberOfPasswordResetRequestsExceeded: 'false' },
    { numberOfPasswordResetRequestsExceeded: 'yes' },
  ])('leaves the flag unset for %o', async (searchParams) => {
    expect(await parse(searchParams)).toEqual({
      numberOfPasswordResetRequestsExceeded: undefined,
    })
  })
})
