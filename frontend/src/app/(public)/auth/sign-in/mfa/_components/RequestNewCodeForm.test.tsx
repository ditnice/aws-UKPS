import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'

import { login } from '@/client/generated'
import { setMfaMethodUsedCookieAction } from '@/lib/auth/setMfaMethodUsedCookieAction'
import { errorMessages } from '@/lib/form/errorMessages'
import { router } from '@/test-utils/nextNavigation'
import { fillInput } from '@/test-utils/userInteractions'

import { PasswordProvider } from '../../../_lib/PasswordContext'

import { RequestNewCodeForm } from './RequestNewCodeForm'
import { setSignInMfaChallengeAction } from './setSignInMfaChallengeAction'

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

const replace = vi.fn()
let user: ReturnType<typeof userEvent.setup>

beforeEach(() => {
  vi.stubGlobal('location', { ...globalThis.location, replace })
  user = userEvent.setup()
})

const renderForm = (returnTo?: string, initialPassword: null | string = null) =>
  render(
    <PasswordProvider initialPassword={initialPassword}>
      <RequestNewCodeForm username="user@email.com" returnTo={returnTo} />
    </PasswordProvider>,
  )

const submitWithPassword = async (password = 'Password1!') => {
  await fillInput(user, screen.getByLabelText('Password'), password)
  await user.click(screen.getByRole('button', { name: 'Request a new code' }))
}

const mockLoginError = (error: Record<string, unknown>) =>
  vi
    .mocked(login)
    .mockResolvedValue({ error, data: undefined } as unknown as Awaited<ReturnType<typeof login>>)

describe('RequestNewCodeForm', () => {
  it('renders the page content', () => {
    renderForm()

    expect(screen.getByRole('heading', { name: 'Request a new security code' })).toBeInTheDocument()
    expect(
      screen.getByText(
        'Text messages sometimes take a few minutes to arrive. If you do not receive the text message, you can request a new one.',
      ),
    ).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Request a new code' })).toBeInTheDocument()
  })

  it('links back to the security code page', () => {
    renderForm('/portal/records/1')

    expect(screen.getByRole('link', { name: 'Back' })).toHaveAttribute(
      'href',
      '/auth/sign-in/mfa/sms?returnTo=%2Fportal%2Frecords%2F1',
    )
  })

  it('requires the password', async () => {
    renderForm()

    await user.click(screen.getByRole('button', { name: 'Request a new code' }))

    expect(await screen.findByText(errorMessages.passwordRequired)).toBeInTheDocument()
    expect(login).not.toHaveBeenCalled()
  })

  it('signs in again and returns to the security code page with the new session', async () => {
    mockLoginError({
      challengeType: 'SmsMultiFactorAuthenticationRequired',
      authenticationSession: 'new-session',
      status: 401,
    })
    renderForm('/portal/records/1')

    await submitWithPassword()

    expect(login).toHaveBeenCalledWith({
      body: { username: 'user@email.com', password: 'Password1!', preference: 'Sms' },
      credentials: 'include',
    })
    await waitFor(() =>
      expect(router.push).toHaveBeenCalledWith(
        '/auth/sign-in/mfa/sms?returnTo=%2Fportal%2Frecords%2F1',
      ),
    )
    expect(setSignInMfaChallengeAction).toHaveBeenCalledWith({
      username: 'user@email.com',
      session: 'new-session',
      canResetMfa: false,
    })
  })

  it('goes to the authenticator page if the account now uses an authenticator', async () => {
    mockLoginError({
      challengeType: 'MultiFactorAuthenticationRequired',
      authenticationSession: 'new-session',
      status: 401,
    })
    renderForm()

    await submitWithPassword()

    await waitFor(() => expect(router.push).toHaveBeenCalledWith('/auth/sign-in/mfa'))
    expect(setSignInMfaChallengeAction).toHaveBeenCalledWith({
      username: 'user@email.com',
      session: 'new-session',
      canResetMfa: false,
    })
  })

  it('completes sign in if no challenge is returned', async () => {
    vi.mocked(login).mockResolvedValue({ error: undefined, data: undefined } as Awaited<
      ReturnType<typeof login>
    >)
    renderForm()

    await submitWithPassword()

    await waitFor(() => expect(replace).toHaveBeenCalled())
    expect(setMfaMethodUsedCookieAction).toHaveBeenCalledWith({
      mfaMethodUsed: undefined,
    })
  })

  it('shows an error when the password is incorrect', async () => {
    mockLoginError({ status: 401 })
    renderForm()

    await submitWithPassword()

    expect(await screen.findByText('The password you entered is incorrect')).toBeInTheDocument()
    expect(screen.getByLabelText('Password')).toHaveValue('')
    expect(router.push).not.toHaveBeenCalled()
  })

  it('shows a general error when the request fails', async () => {
    mockLoginError({ status: 500 })
    renderForm()

    await submitWithPassword()

    expect(
      await screen.findByText('We could not request a new security code. Try again later.'),
    ).toBeInTheDocument()
  })

  it('shows a general error when the request throws', async () => {
    vi.mocked(login).mockRejectedValue(new Error('network'))
    renderForm()

    await submitWithPassword()

    expect(
      await screen.findByText('We could not request a new security code. Try again later.'),
    ).toBeInTheDocument()
  })

  it.each([
    ['PendingEmailRequiredVerification', 'email-verification-required-alert'],
    ['PendingEmailExpired', 'pending-email-expired-alert'],
  ])('shows the %s alert', async (code, testId) => {
    mockLoginError({ code, status: 403 })
    renderForm()

    await submitWithPassword()

    expect(await screen.findByTestId(testId)).toBeInTheDocument()
  })

  describe('when the password from sign-in is held in memory', () => {
    it('hides the password field', () => {
      renderForm(undefined, 'Stored1!')

      expect(screen.queryByLabelText('Password')).not.toBeInTheDocument()
      expect(screen.getByRole('button', { name: 'Request a new code' })).toBeInTheDocument()
    })

    it('signs in again with the stored password', async () => {
      mockLoginError({
        challengeType: 'SmsMultiFactorAuthenticationRequired',
        authenticationSession: 'new-session',
        status: 401,
      })
      renderForm(undefined, 'Stored1!')

      await user.click(screen.getByRole('button', { name: 'Request a new code' }))

      expect(login).toHaveBeenCalledWith({
        body: { username: 'user@email.com', password: 'Stored1!', preference: 'Sms' },
        credentials: 'include',
      })
      await waitFor(() => expect(router.push).toHaveBeenCalledWith('/auth/sign-in/mfa/sms'))
    })

    it('shows the password field with an error if the stored password is incorrect', async () => {
      mockLoginError({ status: 401 })
      renderForm(undefined, 'Stored1!')

      await user.click(screen.getByRole('button', { name: 'Request a new code' }))

      expect(await screen.findByText('The password you entered is incorrect')).toBeInTheDocument()
      expect(screen.getByLabelText('Password')).toHaveValue('')
    })
  })
})
