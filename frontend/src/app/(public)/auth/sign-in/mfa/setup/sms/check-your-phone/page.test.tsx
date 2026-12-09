import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { PasswordProvider } from '@/app/(public)/auth/_lib/PasswordContext'
import { signUpSmsMfaSetupStorageKey } from '@/app/(public)/auth/sign-up/_lib/mfaSmsSetupStorage'
import { MfaMethod } from '@/client/generated'
import { verifySmsMultiFactorAuthentication } from '@/client/generated/sdk.gen'
import { setMfaMethodUsedCookieAction } from '@/lib/auth/setMfaMethodUsedCookieAction'
import { errorMessages } from '@/lib/form/errorMessages'
import { fillInput } from '@/test-utils/userInteractions'

import { signInMfaSetupStorageKey } from '../../_lib/signInMfaSetupStorage'

import CheckYourPhone from './page'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('@/lib/auth/setNoPrimaryMfaFlagCookieAction', () => ({
  setNoPrimaryMfaFlagCookieAction: vi.fn(),
}))

vi.mock('@/lib/auth/setMfaMethodUsedCookieAction', () => ({
  setMfaMethodUsedCookieAction: vi.fn(),
}))

vi.mock('@/client/generated/sdk.gen', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/client/generated/sdk.gen')>()),
  verifySmsMultiFactorAuthentication: vi.fn(),
}))

const replace = vi.fn()

const mfaSetup = {
  username: 'name@example.com',
  authenticationSession: 'mfa-setup-session',
  otpAuthUri: 'otpauth://totp/UK%20PharmaScan:name@example.com?secret=JBSWY3DPEHPK3PXP',
}

const smsSetup = {
  phoneNumber: '+447700900000',
  authenticationSession: 'sms-setup-session',
}

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  vi.stubGlobal('location', { ...globalThis.location, replace })
  sessionStorage.setItem(signInMfaSetupStorageKey, JSON.stringify(mfaSetup))
  sessionStorage.setItem(signUpSmsMfaSetupStorageKey, JSON.stringify(smsSetup))
  vi.mocked(verifySmsMultiFactorAuthentication).mockResolvedValue({
    data: undefined,
    error: undefined,
  } as never)
  user = userEvent.setup()
})

afterEach(() => {
  sessionStorage.clear()
  vi.clearAllMocks()
})

const renderPage = () =>
  render(
    <PasswordProvider>
      <CheckYourPhone />
    </PasswordProvider>,
  )

const enterCodeAndSubmit = async (code: string) => {
  await fillInput(user, screen.getByLabelText('Enter the security code'), code)
  await user.click(screen.getByRole('button', { name: 'Continue' }))
}

describe('CheckYourPhone', () => {
  it('renders an error with a link back to sign-in if setup details are missing', async () => {
    sessionStorage.removeItem(signUpSmsMfaSetupStorageKey)

    renderPage()

    expect(
      await screen.findByRole('heading', {
        name: 'There is a problem setting up two-factor authentication',
      }),
    ).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Sign in again' })).toHaveAttribute(
      'href',
      '/auth/sign-in',
    )
  })

  it('submits the code, clears setup details, records SMS and shows the setup complete banner', async () => {
    renderPage()

    await screen.findByRole('heading', { name: 'Check your phone' })
    await enterCodeAndSubmit('123 456')

    await waitFor(() => {
      expect(verifySmsMultiFactorAuthentication).toHaveBeenCalledWith({
        body: {
          $type: 'workEmail',
          authenticationSession: smsSetup.authenticationSession,
          code: '123456',
          workEmail: mfaSetup.username,
        },
        credentials: 'include',
      })
      expect(sessionStorage.getItem(signInMfaSetupStorageKey)).toBeNull()
      expect(sessionStorage.getItem(signUpSmsMfaSetupStorageKey)).toBeNull()
      expect(setMfaMethodUsedCookieAction).toHaveBeenCalledWith({
        mfaMethodUsed: MfaMethod.SMS,
      })
      expect(replace).toHaveBeenCalledWith(
        `/portal/organisations/select?returnTo=${encodeURIComponent('/portal?action=mfa-setup-complete')}`,
      )
    })
  })

  it('returns to the original page after setup when a returnTo was stored', async () => {
    sessionStorage.setItem(
      signInMfaSetupStorageKey,
      JSON.stringify({ ...mfaSetup, returnTo: '/portal/organisations/1' }),
    )
    renderPage()

    await screen.findByRole('heading', { name: 'Check your phone' })
    await enterCodeAndSubmit('123456')

    await waitFor(() => {
      expect(replace).toHaveBeenCalledWith(
        `/portal/organisations/select?returnTo=${encodeURIComponent('/portal/organisations/1')}`,
      )
    })
  })

  it('shows an incorrect code error on a 400 response', async () => {
    vi.mocked(verifySmsMultiFactorAuthentication).mockResolvedValue({
      data: undefined,
      error: { status: 400 },
      response: new Response(null, { status: 400 }),
    } as never)
    renderPage()

    await screen.findByRole('heading', { name: 'Check your phone' })
    await enterCodeAndSubmit('123456')

    expect(await screen.findAllByText(errorMessages.incorrectMfaCode)).not.toHaveLength(0)
    expect(replace).not.toHaveBeenCalled()
  })
})
