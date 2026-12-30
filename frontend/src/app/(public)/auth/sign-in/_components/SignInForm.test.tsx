import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { afterEach, beforeEach, describe, expect, it } from 'vitest'
import { vi } from 'vitest'

import { login } from '@/client/generated'
import { setMfaMethodUsedCookieAction } from '@/lib/auth/setMfaMethodUsedCookieAction'
import { router } from '@/test-utils/nextNavigation'
import { fillInput } from '@/test-utils/userInteractions'

import { PasswordProvider, usePassword } from '../../_lib/PasswordContext'
import { setSignInMfaChallengeAction } from '../mfa/_components/setSignInMfaChallengeAction'
import { signInMfaSetupStorageKey } from '../mfa/setup/_lib/signInMfaSetupStorage'

import { SignInForm } from './SignInForm'

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('@/lib/auth/setNoPrimaryMfaFlagCookieAction', () => ({
  setNoPrimaryMfaFlagCookieAction: vi.fn(),
}))

vi.mock('@/lib/auth/setMfaMethodUsedCookieAction', () => ({
  setMfaMethodUsedCookieAction: vi.fn(),
}))

vi.mock('@/client/generated', () => ({
  login: vi.fn(),
}))

vi.mock('../mfa/_components/setSignInMfaChallengeAction', () => ({
  setSignInMfaChallengeAction: vi.fn(),
}))

vi.mock('../../EmailVerificationRequiredAlert', () => ({
  default: () => <div data-testid="email-verification-required-alert" />,
}))

vi.mock('../../PendingEmailExpiredAlert', () => ({
  default: () => <div data-testid="pending-email-expired-alert" />,
}))

let user: ReturnType<typeof userEvent.setup>

const replace = vi.fn()

beforeEach(() => {
  vi.stubGlobal('location', { ...globalThis.location, replace })
  vi.mocked(login).mockResolvedValue({ error: undefined, data: undefined })
  user = userEvent.setup()
})

afterEach(() => {
  sessionStorage.clear()
})

describe('SignInForm', () => {
  it('renders the sign-in controls', () => {
    render(<SignInForm mfaPreference={undefined} />, { wrapper: PasswordProvider })

    expect(screen.getByLabelText('Email address')).toBeInTheDocument()
    expect(screen.getByLabelText('Password')).toBeInTheDocument()
    expect(screen.getByText('Forgotten your password?')).toBeInTheDocument()
    expect(screen.getByText('I cannot access my account')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'reset your password' })).toHaveAttribute(
      'href',
      '/auth/reset-password',
    )
    expect(
      screen.getByRole('link', { name: 'account recovery (opens in a new tab)' }),
    ).toHaveAttribute('href', '/auth/account-recovery')
    expect(screen.getByRole('button', { name: 'Continue' })).toBeInTheDocument()
  })

  it('shows required validation errors when submitted empty', async () => {
    render(<SignInForm mfaPreference={undefined} />, { wrapper: PasswordProvider })

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(await screen.findByText('Enter your email address')).toBeInTheDocument()
    expect(await screen.findByText('Enter your password')).toBeInTheDocument()
  })

  it('shows an email format validation error', async () => {
    render(<SignInForm mfaPreference={undefined} />, { wrapper: PasswordProvider })

    await fillInput(user, screen.getByLabelText('Email address'), 'not-an-email-address')
    await fillInput(user, screen.getByLabelText('Password'), 'secure-password')
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(
      await screen.findByText(
        'Enter an email address in the correct format, like name@example.com',
      ),
    ).toBeInTheDocument()
  })

  it('does not show validation errors for valid values', async () => {
    render(<SignInForm mfaPreference={undefined} />, { wrapper: PasswordProvider })

    await fillInput(user, screen.getByLabelText('Email address'), 'name@example.com')
    await fillInput(user, screen.getByLabelText('Password'), 'secure-password')
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(screen.queryByText('Enter your email address')).toBeNull()
      expect(
        screen.queryByText('Enter an email address in the correct format, like name@example.com'),
      ).toBeNull()
      expect(screen.queryByText('Enter your password')).toBeNull()
    })
  })

  it('keeps validation errors until the next submit, which then submits the fixed values', async () => {
    render(<SignInForm mfaPreference={undefined} />, { wrapper: PasswordProvider })

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(await screen.findByText('Enter your email address')).toBeInTheDocument()
    expect(await screen.findByText('Enter your password')).toBeInTheDocument()

    await fillInput(user, screen.getByLabelText('Email address'), 'name@example.com')
    await user.tab()

    await fillInput(user, screen.getByLabelText('Password'), 'secure-password')
    await user.tab()

    expect(screen.getByText('Enter your email address')).toBeInTheDocument()
    expect(screen.getByText('Enter your password')).toBeInTheDocument()
    expect(login).not.toHaveBeenCalled()

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(login).toHaveBeenCalledOnce()
    })
  })

  it('submits valid credentials and redirects to the portal', async () => {
    render(<SignInForm mfaPreference={undefined} />, { wrapper: PasswordProvider })

    await fillInput(user, screen.getByLabelText('Email address'), 'name@example.com')
    await fillInput(user, screen.getByLabelText('Password'), 'secure-password')

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(login).toHaveBeenCalledWith({
        body: {
          username: 'name@example.com',
          password: 'secure-password',
        },
        credentials: 'include',
      })

      expect(setMfaMethodUsedCookieAction).toHaveBeenCalledWith({
        mfaMethodUsed: undefined,
      })
      expect(replace).toHaveBeenCalledWith('/portal/organisations/select')
    })
  })

  it('redirects to the organisation selection page with the returnTo path after successful authentication', async () => {
    render(<SignInForm returnTo="/portal/organisations/1?tab=users" mfaPreference={undefined} />, {
      wrapper: PasswordProvider,
    })

    await fillInput(user, screen.getByLabelText('Email address'), 'name@example.com')
    await fillInput(user, screen.getByLabelText('Password'), 'secure-password')

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(replace).toHaveBeenCalledWith(
        '/portal/organisations/select?returnTo=%2Fportal%2Forganisations%2F1%3Ftab%3Dusers',
      )
    })
  })

  it('submits values that were autofilled without firing an input event', async () => {
    render(<SignInForm mfaPreference={undefined} />, { wrapper: PasswordProvider })

    const emailInput = screen.getByLabelText('Email address')
    const passwordInput = screen.getByLabelText('Password')

    // Browser autofill can set an input's DOM value directly, bypassing the
    // native input event React relies on to update controlled state. Setting
    // the value through the native setter (rather than fireEvent.change, which
    // also dispatches that event) reproduces that gap.
    const nativeInputValueSetter = Object.getOwnPropertyDescriptor(
      window.HTMLInputElement.prototype,
      'value',
    )!.set!
    nativeInputValueSetter.call(emailInput, 'autofilled@example.com')
    nativeInputValueSetter.call(passwordInput, 'autofilled-password')

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(login).toHaveBeenCalledWith({
        body: {
          username: 'autofilled@example.com',
          password: 'autofilled-password',
        },
        credentials: 'include',
      })
    })

    expect(screen.queryByText('Enter your email address')).toBeNull()
    expect(screen.queryByText('Enter your password')).toBeNull()
  })

  it('sets and shows an error message if the response is a 401', async () => {
    vi.mocked(login).mockResolvedValue({
      error: {
        status: 401,
        challengeType: undefined,
      },
      data: undefined,
    })

    render(<SignInForm mfaPreference={undefined} />, { wrapper: PasswordProvider })

    await fillInput(user, screen.getByLabelText('Email address'), 'name@example.com')
    await fillInput(user, screen.getByLabelText('Password'), 'incorrect-password')

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    const errors = await screen.findAllByText(
      'The email address or password you entered is incorrect',
    )

    expect(errors).toHaveLength(2)

    expect(login).toHaveBeenCalledWith({
      body: {
        username: 'name@example.com',
        password: 'incorrect-password',
      },
      credentials: 'include',
    })

    expect(router.push).not.toHaveBeenCalled()
    expect(replace).not.toHaveBeenCalled()
  })

  it('redirects to the MFA page if there is an MFA challenge', async () => {
    vi.mocked(login).mockResolvedValue({
      error: {
        challengeType: 'MultiFactorAuthenticationRequired',
        authenticationSession: 'test-authentication-session',
      },
      data: undefined,
    })

    render(<SignInForm mfaPreference={undefined} />, { wrapper: PasswordProvider })

    await fillInput(user, screen.getByLabelText('Email address'), 'name@example.com')
    await fillInput(user, screen.getByLabelText('Password'), 'secure-password')

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(login).toHaveBeenCalledWith({
        body: {
          username: 'name@example.com',
          password: 'secure-password',
        },
        credentials: 'include',
      })

      expect(setSignInMfaChallengeAction).toHaveBeenCalledWith({
        username: 'name@example.com',
        session: 'test-authentication-session',
        canResetMfa: false,
      })
      expect(router.push).toHaveBeenCalledWith('/auth/sign-in/mfa')
    })
  })

  it('redirects to the check your phone page if there is an SMS MFA challenge', async () => {
    vi.mocked(login).mockResolvedValue({
      error: {
        challengeType: 'SmsMultiFactorAuthenticationRequired',
        authenticationSession: 'test-authentication-session',
      },
      data: undefined,
    })

    render(<SignInForm mfaPreference={undefined} />, { wrapper: PasswordProvider })

    await fillInput(user, screen.getByLabelText('Email address'), 'name@example.com')
    await fillInput(user, screen.getByLabelText('Password'), 'secure-password')

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(setSignInMfaChallengeAction).toHaveBeenCalledWith({
        username: 'name@example.com',
        session: 'test-authentication-session',
        canResetMfa: false,
      })
      expect(router.push).toHaveBeenCalledWith('/auth/sign-in/mfa/sms')
    })
  })

  it('stores the setup details and redirects to the MFA setup page if MFA must be set up', async () => {
    const otpAuthUri =
      'otpauth://totp/UK%20PharmaScan:name@example.com?secret=JBSWY3DPEHPK3PXP&issuer=UK%20PharmaScan'
    vi.mocked(login).mockResolvedValue({
      error: {
        challengeType: 'MultiFactorAuthenticationSetupRequired',
        authenticationSession: 'test-authentication-session',
        otpAuthUri,
      },
      data: undefined,
    })

    render(<SignInForm returnTo="/portal/organisations/1" mfaPreference={undefined} />, {
      wrapper: PasswordProvider,
    })

    await fillInput(user, screen.getByLabelText('Email address'), 'name@example.com')
    await fillInput(user, screen.getByLabelText('Password'), 'secure-password')

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(router.push).toHaveBeenCalledWith('/auth/sign-in/mfa/setup')
    })
    expect(JSON.parse(sessionStorage.getItem(signInMfaSetupStorageKey) ?? 'null')).toEqual({
      username: 'name@example.com',
      authenticationSession: 'test-authentication-session',
      otpAuthUri,
      returnTo: '/portal/organisations/1',
    })
    expect(
      screen.queryByText('The email address or password you entered is incorrect'),
    ).not.toBeInTheDocument()
  })

  it('keeps the password in memory if there is an MFA challenge', async () => {
    vi.mocked(login).mockResolvedValue({
      error: {
        challengeType: 'SmsMultiFactorAuthenticationRequired',
        authenticationSession: 'test-authentication-session',
      },
      data: undefined,
    })

    function StoredPassword() {
      const { password } = usePassword()
      return <div data-testid="stored-password">{password ?? 'none'}</div>
    }

    render(
      <>
        <SignInForm mfaPreference={undefined} />
        <StoredPassword />
      </>,
      { wrapper: PasswordProvider },
    )

    expect(screen.getByTestId('stored-password')).toHaveTextContent('none')

    await fillInput(user, screen.getByLabelText('Email address'), 'name@example.com')
    await fillInput(user, screen.getByLabelText('Password'), 'secure-password')
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() =>
      expect(screen.getByTestId('stored-password')).toHaveTextContent('secure-password'),
    )
  })

  it('keeps the password in memory if MFA must be set up', async () => {
    vi.mocked(login).mockResolvedValue({
      error: {
        challengeType: 'MultiFactorAuthenticationSetupRequired',
        authenticationSession: 'test-authentication-session',
        otpAuthUri: 'otpauth://totp/test?secret=JBSWY3DPEHPK3PXP',
      },
      data: undefined,
    })

    const StoredPassword = () => {
      const { password } = usePassword()
      return <div data-testid="stored-password">{password ?? 'none'}</div>
    }

    render(
      <>
        <SignInForm mfaPreference={undefined} />
        <StoredPassword />
      </>,
      { wrapper: PasswordProvider },
    )

    await fillInput(user, screen.getByLabelText('Email address'), 'name@example.com')
    await fillInput(user, screen.getByLabelText('Password'), 'secure-password')
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() =>
      expect(screen.getByTestId('stored-password')).toHaveTextContent('secure-password'),
    )
  })

  it('passes returnTo to the MFA page if there is an MFA challenge', async () => {
    vi.mocked(login).mockResolvedValue({
      error: {
        challengeType: 'MultiFactorAuthenticationRequired',
        authenticationSession: 'test-authentication-session',
      },
      data: undefined,
    })

    render(<SignInForm returnTo="/portal/organisations/1?tab=users" mfaPreference={undefined} />, {
      wrapper: PasswordProvider,
    })

    await fillInput(user, screen.getByLabelText('Email address'), 'name@example.com')
    await fillInput(user, screen.getByLabelText('Password'), 'secure-password')

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(router.push).toHaveBeenCalledWith(
        '/auth/sign-in/mfa?returnTo=%2Fportal%2Forganisations%2F1%3Ftab%3Dusers',
      )
    })
  })

  it('shows the email verification required alert if the email is pending verification', async () => {
    vi.mocked(login).mockResolvedValue({
      error: {
        code: 'PendingEmailRequiredVerification',
      },
      data: undefined,
    })

    render(<SignInForm mfaPreference={undefined} />, { wrapper: PasswordProvider })

    await fillInput(user, screen.getByLabelText('Email address'), 'name@example.com')
    await fillInput(user, screen.getByLabelText('Password'), 'secure-password')

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(login).toHaveBeenCalledWith({
        body: {
          username: 'name@example.com',
          password: 'secure-password',
        },
        credentials: 'include',
      })
    })

    expect(await screen.findByTestId('email-verification-required-alert')).toBeInTheDocument()
    expect(router.push).not.toHaveBeenCalled()
    expect(replace).not.toHaveBeenCalled()
  })

  it('submits again after the email verification required alert was shown', async () => {
    vi.mocked(login).mockResolvedValueOnce({
      error: { code: 'PendingEmailRequiredVerification' },
      data: undefined,
    })

    render(<SignInForm mfaPreference={undefined} />, { wrapper: PasswordProvider })

    await fillInput(user, screen.getByLabelText('Email address'), 'name@example.com')
    await fillInput(user, screen.getByLabelText('Password'), 'secure-password')
    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(await screen.findByTestId('email-verification-required-alert')).toBeInTheDocument()

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    await waitFor(() => {
      expect(login).toHaveBeenCalledTimes(2)
    })
    expect(screen.queryByTestId('email-verification-required-alert')).toBeNull()
  })

  it('shows the pending email expired alert if the pending email has expired', async () => {
    vi.mocked(login).mockResolvedValue({
      error: {
        code: 'PendingEmailExpired',
      },
      data: undefined,
    })

    render(<SignInForm mfaPreference={undefined} />, { wrapper: PasswordProvider })

    await fillInput(user, screen.getByLabelText('Email address'), 'name@example.com')
    await fillInput(user, screen.getByLabelText('Password'), 'secure-password')

    await user.click(screen.getByRole('button', { name: 'Continue' }))

    expect(await screen.findByTestId('pending-email-expired-alert')).toBeInTheDocument()
    expect(screen.queryByTestId('email-verification-required-alert')).toBeNull()
    expect(screen.queryByText('PendingEmailExpired')).toBeNull()
    expect(router.push).not.toHaveBeenCalled()
  })
})
