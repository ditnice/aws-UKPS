import { beforeEach, describe, expect, it, vi } from 'vitest'

import { completeReauthentication } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { setStepUpToken } from '@/lib/auth/step-up/stepUpToken'

import { clearStepUpChallenge, getStepUpChallenge } from './challenge'
import { completeReauthenticationAction } from './completeReauthenticationAction'
import { tooManyRequestsMessage, unexpectedErrorMessage } from './confirmIdentityShared'

vi.mock('server-only', () => ({}))
vi.mock('@/client/generated', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/client/generated')>()),
  completeReauthentication: vi.fn(),
}))
vi.mock('@/client/server-api', () => ({ createServerApiClient: vi.fn() }))
vi.mock('@/lib/auth/step-up/stepUpToken', () => ({ setStepUpToken: vi.fn() }))
vi.mock('./challenge', () => ({ getStepUpChallenge: vi.fn(), clearStepUpChallenge: vi.fn() }))
vi.mock('next/navigation', () => ({
  redirect: vi.fn((url: string) => {
    throw new Error(`NEXT_REDIRECT:${url}`)
  }),
}))

const client = { name: 'api-client' }
const stepUpToken = { stepUpToken: 'token', expiresAt: '2026-12-03T12:05:00Z' }

const formData = (values: Record<string, string>) => {
  const data = new FormData()
  for (const [key, value] of Object.entries(values)) data.set(key, value)
  return data
}

const run = (values: Record<string, string> = { code: '123 456', returnTo: '/portal/x' }) =>
  completeReauthenticationAction(undefined, formData(values))

const apiFailure = (status: number, error: unknown = { title: 'x' }) =>
  vi.mocked(completeReauthentication).mockResolvedValue({
    data: undefined,
    error,
    response: new Response(null, { status }),
  } as never)

describe('completeReauthenticationAction', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(createServerApiClient).mockResolvedValue(client as never)
    vi.mocked(getStepUpChallenge).mockResolvedValue({
      authenticationSession: 'session',
      challengeType: 'MultiFactorAuthenticationRequired',
    })
    vi.mocked(completeReauthentication).mockResolvedValue({ data: stepUpToken } as never)
  })

  it('answers the challenge, keeps the step-up token and returns the user', async () => {
    await expect(run()).rejects.toThrow('NEXT_REDIRECT:/portal/x')

    expect(completeReauthentication).toHaveBeenCalledWith({
      client,
      body: { authenticationSession: 'session', code: '123456' },
    })
    expect(setStepUpToken).toHaveBeenCalledWith(stepUpToken)
    expect(clearStepUpChallenge).toHaveBeenCalled()
  })

  it('starts again from the password when there is no challenge', async () => {
    vi.mocked(getStepUpChallenge).mockResolvedValue(null)

    await expect(run()).rejects.toThrow(
      'NEXT_REDIRECT:/portal/user/me/confirm-identity?returnTo=%2Fportal%2Fx',
    )
    expect(completeReauthentication).not.toHaveBeenCalled()
  })

  it('shows a field error, without calling the API, when the code is not 6 digits', async () => {
    const state = await run({ code: '12', returnTo: '/portal/x' })

    expect(completeReauthentication).not.toHaveBeenCalled()
    expect(JSON.stringify(state.errorMap)).toContain('Enter a 6-digit security code')
  })

  it('shows a wrong code on the code field', async () => {
    apiFailure(400, { errors: { Code: ['The supplied authentication code is invalid'] } })

    const state = await run()

    expect(state.errorMap).toEqual({
      onServer: { fields: { code: ['The supplied authentication code is invalid'] } },
    })
    expect(state.values).toEqual({ code: '' })
    expect(setStepUpToken).not.toHaveBeenCalled()
  })

  it.each([
    [429, tooManyRequestsMessage],
    [500, unexpectedErrorMessage],
  ])('shows a form error for a %s response', async (status, message) => {
    apiFailure(status)

    const state = await run()

    expect(state.errors).toEqual([message])
    expect(setStepUpToken).not.toHaveBeenCalled()
    expect(clearStepUpChallenge).not.toHaveBeenCalled()
  })
})
