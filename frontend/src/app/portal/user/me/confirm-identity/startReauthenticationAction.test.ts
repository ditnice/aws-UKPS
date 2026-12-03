import { beforeEach, describe, expect, it, vi } from 'vitest'

import { startReauthentication } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'

import { setStepUpChallenge } from './challenge'
import {
  noMfaMethodMessage,
  tooManyRequestsMessage,
  unexpectedErrorMessage,
} from './confirmIdentityShared'
import { startReauthenticationAction } from './startReauthenticationAction'

vi.mock('server-only', () => ({}))
vi.mock('@/client/generated', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/client/generated')>()),
  startReauthentication: vi.fn(),
}))
vi.mock('@/client/server-api', () => ({ createServerApiClient: vi.fn() }))
vi.mock('./challenge', () => ({ setStepUpChallenge: vi.fn() }))
vi.mock('next/navigation', () => ({
  redirect: vi.fn((url: string) => {
    throw new Error(`NEXT_REDIRECT:${url}`)
  }),
}))

const client = { name: 'api-client' }
const challenge = {
  authenticationSession: 'session',
  challengeType: 'SmsMultiFactorAuthenticationRequired',
}

const formData = (values: Record<string, string>) => {
  const data = new FormData()
  for (const [key, value] of Object.entries(values)) data.set(key, value)
  return data
}

const run = (values: Record<string, string> = { password: 'secret', returnTo: '/portal/x' }) =>
  startReauthenticationAction(undefined, formData(values))

const apiFailure = (status: number, error: unknown = { title: 'x' }) =>
  vi.mocked(startReauthentication).mockResolvedValue({
    data: undefined,
    error,
    response: new Response(null, { status }),
  } as never)

describe('startReauthenticationAction', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(createServerApiClient).mockResolvedValue(client as never)
    vi.mocked(startReauthentication).mockResolvedValue({ data: challenge } as never)
  })

  it('checks the password, keeps the challenge and goes to the code step', async () => {
    await expect(run()).rejects.toThrow(
      'NEXT_REDIRECT:/portal/user/me/confirm-identity?step=code&returnTo=%2Fportal%2Fx',
    )

    expect(startReauthentication).toHaveBeenCalledWith({ client, body: { password: 'secret' } })
    expect(setStepUpChallenge).toHaveBeenCalledWith(challenge)
  })

  it('returns to My details when returnTo is not a path on this site', async () => {
    await expect(run({ password: 'secret', returnTo: '//evil.example' })).rejects.toThrow(
      'returnTo=%2Fportal%2Fuser%2Fme',
    )
  })

  it('shows a field error, without calling the API, when the password is empty', async () => {
    const state = await run({ password: '', returnTo: '/portal/x' })

    expect(startReauthentication).not.toHaveBeenCalled()
    expect(JSON.stringify(state.errorMap)).toContain('Enter your current password')
  })

  it('shows the wrong password on the password field and never echoes it', async () => {
    apiFailure(400, { errors: { Password: ['The password is incorrect'] } })

    const state = await run()

    expect(state.errorMap).toEqual({
      onServer: { fields: { password: ['The password is incorrect'] } },
    })
    expect(state.errors).toEqual([])
    expect(state.values).toEqual({ password: '' })
    expect(setStepUpChallenge).not.toHaveBeenCalled()
  })

  it.each([
    [403, noMfaMethodMessage],
    [429, tooManyRequestsMessage],
    [500, unexpectedErrorMessage],
  ])('shows a form error for a %s response', async (status, message) => {
    apiFailure(status)

    const state = await run()

    expect(state.errors).toEqual([message])
    expect(setStepUpChallenge).not.toHaveBeenCalled()
  })
})
