import { beforeEach, describe, expect, it, vi } from 'vitest'

import { requestMfaReset } from '@/client/generated'
import { errorMessages } from '@/lib/form/errorMessages'
import { redirect } from '@/test-utils/nextNavigation'

import { buildMfaResetRequestedHref } from '../reset-requested/navigation'

import { requestMfaResetAction } from './requestMfaResetAction'
import { getSignInMfaChallenge } from './signInMfaChallenge'

const apiClient = vi.hoisted(() => ({ name: 'api-client' }))

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/client/generated', () => ({ requestMfaReset: vi.fn() }))
vi.mock('@/client/server-api', () => ({ createPublicServerApiClient: () => apiClient }))
vi.mock('./signInMfaChallenge', () => ({ getSignInMfaChallenge: vi.fn() }))

const givenApiResult = (result: { error: unknown; response?: Response }) =>
  vi
    .mocked(requestMfaReset)
    .mockResolvedValue(result as unknown as Awaited<ReturnType<typeof requestMfaReset>>)

beforeEach(() => {
  vi.mocked(requestMfaReset).mockReset()
  vi.mocked(getSignInMfaChallenge).mockResolvedValue({
    username: 'name@example.com',
    session: 'test-session',
  })
})

describe('requestMfaResetAction', () => {
  it('requests a reset for the user signing in, then redirects', async () => {
    givenApiResult({ error: undefined, response: new Response() })

    await expect(requestMfaResetAction()).rejects.toThrow('NEXT_REDIRECT')

    expect(requestMfaReset).toHaveBeenCalledWith({
      client: apiClient,
      body: { email: 'name@example.com' },
    })
    expect(redirect).toHaveBeenCalledWith(buildMfaResetRequestedHref())
  })

  it('tells the user to sign in again without the challenge cookie', async () => {
    vi.mocked(getSignInMfaChallenge).mockResolvedValue(null)

    await expect(requestMfaResetAction()).resolves.toEqual({
      error: errorMessages.mfaResetSignInExpired,
    })
    expect(requestMfaReset).not.toHaveBeenCalled()
  })

  it.each([
    ['rejected', { error: { status: 400 }, response: new Response(null, { status: 400 }) }],
    ['failed with no body', { error: undefined, response: new Response(null, { status: 500 }) }],
    ['unreachable', { error: new Error('network') }],
  ])('returns an error when the request is %s', async (_, result) => {
    givenApiResult(result)

    await expect(requestMfaResetAction()).resolves.toEqual({
      error: errorMessages.mfaResetRequestFailed,
    })
    expect(redirect).not.toHaveBeenCalled()
  })
})
