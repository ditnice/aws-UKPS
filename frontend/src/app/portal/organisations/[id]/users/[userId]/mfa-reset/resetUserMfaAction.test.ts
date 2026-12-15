import { revalidatePath } from 'next/cache'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { resetUserMfa } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { clearStepUpToken, getStepUpToken } from '@/lib/auth/step-up/stepUpToken'
import { redirect, RedirectType } from '@/test-utils/nextNavigation'

import { buildViewUserDetailsHref } from '../details/navigation'

import { buildConfirmResetUsersMfaHref } from './navigations'
import { resetUserMfaAction } from './resetUserMfaAction'

vi.mock('next/cache', () => ({ revalidatePath: vi.fn() }))
vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/client/generated', () => ({ resetUserMfa: vi.fn() }))
vi.mock('@/client/server-api', () => ({ createServerApiClient: vi.fn() }))
vi.mock('@/lib/auth/step-up/stepUpToken', () => ({
  clearStepUpToken: vi.fn(),
  getStepUpToken: vi.fn(),
}))

type ResetUserMfaResult = Awaited<ReturnType<typeof resetUserMfa>>
type ServerApiClient = Awaited<ReturnType<typeof createServerApiClient>>

const client = {} as ServerApiClient

const path = buildConfirmResetUsersMfaHref({ organisationId: 12, userId: 34 })
const confirmIdentityHref = getConfirmIdentityPageHref({ returnTo: path, reason: 'expired' })

const mockReset = (result: Partial<ResetUserMfaResult>) =>
  vi.mocked(resetUserMfa).mockResolvedValue(result as ResetUserMfaResult)

beforeEach(() => {
  vi.mocked(createServerApiClient).mockResolvedValue(client)
  vi.mocked(getStepUpToken).mockResolvedValue('token')
  mockReset({ data: { recoveryEmailSent: true }, response: new Response() })
})

describe('resetUserMfaAction', () => {
  it.each([
    { recoveryEmailSent: true, outcome: 'emailSent' },
    { recoveryEmailSent: false, outcome: 'emailNotSent' },
  ] as const)(
    'revalidates the user details then redirects with $outcome when recoveryEmailSent is $recoveryEmailSent',
    async ({ recoveryEmailSent, outcome }) => {
      mockReset({ data: { recoveryEmailSent }, response: new Response() })

      await expect(resetUserMfaAction({ organisationId: 12, userId: 34 })).rejects.toThrow()

      expect(resetUserMfa).toHaveBeenCalledExactlyOnceWith({
        client,
        path: { userId: 34 },
        headers: { 'X-Step-Up-Token': 'token' },
      })
      expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
      expect(revalidatePath).toHaveBeenCalledExactlyOnceWith(
        buildViewUserDetailsHref({ organisationId: 12, userId: 34 }),
      )
      expect(redirect).toHaveBeenCalledExactlyOnceWith(
        buildViewUserDetailsHref({ organisationId: 12, userId: 34, mfaReset: outcome }),
        RedirectType.replace,
      )
      expect(vi.mocked(revalidatePath).mock.invocationCallOrder[0]).toBeLessThan(
        vi.mocked(redirect).mock.invocationCallOrder[0],
      )
    },
  )

  it.each([
    { organisationId: 0, userId: 34 },
    { organisationId: 12, userId: -1 },
    { organisationId: 12, userId: 1.5 },
  ])('rejects invalid ids %o before calling the backend', async (args) => {
    expect(await resetUserMfaAction(args)).toEqual({ status: 'error' })
    expect(resetUserMfa).not.toHaveBeenCalled()
    expect(revalidatePath).not.toHaveBeenCalled()
    expect(redirect).not.toHaveBeenCalled()
  })

  it('asks the user to confirm their identity again when the token has gone', async () => {
    vi.mocked(getStepUpToken).mockResolvedValue(undefined)

    await expect(resetUserMfaAction({ organisationId: 12, userId: 34 })).rejects.toThrow()

    expect(resetUserMfa).not.toHaveBeenCalled()
    expect(redirect).toHaveBeenCalledExactlyOnceWith(confirmIdentityHref, RedirectType.replace)
  })

  it('drops a rejected token and asks the user to confirm their identity again', async () => {
    mockReset({
      error: { status: 403, type: 'urn:ukps:problem:reauthentication-required' },
      response: new Response(null, { status: 403 }),
    })

    await expect(resetUserMfaAction({ organisationId: 12, userId: 34 })).rejects.toThrow()

    expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
    expect(revalidatePath).not.toHaveBeenCalled()
    expect(redirect).toHaveBeenCalledExactlyOnceWith(confirmIdentityHref, RedirectType.replace)
  })

  it.each([
    ['a 500', new Response(null, { status: 500 })],
    ['a 502', new Response(null, { status: 502 })],
    ['no response', undefined],
  ])('drops the used token and says the outcome is unknown on %s', async (_, response) => {
    mockReset({ error: {}, response })

    await expect(resetUserMfaAction({ organisationId: 12, userId: 34 })).rejects.toThrow()

    expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
    expect(redirect).toHaveBeenCalledExactlyOnceWith(
      getConfirmIdentityPageHref({ returnTo: path, reason: 'unknownOutcome' }),
      RedirectType.replace,
    )
  })

  it('drops the used token and returns to the user details when they have no sign-in account', async () => {
    mockReset({
      error: { status: 409, type: 'urn:ukps:problem:sign-in-account-not-found' },
      response: new Response(null, { status: 409 }),
    })

    await expect(resetUserMfaAction({ organisationId: 12, userId: 34 })).rejects.toThrow()

    expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
    expect(redirect).toHaveBeenCalledExactlyOnceWith(
      buildViewUserDetailsHref({ organisationId: 12, userId: 34, mfaReset: 'noSignInAccount' }),
      RedirectType.replace,
    )
  })

  it.each([403, 404, 409])('returns an error and keeps the token on a %s', async (status) => {
    mockReset({ error: { status }, response: new Response(null, { status }) })

    expect(await resetUserMfaAction({ organisationId: 12, userId: 34 })).toEqual({
      status: 'error',
    })
    expect(clearStepUpToken).not.toHaveBeenCalled()
    expect(revalidatePath).not.toHaveBeenCalled()
    expect(redirect).not.toHaveBeenCalled()
  })
})
