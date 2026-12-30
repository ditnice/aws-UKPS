import { beforeEach, describe, expect, it, vi } from 'vitest'

import { setSignInMfaChallengeAction } from './setSignInMfaChallengeAction'
import { getSignInMfaChallenge, signInMfaChallengeCookieName } from './signInMfaChallenge'

const mocks = vi.hoisted(() => ({
  cookieGet: vi.fn(),
  cookieSet: vi.fn(),
}))

vi.mock('next/headers', () => ({
  cookies: async () => ({ get: mocks.cookieGet, set: mocks.cookieSet }),
}))

beforeEach(() => {
  vi.resetAllMocks()
})

describe('setSignInMfaChallengeAction', () => {
  it('writes the username and session to an httpOnly cookie', async () => {
    await setSignInMfaChallengeAction({ username: 'name@example.com', session: 'test-session' })

    expect(mocks.cookieSet).toHaveBeenCalledWith(
      signInMfaChallengeCookieName,
      JSON.stringify({ username: 'name@example.com', session: 'test-session' }),
      {
        httpOnly: true,
        secure: true,
        sameSite: 'lax',
        path: '/auth/sign-in',
        maxAge: 60 * 15,
      },
    )
  })

  it('keeps whether MFA can be reset', async () => {
    const challenge = { username: 'name@example.com', session: 'test-session', canResetMfa: true }
    await setSignInMfaChallengeAction(challenge)
    mocks.cookieGet.mockReturnValue({ value: mocks.cookieSet.mock.calls[0]?.[1] })

    await expect(getSignInMfaChallenge()).resolves.toEqual(challenge)
  })

  it('rejects an empty session', async () => {
    await expect(
      setSignInMfaChallengeAction({ username: 'name@example.com', session: '' }),
    ).rejects.toThrow()
    expect(mocks.cookieSet).not.toHaveBeenCalled()
  })
})

describe('getSignInMfaChallenge', () => {
  it('reads the username and session from the cookie', async () => {
    mocks.cookieGet.mockReturnValue({
      value: JSON.stringify({ username: 'name@example.com', session: 'test-session' }),
    })

    await expect(getSignInMfaChallenge()).resolves.toEqual({
      username: 'name@example.com',
      session: 'test-session',
    })
    expect(mocks.cookieGet).toHaveBeenCalledWith(signInMfaChallengeCookieName)
  })

  it.each([
    ['missing', undefined],
    ['not JSON', { value: 'not-json' }],
    ['missing the session', { value: JSON.stringify({ username: 'name@example.com' }) }],
  ])('returns null when the cookie is %s', async (_, cookie) => {
    mocks.cookieGet.mockReturnValue(cookie)

    await expect(getSignInMfaChallenge()).resolves.toBeNull()
  })
})
