import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, afterEach, describe, expect, it, vi } from 'vitest'

import { login, MfaMethod, respondToMultiFactorAuthenticationChallenge } from '@/client/generated'
import { setMfaMethodUsedCookieAction } from '@/lib/auth/setMfaMethodUsedCookieAction'
import { errorMessages } from '@/lib/form/errorMessages'
import { router } from '@/test-utils/nextNavigation'
import { fillInput } from '@/test-utils/userInteractions'

import { PasswordProvider } from '../../../_lib/PasswordContext'

import { requestMfaResetAction } from './requestMfaResetAction'
import { setSignInMfaChallengeAction } from './setSignInMfaChallengeAction'
import { SignInMfaForm } from './SignInMfaForm'

const replace = vi.fn()

vi.mock('next/navigation', () => import('@/test-utils/nextNavigation'))

vi.mock('@/lib/auth/setNoPrimaryMfaFlagCookieAction', () => ({
  setNoPrimaryMfaFlagCookieAction: vi.fn(),
}))

vi.mock('@/lib/auth/setMfaMethodUsedCookieAction', () => ({
  setMfaMethodUsedCookieAction: vi.fn(),
}))

vi.mock('@/client/generated', async (importOriginal) => ({
  ...(await importOriginal<typeof import('@/client/generated')>()),
  login: vi.fn(),
  respondToMultiFactorAuthenticationChallenge: vi.fn(),
}))

vi.mock('./requestMfaResetAction', () => ({
  requestMfaResetAction: vi.fn(),
}))

vi.mock('./setSignInMfaChallengeAction', () => ({
  setSignInMfaChallengeAction: vi.fn(),
}))

vi.mock('../../../EmailVerificationRequiredAlert', () => ({
  default: () => <div data-testid="email-verification-required-alert" />,
}))

vi.mock('../../../PendingEmailExpiredAlert', () => ({
  default: () => <div data-testid="pending-email-expired-alert" />,
}))

const exampleUserEmail = 'user@email.com'
const exampleSession = 'session'

afterEach(() => {
  vi.restoreAllMocks()
})

type FormValues = { securityCode: string }
const renderForm = (
  props: Partial<React.ComponentProps<typeof SignInMfaForm>> = {},
  initialPassword: null | string = null,
) =>
  render(
    <PasswordProvider initialPassword={initialPassword}>
      <SignInMfaForm
        username={exampleUserEmail}
        session={exampleSession}
        method="AuthenticatorApp"
        alternativeAvailableMethods={undefined}
        {...props}
      />
    </PasswordProvider>,
  )

const renderValidForm = () => {
  renderForm()
}
const validFormValues: FormValues = { securityCode: '123456' }
const clickContinue = async () => {
  await user.click(screen.getByRole('button', { name: 'Continue' }))
}
const updateForm = async (formValues: FormValues) => {
  await fillInput(user, screen.getByLabelText('Security code'), formValues.securityCode)
}

let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  vi.stubGlobal('location', { ...globalThis.location, replace })
  vi.mocked(respondToMultiFactorAuthenticationChallenge).mockResolvedValue({
    error: undefined,
    data: undefined,
  })
  user = userEvent.setup()
})

describe('SignInMfaForm', () => {
  it('renders the MFA controls', () => {
    renderValidForm()
    expect(screen.getByLabelText('Security code')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Continue' })).toBeInTheDocument()
    expect(
      screen.getByRole('link', { name: 'I do not have access to my authenticator' }),
    ).toHaveAttribute('href', '/auth/account-recovery')
  })
  it('refers to the phone in the help link for SMS', () => {
    renderForm({ method: 'Sms' })
    expect(screen.getByRole('link', { name: 'Not received a text message?' })).toHaveAttribute(
      'href',
      '/auth/sign-in/mfa/sms/request-new-code',
    )
    expect(screen.getByRole('link', { name: 'I do not have access to my phone' })).toHaveAttribute(
      'href',
      '/auth/account-recovery',
    )
  })
  it('links the authenticator help link to SMS sign-in when SMS is available', () => {
    renderForm({
      method: 'AuthenticatorApp',
      alternativeAvailableMethods: ['Sms'],
      returnTo: '/portal/records/1',
    })
    expect(
      screen.getByRole('link', { name: 'I do not have access to my authenticator' }),
    ).toHaveAttribute('href', '/auth/sign-in?returnTo=%2Fportal%2Frecords%2F1&mfaPreference=Sms')
  })
  it('links the phone help link to account recovery even when the authenticator is available', () => {
    renderForm({
      method: 'Sms',
      alternativeAvailableMethods: ['AuthenticatorApp'],
    })
    expect(screen.getByRole('link', { name: 'I do not have access to my phone' })).toHaveAttribute(
      'href',
      '/auth/account-recovery',
    )
  })
  it('passes returnTo to the request a new code page for SMS', () => {
    renderForm({ method: 'Sms', returnTo: '/portal/records/1' })
    expect(screen.getByRole('link', { name: 'Not received a text message?' })).toHaveAttribute(
      'href',
      '/auth/sign-in/mfa/sms/request-new-code?returnTo=%2Fportal%2Frecords%2F1',
    )
  })
  it('redirects on successful authentication', async () => {
    renderValidForm()
    await updateForm(validFormValues)
    await clickContinue()
    await waitFor(() => {
      expect(respondToMultiFactorAuthenticationChallenge).toHaveBeenCalledWith({
        body: {
          authenticationSession: exampleSession,
          code: '123456',
          username: exampleUserEmail,
          mfaMethod: 'AuthenticatorApp',
        },
        credentials: 'include',
      })
      expect(replace).toHaveBeenCalledWith('/portal/organisations/select')
    })
  })
  it.each([MfaMethod.SMS, MfaMethod.AUTHENTICATOR_APP])(
    'records the %s method used on successful authentication',
    async (method) => {
      renderForm({ method })
      await updateForm(validFormValues)
      await clickContinue()
      await waitFor(() => {
        expect(setMfaMethodUsedCookieAction).toHaveBeenCalledWith({
          mfaMethodUsed: method,
        })
      })
    },
  )
  it('redirects to the organisation selection page with the returnTo path on successful authentication', async () => {
    renderForm({ returnTo: '/portal/organisations/1?tab=users' })
    await updateForm(validFormValues)
    await clickContinue()
    await waitFor(() => {
      expect(replace).toHaveBeenCalledWith(
        '/portal/organisations/select?returnTo=%2Fportal%2Forganisations%2F1%3Ftab%3Dusers',
      )
    })
  })
  it('shows security code error on 401 response', async () => {
    vi.mocked(respondToMultiFactorAuthenticationChallenge).mockResolvedValue({
      error: { status: 401 },
      data: undefined,
    })
    renderValidForm()
    await updateForm(validFormValues)
    await clickContinue()
    expect(await screen.findByText(errorMessages.incorrectMfaCode)).toBeInTheDocument()
  })
  it('shows a required validation error when submitted empty', async () => {
    renderValidForm()
    await updateForm({ ...validFormValues, securityCode: '' })
    await clickContinue()
    expect(await screen.findByText('Enter your security code')).toBeInTheDocument()
  })

  it('shows a format validation error for an invalid code', async () => {
    renderValidForm()
    await updateForm({ ...validFormValues, securityCode: '12345' })
    await clickContinue()
    expect(await screen.findByText('Enter a 6-digit security code')).toBeInTheDocument()
  })

  it('does not show validation errors for a valid code', async () => {
    renderValidForm()
    await updateForm(validFormValues)
    await clickContinue()
    await waitFor(() => {
      expect(screen.queryByText('Enter your security code')).toBeNull()
      expect(screen.queryByText('Enter a 6-digit security code')).toBeNull()
    })
  })

  it('accepts grouped security codes and submits the normalised code', async () => {
    renderValidForm()

    await updateForm({ ...validFormValues, securityCode: '12 324-6' })
    await clickContinue()

    await waitFor(() => {
      expect(respondToMultiFactorAuthenticationChallenge).toHaveBeenCalledWith({
        body: {
          authenticationSession: exampleSession,
          code: '123246',
          username: exampleUserEmail,
          mfaMethod: 'AuthenticatorApp',
        },
        credentials: 'include',
      })
    })
  })

  it('keeps the validation error until the next submit, which then submits the fixed code', async () => {
    renderValidForm()

    await clickContinue()

    expect(await screen.findByText('Enter your security code')).toBeInTheDocument()

    await updateForm({ ...validFormValues, securityCode: '123 456' })
    await user.tab()

    expect(screen.getByText('Enter your security code')).toBeInTheDocument()
    expect(respondToMultiFactorAuthenticationChallenge).not.toHaveBeenCalled()

    await clickContinue()

    await waitFor(() => {
      expect(respondToMultiFactorAuthenticationChallenge).toHaveBeenCalledOnce()
    })
  })

  it('shows the email verification alert when the response error is PendingEmailRequiredVerification', async () => {
    vi.mocked(respondToMultiFactorAuthenticationChallenge).mockResolvedValue({
      error: { code: 'PendingEmailRequiredVerification' },
      data: undefined,
    })
    renderValidForm()
    await updateForm(validFormValues)
    await clickContinue()

    expect(await screen.findByTestId('email-verification-required-alert')).toBeInTheDocument()
    expect(replace).not.toHaveBeenCalled()
  })

  it('does not show the raw error code or a security code error when email verification is required', async () => {
    vi.mocked(respondToMultiFactorAuthenticationChallenge).mockResolvedValue({
      error: { code: 'PendingEmailRequiredVerification' },
      data: undefined,
    })
    renderValidForm()
    await updateForm(validFormValues)
    await clickContinue()

    await screen.findByTestId('email-verification-required-alert')
    expect(screen.queryByText('PendingEmailRequiredVerification')).toBeNull()
    expect(screen.queryByText(errorMessages.incorrectMfaCode)).toBeNull()
  })

  it('shows the pending email expired alert when the response error is PendingEmailExpired', async () => {
    vi.mocked(respondToMultiFactorAuthenticationChallenge).mockResolvedValue({
      error: { code: 'PendingEmailExpired' },
      data: undefined,
    })
    renderValidForm()
    await updateForm(validFormValues)
    await clickContinue()

    expect(await screen.findByTestId('pending-email-expired-alert')).toBeInTheDocument()
    expect(screen.queryByTestId('email-verification-required-alert')).toBeNull()
    expect(screen.queryByText('PendingEmailExpired')).toBeNull()
    expect(screen.queryByText(errorMessages.incorrectMfaCode)).toBeNull()
    expect(replace).not.toHaveBeenCalled()
  })

  it('does not show the email verification alert on a successful authentication', async () => {
    renderValidForm()
    await updateForm(validFormValues)
    await clickContinue()

    await waitFor(() => {
      expect(replace).toHaveBeenCalled()
    })
    expect(screen.queryByTestId('email-verification-required-alert')).toBeNull()
  })

  it('does not show the email verification alert on a 401 response', async () => {
    vi.mocked(respondToMultiFactorAuthenticationChallenge).mockResolvedValue({
      error: { status: 401 },
      data: undefined,
    })
    renderValidForm()
    await updateForm(validFormValues)
    await clickContinue()

    expect(await screen.findByText(errorMessages.incorrectMfaCode)).toBeInTheDocument()
    expect(screen.queryByTestId('email-verification-required-alert')).toBeNull()
  })

  describe('switching MFA method', () => {
    it('switches to SMS without asking for credentials again when password is in memory', async () => {
      vi.mocked(login).mockResolvedValue({
        error: {
          challengeType: 'SmsMultiFactorAuthenticationRequired',
          authenticationSession: 'new-sms-session',
          alternativeMfaMethods: [
            { $type: 'MfaMethod', method: 'AuthenticatorApp' },
            { $type: 'MfaMethod', method: 'Sms' },
          ],
          status: 401,
        },
        data: undefined,
      } as unknown as Awaited<ReturnType<typeof login>>)

      renderForm(
        {
          method: 'AuthenticatorApp',
          alternativeAvailableMethods: [MfaMethod.AUTHENTICATOR_APP, MfaMethod.SMS],
          returnTo: '/portal/records/1',
        },
        'Password1!',
      )

      await user.click(
        screen.getByRole('link', { name: 'I do not have access to my authenticator' }),
      )

      expect(login).toHaveBeenCalledWith({
        body: { username: exampleUserEmail, password: 'Password1!', preference: 'Sms' },
        credentials: 'include',
      })
      await waitFor(() =>
        expect(setSignInMfaChallengeAction).toHaveBeenCalledWith({
          username: exampleUserEmail,
          session: 'new-sms-session',
          alternativeAvailableMethods: ['AuthenticatorApp', 'Sms'],
          canResetMfa: false,
        }),
      )
      expect(router.push).toHaveBeenCalledWith(
        '/auth/sign-in/mfa/sms?returnTo=%2Fportal%2Frecords%2F1',
      )
      expect(respondToMultiFactorAuthenticationChallenge).not.toHaveBeenCalled()
    })

    it('falls back to sign-in when switching without a stored password', async () => {
      renderForm({
        method: 'AuthenticatorApp',
        alternativeAvailableMethods: [MfaMethod.AUTHENTICATOR_APP, MfaMethod.SMS],
        returnTo: '/portal/records/1',
      })

      const link = screen.getByRole('link', { name: 'I do not have access to my authenticator' })
      expect(link).toHaveAttribute(
        'href',
        '/auth/sign-in?returnTo=%2Fportal%2Frecords%2F1&mfaPreference=Sms',
      )
      expect(login).not.toHaveBeenCalled()
    })

    it('falls back to sign-in when the stored password is rejected', async () => {
      vi.mocked(login).mockResolvedValue({
        error: { status: 401 },
        data: undefined,
      } as unknown as Awaited<ReturnType<typeof login>>)

      renderForm(
        {
          method: 'AuthenticatorApp',
          alternativeAvailableMethods: [MfaMethod.AUTHENTICATOR_APP, MfaMethod.SMS],
          returnTo: '/portal/records/1',
        },
        'Password1!',
      )

      await user.click(
        screen.getByRole('link', { name: 'I do not have access to my authenticator' }),
      )

      await waitFor(() =>
        expect(router.push).toHaveBeenCalledWith(
          '/auth/sign-in?returnTo=%2Fportal%2Frecords%2F1&mfaPreference=Sms',
        ),
      )
    })

    it('shows an error when switching fails', async () => {
      vi.mocked(login).mockRejectedValue(new Error('network'))

      renderForm(
        {
          method: 'AuthenticatorApp',
          alternativeAvailableMethods: [MfaMethod.AUTHENTICATOR_APP, MfaMethod.SMS],
        },
        'Password1!',
      )

      await user.click(
        screen.getByRole('link', { name: 'I do not have access to my authenticator' }),
      )

      expect(
        await screen.findByText('We could not switch authentication method. Try again later.'),
      ).toBeInTheDocument()
    })
  })

  describe('requesting an MFA reset', () => {
    it.each([
      ['Sms', 'I do not have access to my phone'],
      ['AuthenticatorApp', 'I do not have access to my authenticator'],
    ] as const)('requests a reset from the %s form', async (method, name) => {
      let resolve: (result: { error: string }) => void = () => {}
      vi.mocked(requestMfaResetAction).mockReturnValue(
        new Promise((promiseResolve) => {
          resolve = promiseResolve
        }),
      )
      renderForm({ method, canResetMfa: true })

      await user.click(screen.getByRole('button', { name }))

      expect(requestMfaResetAction).toHaveBeenCalledOnce()
      expect(screen.getByRole('button', { name })).toBeDisabled()
      expect(screen.getByRole('button', { name: 'Continue' })).toBeDisabled()

      // React entangles async transitions, so an unsettled one would keep later tests pending.
      resolve({ error: errorMessages.mfaResetRequestFailed })
      await waitFor(() => expect(screen.getByRole('button', { name })).toBeEnabled())
    })

    it('offers SMS before a reset when SMS is available', () => {
      renderForm({ alternativeAvailableMethods: ['Sms'], canResetMfa: true })

      const name = 'I do not have access to my authenticator'
      expect(screen.getByRole('link', { name })).toBeInTheDocument()
      expect(screen.queryByRole('button', { name })).toBeNull()
    })

    it.each([
      ['returns an error', () => Promise.resolve({ error: errorMessages.mfaResetRequestFailed })],
      ['throws', () => Promise.reject(new Error('network'))],
    ])('shows an error and allows a retry when the request %s', async (_, outcome) => {
      vi.mocked(requestMfaResetAction).mockImplementation(outcome)
      renderForm({ method: 'Sms', canResetMfa: true })

      await user.click(screen.getByRole('button', { name: 'I do not have access to my phone' }))

      expect(await screen.findByText(errorMessages.mfaResetRequestFailed)).toBeInTheDocument()
      await waitFor(() =>
        expect(
          screen.getByRole('button', { name: 'I do not have access to my phone' }),
        ).toBeEnabled(),
      )
    })
  })
})
