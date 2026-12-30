import { describe, expect, it, vi } from 'vitest'

import { notFoundError } from '@/test-utils/nextNavigation'

import { buildResendInvitationHref, parseTypedProps } from './navigation'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

describe('parseTypedProps', () => {
  it('maps valid params to typed props', () => {
    expect(parseTypedProps({ id: '12', userId: '34' })).toEqual({ organisationId: 12, userId: 34 })
  })

  it.each([
    ['organisation id', { id: 'abc', userId: '34' }],
    ['user id', { id: '12', userId: '-1' }],
  ])('throws not found for an invalid %s', (_, params) => {
    expect(() => parseTypedProps(params)).toThrow(notFoundError)
  })
})

describe('buildResendInvitationHref', () => {
  it('builds the resend invitation href', () => {
    expect(buildResendInvitationHref({ organisationId: 12, userId: 34 })).toBe(
      '/portal/organisations/12/users/34/resend-invitation',
    )
  })
})
