import { beforeEach, describe, expect, it, vi } from 'vitest'

import { clearStepUpChallenge, getStepUpChallenge, setStepUpChallenge } from './challenge'

vi.mock('server-only', () => ({}))

const cookieStore = { get: vi.fn(), set: vi.fn(), delete: vi.fn() }
vi.mock('next/headers', () => ({ cookies: async () => cookieStore }))

const challenge = {
  authenticationSession: 'session',
  challengeType: 'SmsMultiFactorAuthenticationRequired',
} as const

describe('step-up challenge cookie', () => {
  beforeEach(() => vi.resetAllMocks())

  it('is stored httpOnly and only for the confirm-identity page', async () => {
    await setStepUpChallenge(challenge)

    expect(cookieStore.set).toHaveBeenCalledWith('step_up_challenge', JSON.stringify(challenge), {
      httpOnly: true,
      secure: true,
      sameSite: 'strict',
      path: '/portal/user/me/confirm-identity',
      maxAge: 900,
    })
  })

  it('is read back', async () => {
    cookieStore.get.mockReturnValue({ value: JSON.stringify(challenge) })

    await expect(getStepUpChallenge()).resolves.toEqual(challenge)
  })

  it.each([undefined, { value: 'not json' }, { value: '{"authenticationSession":""}' }])(
    'is null when missing or invalid (%o)',
    async (cookie) => {
      cookieStore.get.mockReturnValue(cookie)

      await expect(getStepUpChallenge()).resolves.toBeNull()
    },
  )

  it('is cleared', async () => {
    await clearStepUpChallenge()

    expect(cookieStore.delete).toHaveBeenCalledWith({
      name: 'step_up_challenge',
      path: '/portal/user/me/confirm-identity',
    })
  })
})
