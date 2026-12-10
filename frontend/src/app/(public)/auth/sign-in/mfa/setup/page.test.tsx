import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

import { MfaMethod, respondToMultiFactorAuthenticationSetupChallenge } from '@/client/generated'
import { setMfaMethodUsedCookieAction } from '@/lib/auth/setMfaMethodUsedCookieAction'
import { fillInput } from '@/test-utils/userInteractions'

import { signInMfaSetupStorageKey } from './_lib/signInMfaSetupStorage'
import SignInMfaSetup from './page'
import { buildSignInMfaSetupSmsEnterPhoneNumberHref } from './sms/enter-phone-number/navigation'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('@/lib/auth/setNoPrimaryMfaFlagCookieAction', () => ({
  setNoPrimaryMfaFlagCookieAction: vi.fn(),
}))

vi.mock('@/lib/auth/setMfaMethodUsedCookieAction', () => ({
  setMfaMethodUsedCookieAction: vi.fn(),
}))

vi.mock('@/client/generated', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/client/generated')>()),
  respondToMultiFactorAuthenticationSetupChallenge: vi.fn(),
  verifyMultiFactorAuthentication: vi.fn(),
  verifyMultiFactorAuthenticationUpdate: vi.fn(),
}))

const replace = vi.fn()

const setup = {
  username: 'name@example.com',
  authenticationSession: 'test-authentication-session',
  otpAuthUri:
    'otpauth://totp/UK%20PharmaScan:name@example.com?secret=JBSWY3DPEHPK3PXP&issuer=UK%20PharmaScan&algorithm=SHA1&digits=6&period=30',
}

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  vi.stubGlobal('location', { ...globalThis.location, replace })
  sessionStorage.setItem(signInMfaSetupStorageKey, JSON.stringify(setup))
  vi.mocked(respondToMultiFactorAuthenticationSetupChallenge).mockResolvedValue({
    data: undefined,
    error: undefined,
  } as never)
  user = userEvent.setup()
})

afterEach(() => {
  sessionStorage.clear()
  vi.clearAllMocks()
})

async function enterCodeAndSubmit(code: string) {
  await fillInput(user, screen.getByLabelText('Enter your authentication code'), code)
  await user.click(screen.getByRole('button', { name: 'Continue' }))
}

describe('SignInMfaSetup', () => {
  it('renders an error with a link back to sign-in if setup details are missing', async () => {
    sessionStorage.removeItem(signInMfaSetupStorageKey)

    render(<SignInMfaSetup />)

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

  it('renders an error if setup details are invalid', async () => {
    sessionStorage.setItem(signInMfaSetupStorageKey, JSON.stringify({ username: 'x' }))

    render(<SignInMfaSetup />)

    expect(
      await screen.findByRole('heading', {
        name: 'There is a problem setting up two-factor authentication',
      }),
    ).toBeInTheDocument()
  })

  it('renders the QR code, setup key and a link to set up SMS instead', async () => {
    render(<SignInMfaSetup />)

    expect(
      await screen.findByRole('heading', { name: 'Set up two-factor authentication' }),
    ).toBeInTheDocument()
    expect(screen.getByLabelText('QR code for authenticator setup')).toBeInTheDocument()
    expect(screen.getByText('JBSWY3DPEHPK3PXP')).toBeInTheDocument()
    expect(
      screen.getByRole('link', { name: 'I want to use a different way to sign in' }),
    ).toHaveAttribute('href', buildSignInMfaSetupSmsEnterPhoneNumberHref())
  })

  it('submits the code with the stored session, clears setup details and shows the setup complete banner', async () => {
    render(<SignInMfaSetup />)

    await enterCodeAndSubmit('123 456')

    await waitFor(() => {
      expect(respondToMultiFactorAuthenticationSetupChallenge).toHaveBeenCalledWith({
        body: {
          username: setup.username,
          authenticationSession: setup.authenticationSession,
          code: '123456',
        },
        credentials: 'include',
      })
      expect(sessionStorage.getItem(signInMfaSetupStorageKey)).toBeNull()
      expect(setMfaMethodUsedCookieAction).toHaveBeenCalledWith({
        mfaMethodUsed: MfaMethod.AUTHENTICATOR_APP,
      })
      expect(replace).toHaveBeenCalledWith(
        `/portal/organisations/select?returnTo=${encodeURIComponent('/portal?action=mfa-setup-complete')}`,
      )
    })
  })

  it('returns to the original page after setup when a returnTo was stored', async () => {
    sessionStorage.setItem(
      signInMfaSetupStorageKey,
      JSON.stringify({ ...setup, returnTo: '/portal/organisations/1' }),
    )
    render(<SignInMfaSetup />)

    await enterCodeAndSubmit('123456')

    await waitFor(() => {
      expect(replace).toHaveBeenCalledWith(
        `/portal/organisations/select?returnTo=${encodeURIComponent('/portal/organisations/1')}`,
      )
    })
  })

  it('offers to retry or sign in again, keeping the return path and setup details, on a 401 response', async () => {
    const setupWithReturnTo = { ...setup, returnTo: '/portal/organisations/1' }
    sessionStorage.setItem(signInMfaSetupStorageKey, JSON.stringify(setupWithReturnTo))
    vi.mocked(respondToMultiFactorAuthenticationSetupChallenge).mockResolvedValue({
      data: undefined,
      error: { status: 401 },
      response: new Response(null, { status: 401 }),
    } as never)
    render(<SignInMfaSetup />)

    await enterCodeAndSubmit('123456')

    expect(await screen.findByText(/we couldn't verify your code/i)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'sign in again' })).toHaveAttribute(
      'href',
      `/auth/sign-in?returnTo=${encodeURIComponent('/portal/organisations/1')}`,
    )
    expect(replace).not.toHaveBeenCalled()
    expect(sessionStorage.getItem(signInMfaSetupStorageKey)).toBe(JSON.stringify(setupWithReturnTo))
  })
})
