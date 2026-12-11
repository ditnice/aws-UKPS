import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, afterEach, describe, expect, it, vi } from 'vitest'

import { MfaMethod, respondToMultiFactorAuthenticationChallenge } from '@/client/generated'
import { setMfaMethodUsedCookieAction } from '@/lib/auth/setMfaMethodUsedCookieAction'
import { errorMessages } from '@/lib/form/errorMessages'
import { fillInput } from '@/test-utils/userInteractions'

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
  respondToMultiFactorAuthenticationChallenge: vi.fn(),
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
const renderValidForm = () => {
  render(
    <SignInMfaForm
      username={exampleUserEmail}
      session={exampleSession}
      method="AuthenticatorApp"
      alternativeAvailableMethods={undefined}
    />,
  )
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
    render(
      <SignInMfaForm
        username={exampleUserEmail}
        session={exampleSession}
        method="Sms"
        alternativeAvailableMethods={undefined}
      />,
    )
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
    render(
      <SignInMfaForm
        username={exampleUserEmail}
        session={exampleSession}
        method="AuthenticatorApp"
        alternativeAvailableMethods={['Sms']}
        returnTo="/portal/records/1"
      />,
    )
    expect(
      screen.getByRole('link', { name: 'I do not have access to my authenticator' }),
    ).toHaveAttribute('href', '/auth/sign-in?returnTo=%2Fportal%2Frecords%2F1&mfaPreference=Sms')
  })
  it('links the phone help link to account recovery even when the authenticator is available', () => {
    render(
      <SignInMfaForm
        username={exampleUserEmail}
        session={exampleSession}
        method="Sms"
        alternativeAvailableMethods={['AuthenticatorApp']}
      />,
    )
    expect(screen.getByRole('link', { name: 'I do not have access to my phone' })).toHaveAttribute(
      'href',
      '/auth/account-recovery',
    )
  })
  it.each<MfaMethod>(['AuthenticatorApp', 'Sms'])(
    'does not render "use other method instead" links for %s',
    (method) => {
      render(
        <SignInMfaForm
          username={exampleUserEmail}
          session={exampleSession}
          method={method}
          alternativeAvailableMethods={['AuthenticatorApp', 'Sms']}
        />,
      )
      expect(screen.queryByRole('link', { name: /instead/ })).toBeNull()
    },
  )
  it('passes returnTo to the request a new code page for SMS', () => {
    render(
      <SignInMfaForm
        username={exampleUserEmail}
        session={exampleSession}
        method="Sms"
        alternativeAvailableMethods={undefined}
        returnTo="/portal/records/1"
      />,
    )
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
      render(
        <SignInMfaForm
          username={exampleUserEmail}
          session={exampleSession}
          method={method}
          alternativeAvailableMethods={undefined}
        />,
      )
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
    render(
      <SignInMfaForm
        username={exampleUserEmail}
        session={exampleSession}
        method="AuthenticatorApp"
        alternativeAvailableMethods={undefined}
        returnTo="/portal/organisations/1?tab=users"
      />,
    )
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
})
