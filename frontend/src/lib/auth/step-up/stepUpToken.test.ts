import { afterEach, describe, expect, it, vi } from 'vitest'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { redirect, RedirectType } from '@/test-utils/nextNavigation'

import {
  clearStepUpToken,
  requireStepUp,
  setStepUpToken,
  stepUpTokenCookieName,
} from './stepUpToken'

const cookieStore = vi.hoisted(() => ({ get: vi.fn(), set: vi.fn(), delete: vi.fn() }))

vi.mock('server-only', () => ({}))
vi.mock('next/headers', () => ({ cookies: async () => cookieStore }))
vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

const path = '/portal/protected'

afterEach(() => {
  vi.useRealTimers()
})

describe('setStepUpToken', () => {
  it.each([
    ['2026-01-01T00:05:00Z', 300],
    ['2025-12-31T23:59:00Z', 0],
  ])('scopes the cookie to the path and the expiry %s', async (expiresAt, maxAge) => {
    vi.useFakeTimers({ now: new Date('2026-01-01T00:00:00Z') })

    await setStepUpToken({ token: 'token', expiresAt, path })

    expect(cookieStore.set).toHaveBeenCalledExactlyOnceWith(stepUpTokenCookieName, 'token', {
      httpOnly: true,
      secure: true,
      sameSite: 'strict',
      path,
      maxAge,
    })
  })
})

describe('clearStepUpToken', () => {
  it('deletes the cookie at the path it was set with', async () => {
    await clearStepUpToken({ path })

    expect(cookieStore.delete).toHaveBeenCalledExactlyOnceWith({
      name: stepUpTokenCookieName,
      path,
    })
  })
})

describe('requireStepUp', () => {
  it('allows a user who has a token', async () => {
    cookieStore.get.mockReturnValue({ value: 'token' })

    await requireStepUp({ returnTo: path })

    expect(cookieStore.get).toHaveBeenCalledWith(stepUpTokenCookieName)
    expect(redirect).not.toHaveBeenCalled()
  })

  it('sends a user without a token to confirm their identity', async () => {
    await expect(requireStepUp({ returnTo: path })).rejects.toThrow()

    expect(redirect).toHaveBeenCalledExactlyOnceWith(
      getConfirmIdentityPageHref({ returnTo: path }),
      RedirectType.replace,
    )
  })
})
