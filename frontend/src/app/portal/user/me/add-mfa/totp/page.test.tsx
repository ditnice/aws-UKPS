import { render, screen } from '@testing-library/react'
import { describe, expect, it, vi } from 'vitest'

import { requireStepUp } from '@/lib/auth/step-up/stepUpToken'
import { redirect } from '@/test-utils/nextNavigation'

import { buildMyDetailsHref } from '../../navigation'
import { getOtpCookieData } from '../../update-mfa/mfaHelpers'
import SetupMfaFormWrapper from '../../update-mfa/SetupMfaFormWrapper'
import { addBackupTotpMfaHref } from '../navigation'

import Page from './page'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))
vi.mock('@/lib/auth/step-up/stepUpToken', () => ({ requireStepUp: vi.fn() }))
vi.mock('../../update-mfa/mfaHelpers', () => ({ getOtpCookieData: vi.fn() }))
vi.mock('../../update-mfa/serverActions', () => ({ generateOtp: vi.fn() }))
vi.mock('../../update-mfa/SetupMfaFormWrapper', () => ({
  default: vi.fn(() => <p>Setup form</p>),
}))

const getPage = (searchParams: { verify?: string } = {}) =>
  Page({ searchParams: Promise.resolve(searchParams) })

describe('Add authenticator page', () => {
  it('requires step-up to start', async () => {
    const redirected = new Error('redirected')
    vi.mocked(requireStepUp).mockRejectedValueOnce(redirected)

    await expect(getPage()).rejects.toThrow(redirected)

    expect(requireStepUp).toHaveBeenCalledExactlyOnceWith({ returnTo: addBackupTotpMfaHref })
  })

  it('does not require step-up to verify', async () => {
    vi.mocked(getOtpCookieData).mockResolvedValue({ otpAuthUri: 'otpauth://totp/test' })

    render(await getPage({ verify: 'true' }))

    expect(screen.getByText('Setup form')).toBeVisible()
    expect(requireStepUp).not.toHaveBeenCalled()
  })

  it('reports the authenticator app as updated after setup', async () => {
    vi.mocked(getOtpCookieData).mockResolvedValue({ otpAuthUri: 'otpauth://totp/test' })

    render(await getPage({ verify: 'true' }))

    expect(vi.mocked(SetupMfaFormWrapper).mock.lastCall?.[0].redirectOnSuccess).toBe(
      buildMyDetailsHref({ mfaUpdated: 'totp' }),
    )
  })

  it('starts again when there is no setup to verify', async () => {
    vi.mocked(getOtpCookieData).mockResolvedValue(null)

    await expect(getPage({ verify: 'true' })).rejects.toThrow()

    expect(redirect).toHaveBeenCalledExactlyOnceWith(addBackupTotpMfaHref)
  })
})
