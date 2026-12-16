import { revalidatePath } from 'next/cache'
import { redirect, RedirectType } from 'next/navigation'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { resetUserMfa } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'

import { buildViewUserDetailsHref } from '../details/navigation'

import { resetUserMfaAction } from './resetUserMfaAction'

vi.mock('next/cache', () => ({ revalidatePath: vi.fn() }))
vi.mock('next/navigation', async (importOriginal) => ({
  ...(await importOriginal<typeof import('next/navigation')>()),
  redirect: vi.fn(),
}))
vi.mock('@/client/generated', () => ({ resetUserMfa: vi.fn() }))
vi.mock('@/client/server-api', () => ({ createServerApiClient: vi.fn() }))

type ResetUserMfaResult = Awaited<ReturnType<typeof resetUserMfa>>
type ServerApiClient = Awaited<ReturnType<typeof createServerApiClient>>

const client = {} as ServerApiClient

const mockReset = (result: Partial<ResetUserMfaResult>) =>
  vi.mocked(resetUserMfa).mockResolvedValue(result as ResetUserMfaResult)

beforeEach(() => {
  vi.mocked(createServerApiClient).mockResolvedValue(client)
  mockReset({ data: { recoveryEmailSent: true } })
})

describe('resetUserMfaAction', () => {
  it.each([
    { recoveryEmailSent: true, outcome: 'emailSent' },
    { recoveryEmailSent: false, outcome: 'emailNotSent' },
  ] as const)(
    'revalidates the user details then redirects with $outcome when recoveryEmailSent is $recoveryEmailSent',
    async ({ recoveryEmailSent, outcome }) => {
      mockReset({ data: { recoveryEmailSent } })

      await resetUserMfaAction({ organisationId: 12, userId: 34 })

      expect(resetUserMfa).toHaveBeenCalledExactlyOnceWith({ client, path: { userId: 34 } })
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

  it('returns an error without revalidating when the backend fails', async () => {
    mockReset({ error: {} })

    expect(await resetUserMfaAction({ organisationId: 12, userId: 34 })).toEqual({
      status: 'error',
    })
    expect(revalidatePath).not.toHaveBeenCalled()
    expect(redirect).not.toHaveBeenCalled()
  })
})
