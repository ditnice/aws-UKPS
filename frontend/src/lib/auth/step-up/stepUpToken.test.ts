import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { validateStepUpToken } from '@/client/generated'
import type { ProblemDetails } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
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
vi.mock('@/client/generated', () => ({ validateStepUpToken: vi.fn() }))
vi.mock('@/client/server-api', () => ({ createServerApiClient: vi.fn() }))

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
  type ValidateResult = Awaited<ReturnType<typeof validateStepUpToken>>

  const client = {} as Awaited<ReturnType<typeof createServerApiClient>>

  const mockValidate = (result: { response?: Response; error?: ProblemDetails }) =>
    vi.mocked(validateStepUpToken).mockResolvedValue(result as ValidateResult)

  const expectConfirmIdentityRedirect = () =>
    expect(redirect).toHaveBeenCalledExactlyOnceWith(
      getConfirmIdentityPageHref({ returnTo: path }),
      RedirectType.replace,
    )

  beforeEach(() => {
    vi.mocked(createServerApiClient).mockResolvedValue(client)
    cookieStore.get.mockReturnValue({ value: 'token' })
  })

  it('allows a user whose token the backend accepts', async () => {
    mockValidate({ response: new Response(null, { status: 204 }) })

    await requireStepUp({ returnTo: path })

    expect(cookieStore.get).toHaveBeenCalledWith(stepUpTokenCookieName)
    expect(validateStepUpToken).toHaveBeenCalledExactlyOnceWith({
      client,
      headers: { 'X-Step-Up-Token': 'token' },
    })
    expect(redirect).not.toHaveBeenCalled()
  })

  it('sends the user to confirm their identity when the backend rejects the token', async () => {
    mockValidate({
      response: new Response(null, { status: 403 }),
      error: { status: 403, type: 'urn:ukps:problem:reauthentication-required' },
    })

    await expect(requireStepUp({ returnTo: path })).rejects.toThrow()

    expectConfirmIdentityRedirect()
  })

  it.each([
    ['fails', { response: new Response(null, { status: 500 }), error: { status: 500 } }],
    [
      'refuses for another reason',
      { response: new Response(null, { status: 403 }), error: { status: 403 } },
    ],
    ['cannot be reached', {}],
  ])('throws without redirecting when the backend %s', async (_, result) => {
    mockValidate(result)

    await expect(requireStepUp({ returnTo: path })).rejects.toThrow(
      'Could not validate the step-up token',
    )

    expect(redirect).not.toHaveBeenCalled()
  })

  it('sends a user without a token to confirm their identity', async () => {
    cookieStore.get.mockReturnValue(undefined)

    await expect(requireStepUp({ returnTo: path })).rejects.toThrow()

    expect(validateStepUpToken).not.toHaveBeenCalled()
    expectConfirmIdentityRedirect()
  })
})
