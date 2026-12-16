import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { changePassword } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { clearAuthCookies } from '@/lib/auth/clearAuthCookies'
import { buildSignInHref } from '@/lib/auth/routing'
import { clearStepUpToken, getStepUpToken } from '@/lib/auth/step-up/stepUpToken'
import { redirect, RedirectType } from '@/test-utils/nextNavigation'

import { buildMyDetailsHref } from '../navigation'

import { changePasswordAction } from './changePasswordAction'
import { buildChangePasswordHref } from './navigations'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/client/generated', () => ({ changePassword: vi.fn() }))
vi.mock('@/client/server-api', () => ({ createServerApiClient: vi.fn() }))
vi.mock('@/lib/auth/clearAuthCookies', () => ({ clearAuthCookies: vi.fn() }))
vi.mock('@/lib/auth/step-up/stepUpToken', () => ({
  clearStepUpToken: vi.fn(),
  getStepUpToken: vi.fn(),
}))

type ChangePasswordResult = Awaited<ReturnType<typeof changePassword>>
type ServerApiClient = Awaited<ReturnType<typeof createServerApiClient>>

const client = {} as ServerApiClient
const args = { currentPassword: 'CurrentPassword123!', newPassword: 'NewPassword123!' }
const path = buildChangePasswordHref()
const confirmIdentityHref = getConfirmIdentityPageHref({ returnTo: path, reason: 'expired' })
const unknownOutcomeHref = getConfirmIdentityPageHref({ returnTo: path, reason: 'unknownOutcome' })
const myDetailsHref = buildMyDetailsHref()
const signInHref = buildSignInHref(myDetailsHref)

const mockChange = (result: Partial<ChangePasswordResult>) =>
  vi.mocked(changePassword).mockResolvedValue(result as ChangePasswordResult)

const expectTokenAndSessionKept = () => {
  expect(clearStepUpToken).not.toHaveBeenCalled()
  expect(clearAuthCookies).not.toHaveBeenCalled()
  expect(redirect).not.toHaveBeenCalled()
}

beforeEach(() => {
  vi.mocked(createServerApiClient).mockResolvedValue(client)
  vi.mocked(getStepUpToken).mockResolvedValue('token')
  mockChange({ response: new Response() })
})

describe('changePasswordAction', () => {
  it('changes the password, ends the session and redirects to sign in', async () => {
    await expect(changePasswordAction(args)).rejects.toThrow()

    expect(changePassword).toHaveBeenCalledExactlyOnceWith({
      client,
      body: args,
      headers: { 'X-Step-Up-Token': 'token' },
    })
    expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
    expect(clearAuthCookies).toHaveBeenCalledOnce()
    expect(redirect).toHaveBeenCalledExactlyOnceWith(signInHref, RedirectType.replace)
  })

  it.each([
    { ...args, currentPassword: '' },
    { ...args, newPassword: '' },
  ])('rejects invalid arguments before calling the backend', async (invalidArgs) => {
    expect(await changePasswordAction(invalidArgs)).toEqual({ status: 'error' })
    expect(changePassword).not.toHaveBeenCalled()
  })

  it('asks the user to confirm their identity again when the token has gone', async () => {
    vi.mocked(getStepUpToken).mockResolvedValue(undefined)

    await expect(changePasswordAction(args)).rejects.toThrow()

    expect(changePassword).not.toHaveBeenCalled()
    expect(redirect).toHaveBeenCalledExactlyOnceWith(confirmIdentityHref, RedirectType.replace)
  })

  it('drops a rejected token and asks the user to confirm their identity again', async () => {
    mockChange({
      error: { status: 403, type: 'urn:ukps:problem:reauthentication-required' },
      response: new Response(null, { status: 403 }),
    })

    await expect(changePasswordAction(args)).rejects.toThrow()

    expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
    expect(clearAuthCookies).not.toHaveBeenCalled()
    expect(redirect).toHaveBeenCalledExactlyOnceWith(confirmIdentityHref, RedirectType.replace)
  })

  it.each([
    ['a 500', new Response(null, { status: 500 })],
    ['no response', undefined],
  ])('drops the used token and says the outcome is unknown on %s', async (_, response) => {
    mockChange({ error: {}, response })

    await expect(changePasswordAction(args)).rejects.toThrow()

    expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
    expect(clearAuthCookies).not.toHaveBeenCalled()
    expect(redirect).toHaveBeenCalledExactlyOnceWith(unknownOutcomeHref, RedirectType.replace)
  })

  it.each([
    [{ CurrentPassword: ['wrong'] }, { currentPassword: 'wrong' }],
    [{ NewPassword: ['weak'] }, { newPassword: 'weak' }],
  ])('returns the field errors and keeps the token on a 400', async (errors, expected) => {
    mockChange({ error: { status: 400, errors }, response: new Response(null, { status: 400 }) })

    expect(await changePasswordAction(args)).toEqual({ status: 'invalid', ...expected })
    expectTokenAndSessionKept()
  })

  it.each([
    [400, 'error'],
    [403, 'error'],
    [429, 'tooManyRequests'],
  ])('keeps the token on a %s with no field errors', async (status, expected) => {
    mockChange({ error: { status }, response: new Response(null, { status }) })

    expect(await changePasswordAction(args)).toEqual({ status: expected })
    expectTokenAndSessionKept()
  })
})
