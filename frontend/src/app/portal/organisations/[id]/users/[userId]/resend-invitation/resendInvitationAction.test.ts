import { beforeEach, describe, expect, it, vi } from 'vitest'

import { resendOnboardingEmail } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { redirect, RedirectType } from '@/test-utils/nextNavigation'

import { buildUserActionHref } from '../../../_lib/userActionAlert'

import { resendInvitationAction } from './resendInvitationAction'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/client/generated', () => ({ resendOnboardingEmail: vi.fn() }))
vi.mock('@/client/server-api', () => ({ createServerApiClient: vi.fn() }))

type ResendResult = Awaited<ReturnType<typeof resendOnboardingEmail>>

const client = {} as Awaited<ReturnType<typeof createServerApiClient>>
const args = { organisationId: 12, userId: 34 }

const mockResend = (response: Response | undefined) =>
  vi.mocked(resendOnboardingEmail).mockResolvedValue({ response } as ResendResult)

beforeEach(() => {
  vi.mocked(createServerApiClient).mockResolvedValue(client)
})

describe('resendInvitationAction', () => {
  it('resends the invitation then redirects to the organisation', async () => {
    mockResend(new Response())

    await expect(resendInvitationAction(args)).rejects.toThrow()

    expect(resendOnboardingEmail).toHaveBeenCalledExactlyOnceWith({ client, path: args })
    expect(redirect).toHaveBeenCalledExactlyOnceWith(
      buildUserActionHref(12, { action: 'invited', userId: 34 }),
      RedirectType.replace,
    )
  })

  it.each([
    [404, 'error'],
    [409, 'setupNotPending'],
    [500, 'unknownOutcome'],
    [503, 'emailNotSent'],
    [504, 'unknownOutcome'],
  ])('maps a %s to %s', async (status, expected) => {
    mockResend(new Response(null, { status }))

    expect(await resendInvitationAction(args)).toEqual({ status: expected })
    expect(redirect).not.toHaveBeenCalled()
  })

  it('returns an unknown outcome when there is no response', async () => {
    mockResend(undefined)

    expect(await resendInvitationAction(args)).toEqual({ status: 'unknownOutcome' })
  })

  it.each([
    { organisationId: 0, userId: 34 },
    { organisationId: 12, userId: 1.5 },
  ])('rejects invalid ids %o before calling the backend', async (invalidArgs) => {
    expect(await resendInvitationAction(invalidArgs)).toEqual({ status: 'error' })
    expect(resendOnboardingEmail).not.toHaveBeenCalled()
  })
})
