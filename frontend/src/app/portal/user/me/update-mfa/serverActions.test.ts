import { redirect } from 'next/navigation'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { initiateUpdateMultiFactorAuthentication } from '@/client/generated'
import { createServerApiClient } from '@/client/server-api'
import { reauthenticationRequiredProblemType } from '@/lib/auth/step-up/constants'
import { clearStepUpTokenIfSpent, getStepUpToken } from '@/lib/auth/step-up/stepUpToken'

import { clearOtpCookieData, setOtpCookieData } from './mfaHelpers'
import { completeMfaSetup, generateOtp } from './serverActions'

vi.mock('@/client/generated', () => ({
  initiateUpdateMultiFactorAuthentication: vi.fn(),
}))

vi.mock('@/client/server-api', () => ({
  createServerApiClient: vi.fn(),
}))

vi.mock('./mfaHelpers', () => ({
  setOtpCookieData: vi.fn(),
  clearOtpCookieData: vi.fn(),
}))

vi.mock('@/lib/auth/step-up/stepUpToken', () => ({
  getStepUpToken: vi.fn(),
  clearStepUpTokenIfSpent: vi.fn(),
}))

// The real redirect() throws a NEXT_REDIRECT error to halt execution.
// Mirroring that matters: otherwise code after a redirect would keep running.
vi.mock('next/navigation', () => ({
  redirect: vi.fn((url: string) => {
    throw new Error(`NEXT_REDIRECT:${url}`)
  }),
}))

const mockClient = { name: 'mock-api-client' }
const mockOtpData = { secret: 'ABC123', uri: 'otpauth://totp/test' }

describe('generateOtp', () => {
  beforeEach(() => {
    vi.clearAllMocks()
    vi.mocked(createServerApiClient).mockResolvedValue(mockClient as never)
    vi.mocked(getStepUpToken).mockResolvedValue('step-up-token')
  })

  it('calls the API with the server api client and the step-up token', async () => {
    vi.mocked(initiateUpdateMultiFactorAuthentication).mockResolvedValue({
      data: mockOtpData,
      error: undefined,
    } as never)

    await expect(generateOtp()).rejects.toThrow()

    expect(createServerApiClient).toHaveBeenCalledTimes(1)
    expect(initiateUpdateMultiFactorAuthentication).toHaveBeenCalledWith({
      client: mockClient,
      headers: { 'X-Step-Up-Token': 'step-up-token' },
    })
  })

  it('sends the user to confirm their identity when the step-up token is rejected', async () => {
    vi.mocked(initiateUpdateMultiFactorAuthentication).mockResolvedValue({
      data: undefined,
      error: { type: reauthenticationRequiredProblemType, title: 'Re-authentication required.' },
      response: new Response(null, { status: 403 }),
    } as never)

    await expect(generateOtp()).rejects.toThrow(
      'NEXT_REDIRECT:/portal/user/me/confirm-identity?returnTo=%2Fportal%2Fuser%2Fme%2Fupdate-mfa',
    )
    expect(setOtpCookieData).not.toHaveBeenCalled()
  })

  it('shows an error, rather than asking to re-authenticate, for any other 403', async () => {
    vi.mocked(initiateUpdateMultiFactorAuthentication).mockResolvedValue({
      data: undefined,
      error: { error: 'Request origin is not allowed.' },
      response: new Response(null, { status: 403 }),
    } as never)

    await expect(generateOtp()).rejects.toThrow('NEXT_REDIRECT:?error=generate-failed')
  })

  it('passes the response on so a spent step-up token is cleared before redirecting', async () => {
    const response = new Response(null, { status: 500 })
    vi.mocked(initiateUpdateMultiFactorAuthentication).mockResolvedValue({
      data: undefined,
      error: { title: 'Server error' },
      response,
    } as never)

    await expect(generateOtp()).rejects.toThrow('NEXT_REDIRECT:?error=generate-failed')

    expect(clearStepUpTokenIfSpent).toHaveBeenCalledWith({ response })
    expect(vi.mocked(clearStepUpTokenIfSpent).mock.invocationCallOrder[0]).toBeLessThan(
      vi.mocked(redirect).mock.invocationCallOrder[0],
    )
  })

  describe('when the API call succeeds', () => {
    beforeEach(() => {
      vi.mocked(initiateUpdateMultiFactorAuthentication).mockResolvedValue({
        data: mockOtpData,
        error: undefined,
      } as never)
    })

    it('stores the OTP data in the cookie', async () => {
      await expect(generateOtp()).rejects.toThrow()

      expect(setOtpCookieData).toHaveBeenCalledTimes(1)
      expect(setOtpCookieData).toHaveBeenCalledWith(mockOtpData)
    })

    it('redirects to the verify step', async () => {
      await expect(generateOtp()).rejects.toThrow('NEXT_REDIRECT:?verify=verify')

      expect(redirect).toHaveBeenCalledTimes(1)
      expect(redirect).toHaveBeenCalledWith('?verify=verify')
    })

    it('sets the cookie before redirecting', async () => {
      await expect(generateOtp()).rejects.toThrow()

      const cookieOrder = vi.mocked(setOtpCookieData).mock.invocationCallOrder[0]
      const redirectOrder = vi.mocked(redirect).mock.invocationCallOrder[0]
      expect(cookieOrder).toBeLessThan(redirectOrder)
    })
  })

  describe('when the API call fails', () => {
    it('redirects with an error when no data is returned', async () => {
      vi.mocked(initiateUpdateMultiFactorAuthentication).mockResolvedValue({
        data: undefined,
        error: undefined,
      } as never)

      await expect(generateOtp()).rejects.toThrow('NEXT_REDIRECT:?error=generate-failed')

      expect(redirect).toHaveBeenCalledWith('?error=generate-failed')
      expect(setOtpCookieData).not.toHaveBeenCalled()
    })

    it('redirects with an error when an error is returned', async () => {
      vi.mocked(initiateUpdateMultiFactorAuthentication).mockResolvedValue({
        data: undefined,
        error: { message: 'Something went wrong' },
      } as never)

      await expect(generateOtp()).rejects.toThrow('NEXT_REDIRECT:?error=generate-failed')

      expect(setOtpCookieData).not.toHaveBeenCalled()
    })

    it('treats a response with both data and error as a failure', async () => {
      vi.mocked(initiateUpdateMultiFactorAuthentication).mockResolvedValue({
        data: mockOtpData,
        error: { message: 'Partial failure' },
      } as never)

      await expect(generateOtp()).rejects.toThrow('NEXT_REDIRECT:?error=generate-failed')

      expect(setOtpCookieData).not.toHaveBeenCalled()
    })
  })

  describe('unexpected failures', () => {
    it('propagates errors thrown while creating the API client', async () => {
      vi.mocked(createServerApiClient).mockRejectedValue(new Error('client failed'))

      await expect(generateOtp()).rejects.toThrow('client failed')

      expect(initiateUpdateMultiFactorAuthentication).not.toHaveBeenCalled()
      expect(redirect).not.toHaveBeenCalled()
    })

    it('propagates errors thrown while setting the cookie, without redirecting', async () => {
      vi.mocked(initiateUpdateMultiFactorAuthentication).mockResolvedValue({
        data: mockOtpData,
        error: undefined,
      } as never)
      vi.mocked(setOtpCookieData).mockRejectedValue(new Error('cookie failed'))

      await expect(generateOtp()).rejects.toThrow('cookie failed')

      expect(redirect).not.toHaveBeenCalled()
    })
  })
})

describe('completeMfaSetup', () => {
  beforeEach(() => {
    vi.clearAllMocks()
  })

  it('clears the OTP cookie before redirecting', async () => {
    await expect(completeMfaSetup('/portal/user/me?mfaUpdated=primary')).rejects.toThrow()

    const clearOrder = vi.mocked(clearOtpCookieData).mock.invocationCallOrder[0]
    const redirectOrder = vi.mocked(redirect).mock.invocationCallOrder[0]
    expect(clearOrder).toBeLessThan(redirectOrder)
  })

  it('redirects to a relative path', async () => {
    await expect(completeMfaSetup('/portal/user/me?mfaUpdated=primary')).rejects.toThrow(
      'NEXT_REDIRECT:/portal/user/me?mfaUpdated=primary',
    )
  })

  it.each(['https://evil.example', '//evil.example', '/\\evil.example', 'javascript:alert(1)', ''])(
    'falls back to my details instead of redirecting to %j',
    async (redirectOnSuccess) => {
      await expect(completeMfaSetup(redirectOnSuccess)).rejects.toThrow(
        'NEXT_REDIRECT:/portal/user/me',
      )
      expect(redirect).toHaveBeenCalledWith('/portal/user/me')
    },
  )
})
