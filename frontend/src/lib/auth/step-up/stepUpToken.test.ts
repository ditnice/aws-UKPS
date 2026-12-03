import { beforeEach, describe, expect, it, vi } from 'vitest'

import { stepUpTokenCookieName } from './constants'
import {
  clearStepUpTokenIfSpent,
  getStepUpToken,
  hasStepUpToken,
  setStepUpToken,
} from './stepUpToken'

vi.mock('server-only', () => ({}))

const cookieStore = { get: vi.fn(), set: vi.fn(), delete: vi.fn() }
vi.mock('next/headers', () => ({ cookies: async () => cookieStore }))

const now = new Date('2026-12-03T12:00:00Z')

describe('step-up token cookie', () => {
  beforeEach(() => {
    vi.resetAllMocks()
    vi.useFakeTimers({ now })
  })

  describe('setStepUpToken', () => {
    it('stores the token in a strict httpOnly cookie that lasts until it expires', async () => {
      await setStepUpToken({
        stepUpToken: 'token',
        expiresAt: new Date(now.getTime() + 300_000).toISOString(),
      })

      expect(cookieStore.set).toHaveBeenCalledWith(stepUpTokenCookieName, 'token', {
        httpOnly: true,
        secure: true,
        sameSite: 'strict',
        path: '/',
        maxAge: 300,
      })
    })

    it('keeps the cookie for at least 30 seconds, in case the clocks differ', async () => {
      await setStepUpToken({
        stepUpToken: 'token',
        expiresAt: new Date(now.getTime() - 60_000).toISOString(),
      })

      expect(cookieStore.set.mock.calls[0][2]).toMatchObject({ maxAge: 30 })
    })

    it('falls back to 5 minutes when the expiry cannot be read', async () => {
      await setStepUpToken({ stepUpToken: 'token', expiresAt: 'not a date' })

      expect(cookieStore.set.mock.calls[0][2]).toMatchObject({ maxAge: 300 })
    })
  })

  describe('hasStepUpToken', () => {
    it.each([
      [{ value: 'token' }, true],
      [{ value: '' }, false],
      [undefined, false],
    ])('for cookie %o returns %s', async (cookie, expected) => {
      cookieStore.get.mockReturnValue(cookie)

      await expect(hasStepUpToken()).resolves.toBe(expected)
      expect(cookieStore.get).toHaveBeenCalledWith(stepUpTokenCookieName)
    })
  })

  describe('getStepUpToken', () => {
    it.each([
      [{ value: 'token' }, 'token'],
      [{ value: '' }, undefined],
      [undefined, undefined],
    ])('for cookie %o returns %s', async (cookie, expected) => {
      cookieStore.get.mockReturnValue(cookie)

      await expect(getStepUpToken()).resolves.toBe(expected)
      expect(cookieStore.delete).not.toHaveBeenCalled()
    })
  })

  describe('clearStepUpTokenIfSpent', () => {
    it.each([200, 403])(
      'deletes the cookie after a %s, because the token is used up or invalid',
      async (status) => {
        await clearStepUpTokenIfSpent({ response: new Response(null, { status }) })

        expect(cookieStore.delete).toHaveBeenCalledWith({ name: stepUpTokenCookieName, path: '/' })
      },
    )

    it.each([400, 500, 504])(
      'keeps the cookie after a %s, because the token may not have been used',
      async (status) => {
        await clearStepUpTokenIfSpent({ response: new Response(null, { status }) })

        expect(cookieStore.delete).not.toHaveBeenCalled()
      },
    )

    it('keeps the cookie when there is no response', async () => {
      await clearStepUpTokenIfSpent({ response: undefined })

      expect(cookieStore.delete).not.toHaveBeenCalled()
    })
  })
})
