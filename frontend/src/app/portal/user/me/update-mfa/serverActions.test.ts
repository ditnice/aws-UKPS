import { beforeEach, describe, expect, it, vi } from 'vitest'

import { getConfirmIdentityPageHref } from '@/app/portal/confirm-identity/navigation'
import { initiateUpdateMultiFactorAuthentication } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { clearMfaMethodUsedCookieAction } from '@/lib/auth/clearMfaMethodUsedCookieAction'
import { clearStepUpToken, getStepUpToken } from '@/lib/auth/step-up/stepUpToken'
import { redirect, RedirectType } from '@/test-utils/nextNavigation'

import { buildAddBackupTotpMfaHref } from '../add-mfa/navigation'
import { buildMyDetailsHref } from '../navigation'

import { clearOtpCookieData, setOtpCookieData } from './mfaHelpers'
import { buildUpdateUserMfaLink } from './navigation'
import { completeMfaSetup, generateOtp } from './serverActions'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/client/generated', () => ({ initiateUpdateMultiFactorAuthentication: vi.fn() }))
vi.mock('@/client/server-api', () => ({ createServerApiClient: vi.fn() }))
vi.mock('./mfaHelpers', () => ({ setOtpCookieData: vi.fn(), clearOtpCookieData: vi.fn() }))
vi.mock('@/lib/auth/clearMfaMethodUsedCookieAction', () => ({
  clearMfaMethodUsedCookieAction: vi.fn(),
}))
vi.mock('@/lib/auth/step-up/stepUpToken', () => ({
  clearStepUpToken: vi.fn(),
  getStepUpToken: vi.fn(),
}))

type InitiateResult = Awaited<ReturnType<typeof initiateUpdateMultiFactorAuthentication>>

const client = {} as Awaited<ReturnType<typeof createServerApiClient>>
const data = { otpAuthUri: 'otpauth://totp/test' }

const mockInitiate = (result: object) =>
  vi.mocked(initiateUpdateMultiFactorAuthentication).mockResolvedValue(result as InitiateResult)

beforeEach(() => {
  vi.mocked(createServerApiClient).mockResolvedValue(client)
  vi.mocked(getStepUpToken).mockResolvedValue('token')
  vi.mocked(setOtpCookieData).mockResolvedValue(undefined)
  mockInitiate({ data, response: { status: 200, ok: true } })
})

describe.each([
  ['update', buildUpdateUserMfaLink],
  ['add', buildAddBackupTotpMfaHref],
] as const)('generateOtp for %s', (flow, buildHref) => {
  const path = buildHref()
  const expiredHref = getConfirmIdentityPageHref({ returnTo: path, reason: 'expired' })

  it('stores the setup, clears the token and moves on to verify', async () => {
    await expect(generateOtp(flow)).rejects.toThrow()

    expect(initiateUpdateMultiFactorAuthentication).toHaveBeenCalledExactlyOnceWith({
      client,
      headers: { 'X-Step-Up-Token': 'token' },
    })
    expect(setOtpCookieData).toHaveBeenCalledExactlyOnceWith(data)
    expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
    expect(redirect).toHaveBeenCalledExactlyOnceWith(buildHref({ verify: true }))
  })

  it('asks the user to confirm their identity again when the token has gone', async () => {
    vi.mocked(getStepUpToken).mockResolvedValue(undefined)

    await expect(generateOtp(flow)).rejects.toThrow()

    expect(initiateUpdateMultiFactorAuthentication).not.toHaveBeenCalled()
    expect(redirect).toHaveBeenCalledExactlyOnceWith(expiredHref, RedirectType.replace)
  })

  it('drops a rejected token and asks the user to confirm their identity again', async () => {
    mockInitiate({
      error: { status: 403, type: 'urn:ukps:problem:reauthentication-required' },
      response: { status: 403 },
    })

    await expect(generateOtp(flow)).rejects.toThrow()

    expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
    expect(setOtpCookieData).not.toHaveBeenCalled()
    expect(redirect).toHaveBeenCalledExactlyOnceWith(expiredHref, RedirectType.replace)
  })

  it('keeps a retained token and lets the user retry on the same page', async () => {
    mockInitiate({
      error: { status: 422, type: 'urn:ukps:problem:step-up-token-retained' },
      response: { status: 422 },
    })

    await expect(generateOtp(flow)).rejects.toThrow()

    expect(clearStepUpToken).not.toHaveBeenCalled()
    expect(setOtpCookieData).not.toHaveBeenCalled()
    expect(redirect).toHaveBeenCalledExactlyOnceWith(
      buildHref({ error: 'setup-failed' }),
      RedirectType.replace,
    )
  })

  it.each([
    ['no response', { error: new Error('fetch failed') }],
    ['a 500', { error: { status: 500 }, response: { status: 500 } }],
    ['a 503 without a body', { response: { status: 503 } }],
    ['a 429', { error: { status: 429 }, response: { status: 429 } }],
    ['no data', { response: { status: 200, ok: true } }],
    ['an error', { error: { status: 400 }, response: { status: 400 } }],
    ['both data and an error', { data, error: { status: 400 }, response: { status: 400 } }],
    [
      'a 403 that is not about reauthentication',
      { error: { status: 403 }, response: { status: 403 } },
    ],
    ['a 422 that does not retain the token', { error: { status: 422 }, response: { status: 422 } }],
  ])('drops the token and asks for identity again when the API returns %s', async (_, result) => {
    mockInitiate(result)

    await expect(generateOtp(flow)).rejects.toThrow()

    expect(setOtpCookieData).not.toHaveBeenCalled()
    expect(clearStepUpToken).toHaveBeenCalledExactlyOnceWith({ path })
    expect(redirect).toHaveBeenCalledExactlyOnceWith(
      getConfirmIdentityPageHref({ returnTo: path, reason: 'unknownOutcome' }),
      RedirectType.replace,
    )
  })
})

describe('generateOtp unexpected failures', () => {
  it('rejects an unknown flow', async () => {
    await expect(generateOtp('other' as 'add')).rejects.toThrow()

    expect(initiateUpdateMultiFactorAuthentication).not.toHaveBeenCalled()
  })

  it('propagates errors thrown while creating the API client', async () => {
    vi.mocked(createServerApiClient).mockRejectedValue(new Error('client failed'))

    await expect(generateOtp('update')).rejects.toThrow('client failed')

    expect(redirect).not.toHaveBeenCalled()
  })

  it('propagates errors thrown while setting the cookie, without redirecting', async () => {
    vi.mocked(setOtpCookieData).mockRejectedValue(new Error('cookie failed'))

    await expect(generateOtp('update')).rejects.toThrow('cookie failed')

    expect(redirect).not.toHaveBeenCalled()
  })
})

describe('completeMfaSetup', () => {
  it('clears the OTP and MFA method used cookies, then redirects', async () => {
    const href = buildMyDetailsHref()

    await expect(completeMfaSetup(href)).rejects.toThrow()

    expect(clearOtpCookieData).toHaveBeenCalledOnce()
    expect(clearMfaMethodUsedCookieAction).toHaveBeenCalledOnce()
    expect(clearMfaMethodUsedCookieAction).toHaveBeenCalledBefore(redirect)
    expect(redirect).toHaveBeenCalledExactlyOnceWith(href)
  })
})
