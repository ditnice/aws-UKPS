import { describe, expect, it, vi } from 'vitest'

import { notFoundError } from '@/test-utils/nextNavigation'

import { buildConfirmResetUsersMfaHref, parseTypedProps } from './navigations'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

describe('parseTypedProps', () => {
  it('maps valid params to typed props', () => {
    expect(parseTypedProps({ id: '12', userId: '34' })).toEqual({
      organisationId: 12,
      userId: 34,
    })
  })

  it.each([
    ['a non-numeric organisation id', { id: 'abc', userId: '34' }],
    ['a non-numeric user id', { id: '12', userId: 'abc' }],
    ['a zero organisation id', { id: '0', userId: '34' }],
    ['a negative user id', { id: '12', userId: '-1' }],
    ['a decimal user id', { id: '12', userId: '1.5' }],
  ])('throws not found for %s', (_, params) => {
    expect(() => parseTypedProps(params)).toThrow(notFoundError)
  })
})

describe('buildConfirmResetUsersMfaHref', () => {
  it('builds the mfa reset href', () => {
    expect(buildConfirmResetUsersMfaHref({ organisationId: 12, userId: 34 })).toBe(
      '/portal/organisations/12/users/34/mfa-reset',
    )
  })
})
