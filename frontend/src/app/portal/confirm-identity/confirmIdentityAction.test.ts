import { beforeEach, describe, expect, it, vi } from 'vitest'

import { completeReauthentication } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { setStepUpToken } from '@/lib/auth/step-up/stepUpToken'
import { redirect, RedirectType } from '@/test-utils/nextNavigation'

import { confirmIdentityAction, type ConfirmIdentityActionArgs } from './confirmIdentityAction'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/client/generated', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/client/generated')>()),
  completeReauthentication: vi.fn(),
}))
vi.mock('@/client/server-api', () => ({ createServerApiClient: vi.fn() }))
vi.mock('@/lib/auth/step-up/stepUpToken', () => ({ setStepUpToken: vi.fn() }))

type CompleteResult = Awaited<ReturnType<typeof completeReauthentication>>

const client = {} as Awaited<ReturnType<typeof createServerApiClient>>
const token = { stepUpToken: 'token', expiresAt: '2026-01-01T00:05:00Z' }
const args: ConfirmIdentityActionArgs = {
  authenticationSession: 'session',
  challengeType: 'MultiFactorAuthenticationRequired',
  code: '123 456',
  returnTo: '/portal/protected?tab=a',
}

const mockComplete = (result: Partial<CompleteResult>) =>
  vi.mocked(completeReauthentication).mockResolvedValue(result as CompleteResult)

beforeEach(() => {
  vi.mocked(createServerApiClient).mockResolvedValue(client)
  mockComplete({ data: token })
})

describe('confirmIdentityAction', () => {
  it('stores the token for the protected page, then returns there', async () => {
    await expect(confirmIdentityAction(args)).rejects.toThrow()

    expect(completeReauthentication).toHaveBeenCalledExactlyOnceWith({
      client,
      body: {
        authenticationSession: 'session',
        challengeType: 'MultiFactorAuthenticationRequired',
        code: '123456',
      },
    })
    expect(setStepUpToken).toHaveBeenCalledExactlyOnceWith({
      token: token.stepUpToken,
      expiresAt: token.expiresAt,
      path: '/portal/protected',
    })
    expect(redirect).toHaveBeenCalledExactlyOnceWith(args.returnTo, RedirectType.replace)
  })

  it.each([
    [400, 'invalidCode'],
    [429, 'tooManyRequests'],
    [500, 'error'],
  ])('maps a %s response to %s without storing a token', async (status, expected) => {
    mockComplete({ data: undefined, response: new Response(null, { status }) })

    expect(await confirmIdentityAction(args)).toEqual({ status: expected })
    expect(setStepUpToken).not.toHaveBeenCalled()
    expect(redirect).not.toHaveBeenCalled()
  })

  it.each([
    { returnTo: 'https://evil.example/portal/a' },
    { returnTo: '/auth/sign-in' },
    { returnTo: '/portal/x;Path=/;Domain=example.com' },
    { code: 'abc' },
    { authenticationSession: '' },
  ])('rejects %o before calling the backend', async (override) => {
    expect(await confirmIdentityAction({ ...args, ...override })).toEqual({ status: 'error' })
    expect(completeReauthentication).not.toHaveBeenCalled()
  })
})
